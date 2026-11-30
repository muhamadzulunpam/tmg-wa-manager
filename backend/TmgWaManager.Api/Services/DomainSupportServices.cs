using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;

namespace TmgWaManager.Api.Services;

/// <summary>
/// Aturan nomor Indonesia: 08xx, +62 8xx, 628xx, dan 8xx dinormalisasi menjadi 62 + nomor.
/// WhatsApp membutuhkan nomor seluler, jadi nomor dengan awalan area (bukan 8) ditolak.
/// </summary>
public class PhoneNormalizationService : IPhoneNormalizationService
{
    private const string CountryCode = "62";
    private static readonly Regex AllowedInput = new(@"^[+]?[0-9\s\-().]{6,30}$", RegexOptions.Compiled);
    private static readonly Regex NonDigit = new(@"\D", RegexOptions.Compiled);

    public string? Normalize(string? rawPhone)
    {
        return IsValid(rawPhone, out var normalized, out _) ? normalized : null;
    }

    public bool IsValid(string? rawPhone, out string? normalized, out string? error)
    {
        normalized = null;
        error = null;

        if (string.IsNullOrWhiteSpace(rawPhone))
        {
            error = "Nomor HP wajib diisi.";
            return false;
        }

        var trimmed = rawPhone.Trim();
        if (!AllowedInput.IsMatch(trimmed))
        {
            error = "Nomor HP hanya boleh berisi angka, spasi, tanda hubung, dan awalan +.";
            return false;
        }

        var hadPlus = trimmed.StartsWith('+');
        var digits = NonDigit.Replace(trimmed, string.Empty);

        if (digits.StartsWith("00"))
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith("0"))
        {
            digits = CountryCode + digits[1..];
        }
        else if (hadPlus && !digits.StartsWith(CountryCode))
        {
            error = "MVP ini hanya menerima nomor Indonesia (+62).";
            return false;
        }

        if (!digits.StartsWith(CountryCode))
        {
            if (digits.StartsWith("8"))
            {
                digits = CountryCode + digits;
            }
            else
            {
                error = "Nomor harus bernomor Indonesia (diawali 0, 62, atau +62).";
                return false;
            }
        }

        var national = digits[CountryCode.Length..];
        if (!national.StartsWith('8'))
        {
            error = "Nomor WhatsApp harus nomor seluler Indonesia (awalan 628 / 08).";
            return false;
        }

        if (national.Length < 9 || national.Length > 13)
        {
            error = $"Panjang nomor seluler Indonesia tidak valid ({national.Length} digit setelah 62).";
            return false;
        }

        normalized = digits;
        return true;
    }

    public string ToWhatsAppDigits(string internationalPhone)
    {
        return NonDigit.Replace(internationalPhone ?? string.Empty, string.Empty);
    }
}

/// <summary>
/// Renderer variabel personalisasi internal: {{name}}, {{phone}}, {{company}}.
/// Variabel tidak dikenal dibiarkan apa adanya dan dilaporkan supaya admin tahu ada typo.
/// </summary>
public class TemplateRendererService : ITemplateRendererService
{
    public static readonly IReadOnlyList<string> SupportedVariables = new[] { "name", "phone", "company" };

    private static readonly Regex VariablePattern = new(@"\{\{\s*([a-zA-Z_][a-zA-Z0-9_]*)\s*\}\}", RegexOptions.Compiled);

    public IReadOnlyList<string> ExtractVariables(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<string>();
        }

        return VariablePattern.Matches(content)
            .Select(m => m.Groups[1].Value.ToLowerInvariant())
            .Distinct()
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToList();
    }

    public string Render(string content, Contact contact)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        return VariablePattern.Replace(content, match =>
        {
            var key = match.Groups[1].Value.ToLowerInvariant();
            var value = key switch
            {
                "name" => contact.FullName,
                "phone" => contact.PhoneNumber,
                "company" => contact.Company ?? string.Empty,
                _ => match.Value
            };

            return value;
        });
    }

    public IReadOnlyList<string> FindMissingVariables(string content, Contact contact)
    {
        return ExtractVariables(content)
            .Where(v => !SupportedVariables.Contains(v, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }
}

/// <summary>
/// Implementasi IMessageDeliveryService untuk MVP: hanya menyiapkan tautan click-to-chat.
/// Kelas ini sengaja TIDAK punya kemampuan mengirim pesan.
/// </summary>
public class ClickToChatDeliveryService : IMessageDeliveryService
{
    private readonly IPhoneNormalizationService _phones;

    public ClickToChatDeliveryService(IPhoneNormalizationService phones)
    {
        _phones = phones;
    }

    public string ChannelKey => "ClickToChat";
    public string ChannelLabel => "WhatsApp Business + Click to Chat";
    public bool IsAutomated => false;

    public string BuildDeliveryTarget(string internationalPhone, string message)
    {
        var digits = _phones.ToWhatsAppDigits(internationalPhone);
        var encoded = Uri.EscapeDataString(message ?? string.Empty);
        return $"https://wa.me/{digits}?text={encoded}";
    }

    public Task<DeliveryReadinessDto> AssessReadinessAsync(Contact contact, string message)
    {
        var target = BuildDeliveryTarget(contact.PhoneNumber, message);

        if (contact.IsOptedOut)
        {
            return Task.FromResult(new DeliveryReadinessDto
            {
                CanDeliver = false,
                Reason = "Kontak sudah melakukan opt-out.",
                TargetUrl = target
            });
        }

        if (contact.ConsentStatus != ConsentStatus.Granted)
        {
            return Task.FromResult(new DeliveryReadinessDto
            {
                CanDeliver = false,
                Reason = "Izin menghubungi belum terdokumentasi (consent belum Granted).",
                TargetUrl = target
            });
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return Task.FromResult(new DeliveryReadinessDto
            {
                CanDeliver = false,
                Reason = "Pesan kosong.",
                TargetUrl = target
            });
        }

        return Task.FromResult(new DeliveryReadinessDto { CanDeliver = true, TargetUrl = target });
    }
}

public class AuditService : IAuditService
{
    private readonly Data.TmgWaManagerDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<AuditService> _logger;

    public AuditService(
        Data.TmgWaManagerDbContext db,
        ICurrentUserService currentUser,
        ILogger<AuditService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task LogAsync(AuditAction action, string entityType, object? entityId = null, string? summary = null)
    {
        try
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = _currentUser.UserId,
                Action = action,
                EntityType = entityType,
                EntityId = entityId?.ToString(),
                Summary = summary
            });

            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Audit bukan jalur kritis: kegagalan mencatat log tidak boleh membatalkan aksi admin.
            _logger.LogError(ex, "Gagal menulis audit log untuk {Action} {EntityType}", action, entityType);
        }
    }
}
