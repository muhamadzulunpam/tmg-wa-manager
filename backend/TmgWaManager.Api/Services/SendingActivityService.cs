using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;
using TmgWaManager.Api.Repositories;

namespace TmgWaManager.Api.Services;

/// <summary>
/// Mencatat aksi admin terhadap satu penerima. Tidak ada metode di kelas ini yang
/// menghubungi WhatsApp — status hanya berubah karena input manusia di layar proses.
/// </summary>
public class SendingActivityService : ISendingActivityService
{
    private readonly TmgWaManagerDbContext _db;
    private readonly ISendingActivityRepository _activities;
    private readonly IMessageDeliveryService _delivery;
    private readonly IAuditService _audit;
    private readonly ICurrentUserService _currentUser;

    public SendingActivityService(
        TmgWaManagerDbContext db,
        ISendingActivityRepository activities,
        IMessageDeliveryService delivery,
        IAuditService audit,
        ICurrentUserService currentUser)
    {
        _db = db;
        _activities = activities;
        _delivery = delivery;
        _audit = audit;
        _currentUser = currentUser;
    }

    public Task<CampaignRecipientDto> MarkOpenedAsync(int recipientId, CampaignRecipientStatusUpdateDto request)
        => TransitionAsync(recipientId, ActivityStatus.ChatOpened, request, recordOpenedAt: true);

    public Task<CampaignRecipientDto> ConfirmSentAsync(int recipientId, CampaignRecipientStatusUpdateDto request)
        => TransitionAsync(recipientId, ActivityStatus.SentManually, request, recordConfirmedAt: true);

    public Task<CampaignRecipientDto> MarkFailedAsync(int recipientId, CampaignRecipientStatusUpdateDto request)
        => TransitionAsync(recipientId, ActivityStatus.Failed, request);

    public Task<CampaignRecipientDto> MarkSkippedAsync(int recipientId, CampaignRecipientStatusUpdateDto request)
        => TransitionAsync(recipientId, ActivityStatus.Skipped, request);

    private async Task<CampaignRecipientDto> TransitionAsync(
        int recipientId,
        ActivityStatus target,
        CampaignRecipientStatusUpdateDto request,
        bool recordOpenedAt = false,
        bool recordConfirmedAt = false)
    {
        var recipient = await _db.CampaignRecipients
            .Include(r => r.Contact)
            .Include(r => r.Campaign)
            .FirstOrDefaultAsync(r => r.Id == recipientId)
            ?? throw new KeyNotFoundException("Penerima campaign tidak ditemukan.");

        if (recipient.Campaign!.Status == CampaignStatus.Cancelled)
        {
            throw new InvalidOperationException("Campaign sudah dibatalkan, aktivitas tidak dapat dicatat.");
        }

        if (recipient.ActivityStatus == target && target != ActivityStatus.ChatOpened)
        {
            throw new InvalidOperationException($"Penerima sudah berstatus {target}.");
        }

        if (target == ActivityStatus.SentManually && recipient.Contact!.IsOptedOut)
        {
            throw new InvalidOperationException(
                "Kontak ini sudah opt-out. Konfirmasi pengiriman ditolak agar catatan tidak menyesatkan.");
        }

        var now = DateTime.UtcNow;
        recipient.ActivityStatus = target;
        recipient.Notes = string.IsNullOrWhiteSpace(request.Notes) ? recipient.Notes : request.Notes.Trim();

        if (recordOpenedAt)
        {
            recipient.OpenedAt = now;
        }

        if (recordConfirmedAt)
        {
            recipient.ManuallyConfirmedAt = now;
            recipient.OpenedAt ??= now;
        }

        _db.SendingActivities.Add(new SendingActivity
        {
            CampaignId = recipient.CampaignId,
            CampaignRecipientId = recipient.Id,
            ContactId = recipient.ContactId,
            RecipientNameSnapshot = recipient.RecipientNameSnapshot,
            RecipientPhoneSnapshot = recipient.RecipientPhoneSnapshot,
            MessageSnapshot = recipient.MessageSnapshot,
            ActivityStatus = target,
            OpenedAt = recipient.OpenedAt,
            ManuallyConfirmedAt = recipient.ManuallyConfirmedAt,
            Notes = recipient.Notes,
            PerformedByUserId = _currentUser.UserId
        });

        if (recipient.Campaign!.Status == CampaignStatus.Ready)
        {
            recipient.Campaign.Status = CampaignStatus.InProgress;
            recipient.Campaign.StartedAt ??= now;
        }

        await _db.SaveChangesAsync();
        await _audit.LogAsync(
            AuditAction.RecordActivity,
            "CampaignRecipient",
            recipient.Id,
            $"{recipient.RecipientNameSnapshot} → {target}");

        return MapAsync(recipient);
    }

