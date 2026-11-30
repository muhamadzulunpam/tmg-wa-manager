using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace TmgWaManager.Api.Middleware;

/// <summary>
/// Menerjemahkan exception domain menjadi respons HTTP yang konsisten sehingga
/// frontend selalu membaca bentuk body yang sama ({ message, detail, fields }).
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleAsync(context, ex);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception ex)
    {
        if (context.Response.HasStarted)
        {
            throw ex;
        }

        var status = ex switch
        {
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            ArgumentException => StatusCodes.Status400BadRequest,
            InvalidOperationException => StatusCodes.Status409Conflict,
            DbUpdateException => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        var message = ex switch
        {
            UnauthorizedAccessException ua => ua.Message,
            KeyNotFoundException knf => knf.Message,
            ArgumentException ae => ae.Message,
            InvalidOperationException ioe => ioe.Message,
            DbUpdateException dbe => TranslateDbError(dbe),
            _ => "Terjadi kesalahan pada server. Silakan coba lagi."
        };

        if (status >= 500)
        {
            _logger.LogError(ex, "Unhandled exception pada {Path}", context.Request.Path);
        }
        else
        {
            _logger.LogWarning("Request {Path} ditolak: {Message}", context.Request.Path, message);
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";

        var payload = new
        {
            message,
            detail = status >= 500 ? null : ex.GetType().Name,
            traceId = context.TraceIdentifier
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }

    /// <summary>
    /// Constraint name dari SQL Server diubah jadi pesan yang bisa dimengerti admin.
    /// </summary>
    private static string TranslateDbError(DbUpdateException ex)
    {
        var inner = ex.InnerException?.Message ?? ex.Message;

        if (inner.Contains("IX_Contacts_PhoneNumber", StringComparison.OrdinalIgnoreCase))
        {
            return "Nomor HP sudah terdaftar sebagai kontak lain.";
        }

        if (inner.Contains("IX_Contacts_CampaignName", StringComparison.OrdinalIgnoreCase) ||
            inner.Contains("IX_Campaigns_CampaignName", StringComparison.OrdinalIgnoreCase))
        {
            return "Nama campaign sudah digunakan.";
        }

        if (inner.Contains("IX_ContactGroups_Name", StringComparison.OrdinalIgnoreCase))
        {
            return "Nama grup sudah digunakan.";
        }

        if (inner.Contains("IX_MessageTemplates_TemplateName", StringComparison.OrdinalIgnoreCase))
        {
            return "Nama template sudah digunakan.";
        }

        if (inner.Contains("UK_CampaignRecipients", StringComparison.OrdinalIgnoreCase) ||
            inner.Contains("IX_CampaignRecipients_CampaignId_ContactId", StringComparison.OrdinalIgnoreCase))
        {
            return "Kontak tersebut sudah menjadi penerima campaign ini.";
        }

        if (inner.Contains("REFERENCES", StringComparison.OrdinalIgnoreCase) ||
            inner.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase))
        {
            return "Data masih dipakai record lain sehingga tidak dapat diubah atau dihapus.";
        }

        return "Data bertentangan dengan aturan database. Periksa kembali input Anda.";
    }
}