    public async Task<PagedResultDto<SendingActivityDto>> GetHistoryAsync(
        int? campaignId, string? search, string? status, DateTime? from, DateTime? to, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 25 : pageSize;

        var query = _db.SendingActivities
            .Include(a => a.Campaign)
            .Include(a => a.PerformedByUser)
            .AsQueryable();

        if (campaignId is { } cid)
        {
            query = query.Where(a => a.CampaignId == cid);
        }

        if (Enum.TryParse<ActivityStatus>(status, true, out var parsed))
        {
            query = query.Where(a => a.ActivityStatus == parsed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var like = $"%{search.Trim()}%";
            query = query.Where(a => EF.Functions.Like(a.RecipientNameSnapshot, like) || EF.Functions.Like(a.RecipientPhoneSnapshot, like));
        }

        if (from is { } f)
        {
            query = query.Where(a => a.CreatedAt >= f);
        }

        if (to is { } t)
        {
            query = query.Where(a => a.CreatedAt <= t.AddDays(1));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResultDto<SendingActivityDto>
        {
            Items = items.Select(Map).ToList(),
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<IReadOnlyList<SendingActivityDto>> GetCampaignActivitiesAsync(int campaignId)
    {
        var activities = await _db.SendingActivities
            .Include(a => a.Campaign)
            .Include(a => a.PerformedByUser)
            .Where(a => a.CampaignId == campaignId)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        return activities.Select(Map).ToList();
    }

    private CampaignRecipientDto MapAsync(CampaignRecipient r) => new()
    {
        Id = r.Id,
        CampaignId = r.CampaignId,
        ContactId = r.ContactId,
        RecipientName = r.RecipientNameSnapshot,
        RecipientPhone = r.RecipientPhoneSnapshot,
        MessageSnapshot = r.MessageSnapshot,
        ActivityStatus = r.ActivityStatus.ToString(),
        OpenedAt = r.OpenedAt,
        ManuallyConfirmedAt = r.ManuallyConfirmedAt,
        Notes = r.Notes,
        Company = r.Contact?.Company,
        ContactIsOptedOut = r.Contact?.IsOptedOut ?? false,
        CanProcess = r.Contact is { IsOptedOut: false, ConsentStatus: ConsentStatus.Granted },
        ClickToChatUrl = _delivery.BuildDeliveryTarget(r.RecipientPhoneSnapshot, r.MessageSnapshot)
    };

    private static SendingActivityDto Map(SendingActivity a) => new()
    {
        Id = a.Id,
        CampaignId = a.CampaignId,
        CampaignName = a.Campaign?.CampaignName ?? "-",
        CampaignRecipientId = a.CampaignRecipientId,
        ContactId = a.ContactId,
        RecipientName = a.RecipientNameSnapshot,
        RecipientPhone = a.RecipientPhoneSnapshot,
        MessageSnapshot = a.MessageSnapshot,
        ActivityStatus = a.ActivityStatus.ToString(),
        OpenedAt = a.OpenedAt,
        ManuallyConfirmedAt = a.ManuallyConfirmedAt,
        Notes = a.Notes,
        PerformedBy = a.PerformedByUser?.DisplayName ?? "Sistem",
        CreatedAt = a.CreatedAt
    };
}
