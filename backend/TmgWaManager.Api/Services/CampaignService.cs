using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;
using TmgWaManager.Api.Repositories;

namespace TmgWaManager.Api.Services;

public class CampaignService : ICampaignService
{
    /// <summary>Asia/Jakarta tidak memakai DST, jadi offset tetap UTC+7.</summary>
    private const double JakartaOffsetHours = 7d;

    private readonly TmgWaManagerDbContext _db;
    private readonly ICampaignRepository _campaigns;
    private readonly ITemplateRendererService _renderer;
    private readonly IPhoneNormalizationService _phones;
    private readonly IMessageDeliveryService _delivery;
    private readonly IAuditService _audit;
    private readonly ICurrentUserService _currentUser;

    public CampaignService(
        TmgWaManagerDbContext db,
        ICampaignRepository campaigns,
        ITemplateRendererService renderer,
        IPhoneNormalizationService phones,
        IMessageDeliveryService delivery,
        IAuditService audit,
        ICurrentUserService currentUser)
    {
        _db = db;
        _campaigns = campaigns;
        _renderer = renderer;
        _phones = phones;
        _delivery = delivery;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<CampaignResponseDto>> GetAsync(
        string? status,
        string? search,
        int? month = null,
        int? year = null,
        int? campaignId = null)
    {
        var query = _db.Campaigns
            .Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .AsQueryable();

        if (Enum.TryParse<CampaignStatus>(status, true, out var parsed))
        {
            query = query.Where(c => c.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var like = $"%{search.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.CampaignName, like));
        }

        // Filter periode mengikuti zona waktu tampilan (Asia/Jakarta = UTC+7) supaya hasil filter
        // konsisten dengan tanggal "Dibuat" yang dibaca admin di tabel.
        if (year is { } y && y >= 1900)
        {
            query = query.Where(c => c.CreatedAt.AddHours(JakartaOffsetHours).Year == y);
        }

        if (month is { } m && m >= 1 && m <= 12)
        {
            query = query.Where(c => c.CreatedAt.AddHours(JakartaOffsetHours).Month == m);
        }

        if (campaignId is { } cid && cid > 0)
        {
            query = query.Where(c => c.Id == cid);
        }

        var campaigns = await query.OrderByDescending(c => c.CreatedAt).ToListAsync();
        return campaigns.Select(c => Map(c, c.Recipients)).ToList();
    }

    public async Task<CampaignDetailDto?> GetByIdAsync(int id)
    {
        var campaign = await _campaigns.GetWithGraphAsync(id);
        if (campaign is null)
        {
            return null;
        }

        var contacts = await LoadContactsAsync(campaign.Recipients.Select(r => r.ContactId).ToList());

        return new CampaignDetailDto
        {
            TemplateContent = campaign.MessageTemplate?.MessageContent ?? campaign.TemplateContentSnapshot ?? string.Empty,
            Recipients = campaign.Recipients
                .OrderBy(r => r.RecipientNameSnapshot)
                .Select(r => MapRecipient(r, contacts.GetValueOrDefault(r.ContactId)))
                .ToList(),
            Progress = BuildProgress(campaign.Recipients),
            Id = campaign.Id,
            CampaignName = campaign.CampaignName,
            Description = campaign.Description,
            MessageTemplateId = campaign.MessageTemplateId,
            TemplateName = campaign.MessageTemplate?.TemplateName ?? "-",
            Status = campaign.Status.ToString(),
            ScheduledAt = campaign.ScheduledAt,
            StartedAt = campaign.StartedAt,
            CompletedAt = campaign.CompletedAt,
            CreatedAt = campaign.CreatedAt,
            UpdatedAt = campaign.UpdatedAt
        };
    }

    public async Task<CampaignResponseDto> CreateAsync(CampaignUpsertRequestDto request)
    {
        var template = await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == request.MessageTemplateId)
            ?? throw new ArgumentException("Template yang dipilih tidak ditemukan.");

        var name = request.CampaignName.Trim();
        if (await _campaigns.NameExistsAsync(name))
        {
            throw new ArgumentException($"Campaign \"{name}\" sudah ada.");
        }

        var campaign = new Campaign
        {
            CampaignName = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            MessageTemplateId = template.Id,
            TemplateContentSnapshot = template.MessageContent,
            Status = CampaignStatus.Draft,
            ScheduledAt = request.ScheduledAt,
            CreatedByUserId = _currentUser.UserId ?? 0
        };

        if (campaign.CreatedByUserId == 0)
        {
            campaign.CreatedByUserId = await _db.Users.Select(u => u.Id).FirstOrDefaultAsync();
        }

        await _campaigns.AddAsync(campaign);
        await _campaigns.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Create, "Campaign", campaign.Id, $"Campaign {campaign.CampaignName} dibuat");

        return await GetByIdAsync(campaign.Id) ?? Map(campaign, new List<CampaignRecipient>());
    }

    public async Task<CampaignResponseDto?> UpdateAsync(int id, CampaignUpsertRequestDto request)
    {
        var campaign = await _db.Campaigns.FirstOrDefaultAsync(c => c.Id == id);
        if (campaign is null)
        {
            return null;
        }

        if (campaign.Status is CampaignStatus.InProgress)
        {
            throw new InvalidOperationException(
                "Campaign yang sedang berjalan tidak dapat diedit. Selesaikan atau batalkan terlebih dahulu.");
        }

        var template = await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == request.MessageTemplateId)
            ?? throw new ArgumentException("Template yang dipilih tidak ditemukan.");

        var name = request.CampaignName.Trim();
        if (await _campaigns.NameExistsAsync(name, id))
        {
            throw new ArgumentException($"Campaign \"{name}\" sudah ada.");
        }

        var templateChanged = campaign.MessageTemplateId != template.Id;

        campaign.CampaignName = name;
        campaign.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        campaign.MessageTemplateId = template.Id;
        campaign.ScheduledAt = request.ScheduledAt;

        if (templateChanged) {
            campaign.TemplateContentSnapshot = template.MessageContent;
            await RefreshRecipientMessagesAsync(campaign);
        }

        _campaigns.Update(campaign);
        await _campaigns.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Update, "Campaign", campaign.Id, $"Campaign {campaign.CampaignName} diperbarui");

        return await GetByIdAsync(campaign.Id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var campaign = await _db.Campaigns.Include(c => c.Recipients).FirstOrDefaultAsync(c => c.Id == id);
        if (campaign is null)
        {
            return false;
        }

        if (campaign.Status == CampaignStatus.InProgress)
        {
            throw new InvalidOperationException("Campaign sedang berjalan. Batalkan dahulu sebelum dihapus.");
        }

        // SendingActivities memakai FK Restrict, jadi anaknya dibersihkan lebih dulu di level aplikasi.
        var activities = await _db.SendingActivities.Where(a => a.CampaignId == id).ToListAsync();
        if (activities.Count > 0)
        {
            _db.SendingActivities.RemoveRange(activities);
            await _db.SaveChangesAsync();
        }

        _campaigns.Remove(campaign);
        await _campaigns.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.Delete, "Campaign", id, $"Campaign {campaign.CampaignName} dihapus beserta {campaign.Recipients.Count} penerima");
        return true;
    }

    public async Task<AddRecipientsResultDto> AddRecipientsAsync(int campaignId, AddRecipientsRequestDto request)
    {
        var campaign = await _db.Campaigns.FirstOrDefaultAsync(c => c.Id == campaignId)
            ?? throw new KeyNotFoundException("Campaign tidak ditemukan.");

        if (campaign.Status is CampaignStatus.Completed or CampaignStatus.Cancelled)
        {
            throw new InvalidOperationException("Campaign yang sudah selesai atau dibatalkan tidak dapat ditambah penerima.");
        }

        var groupIds = request.GroupIds ?? new List<int>();
        var contactIds = request.ContactIds ?? new List<int>();

        var fromGroups = await _db.ContactGroupMembers
            .Where(m => groupIds.Contains(m.ContactGroupId))
            .Select(m => m.ContactId)
            .ToListAsync();

        var wanted = contactIds.Concat(fromGroups).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new AddRecipientsResultDto();
        }

        var contacts = await _db.Contacts
            .Where(c => wanted.Contains(c.Id))
            .OrderBy(c => c.FullName)
            .ToListAsync();

        var existingContactIds = (await _db.CampaignRecipients
                .Where(r => r.CampaignId == campaignId && wanted.Contains(r.ContactId))
                .Select(r => r.ContactId)
                .ToListAsync())
            .ToHashSet();

        var templateContent = campaign.TemplateContentSnapshot
            ?? campaign.MessageTemplate?.MessageContent
            ?? (await _db.MessageTemplates.FirstOrDefaultAsync(t => t.Id == campaign.MessageTemplateId))?.MessageContent
            ?? string.Empty;

        var skippedOptedOut = 0;
        var skippedNoConsent = 0;
        var skippedInvalidPhone = 0;
        var warnings = new List<string>();
        var toAdd = new List<CampaignRecipient>();

        var missingIds = wanted.Except(contacts.Select(c => c.Id)).ToList();
        if (missingIds.Count > 0)
        {
            warnings.Add($"{missingIds.Count} id kontak tidak ditemukan di database dan dilewati.");
        }

        foreach (var contact in contacts)
        {
            if (existingContactIds.Contains(contact.Id))
            {
                continue;
            }

            if (contact.IsOptedOut)
            {
                skippedOptedOut++;
                continue;
            }

            if (contact.ConsentStatus != ConsentStatus.Granted)
            {
                skippedNoConsent++;
                continue;
            }

            if (_phones.Normalize(contact.PhoneNumber) is null)
            {
                skippedInvalidPhone++;
                continue;
            }

            toAdd.Add(new CampaignRecipient
            {
                CampaignId = campaignId,
                ContactId = contact.Id,
                RecipientNameSnapshot = contact.FullName,
                RecipientPhoneSnapshot = contact.PhoneNumber,
                MessageSnapshot = _renderer.Render(templateContent, contact),
                ActivityStatus = ActivityStatus.Pending
            });
        }

        var alreadyExisting = contacts.Count(c => existingContactIds.Contains(c.Id));

        if (toAdd.Count > 0)
        {
            await _db.CampaignRecipients.AddRangeAsync(toAdd);

            if (campaign.Status == CampaignStatus.Draft)
            {
                campaign.Status = CampaignStatus.Ready;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync(
                AuditAction.Update,
                "Campaign",
                campaignId,
                $"{toAdd.Count} penerima ditambahkan ke {campaign.CampaignName}");
        }

        if (skippedOptedOut > 0)
        {
            warnings.Add($"{skippedOptedOut} kontak dilewati karena opt-out.");
        }

        if (skippedNoConsent > 0)
        {
            warnings.Add($"{skippedNoConsent} kontak dilewati karena consent belum Granted.");
        }

        if (skippedInvalidPhone > 0)
        {
            warnings.Add($"{skippedInvalidPhone} kontak dilewati karena nomor tidak valid.");
        }

        return new AddRecipientsResultDto
        {
            Added = toAdd.Count,
            SkippedAlreadyExist = alreadyExisting,
            SkippedOptedOut = skippedOptedOut,
            SkippedNoConsent = skippedNoConsent,
            SkippedInvalidPhone = skippedInvalidPhone,
            Warnings = warnings
        };
    }

    public async Task<bool> RemoveRecipientAsync(int campaignId, int recipientId)
    {
        var recipient = await _db.CampaignRecipients
            .FirstOrDefaultAsync(r => r.Id == recipientId && r.CampaignId == campaignId);

        if (recipient is null)
        {
            return false;
        }

        if (recipient.ActivityStatus != ActivityStatus.Pending)
        {
            throw new InvalidOperationException(
                "Penerima yang sudah diproses tidak dapat dihapus agar riwayat tetap utuh. Tandai sebagai Skipped.");
        }

        _db.CampaignRecipients.Remove(recipient);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<CampaignResponseDto?> StartAsync(int campaignId)
    {
        var campaign = await _db.Campaigns
            .Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .FirstOrDefaultAsync(c => c.Id == campaignId);

        if (campaign is null)
        {
            return null;
        }

        if (campaign.Status is CampaignStatus.Completed or CampaignStatus.Cancelled)
        {
            throw new InvalidOperationException("Campaign sudah selesai atau dibatalkan.");
        }

        if (campaign.Recipients.Count == 0)
        {
            throw new InvalidOperationException("Tambahkan minimal satu penerima sebelum memulai campaign.");
        }

        campaign.Status = CampaignStatus.InProgress;
        campaign.StartedAt ??= DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.StartCampaign, "Campaign", campaign.Id, $"Campaign {campaign.CampaignName} dimulai (manual processing)");

        return Map(campaign, campaign.Recipients);
    }

    public async Task<CampaignResponseDto?> CompleteAsync(int campaignId)
    {
        var campaign = await _db.Campaigns
            .Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .FirstOrDefaultAsync(c => c.Id == campaignId);

        if (campaign is null)
        {
            return null;
        }

        if (campaign.Status != CampaignStatus.InProgress)
        {
            throw new InvalidOperationException("Hanya campaign berstatus InProgress yang dapat diselesaikan.");
        }

        var remaining = campaign.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Pending);
        if (remaining > 0)
        {
            throw new InvalidOperationException(
                $"{remaining} penerima masih Pending. Proses atau tandai Skipped terlebih dahulu sebelum menyelesaikan campaign.");
        }

        campaign.Status = CampaignStatus.Completed;
        campaign.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.CompleteCampaign, "Campaign", campaign.Id, $"Campaign {campaign.CampaignName} selesai");

        return Map(campaign, campaign.Recipients);
    }

    public async Task<CampaignResponseDto?> CancelAsync(int campaignId)
    {
        var campaign = await _db.Campaigns
            .Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .FirstOrDefaultAsync(c => c.Id == campaignId);

        if (campaign is null)
        {
            return null;
        }

        if (campaign.Status == CampaignStatus.Completed)
        {
            throw new InvalidOperationException("Campaign yang sudah selesai tidak dapat dibatalkan.");
        }

        campaign.Status = CampaignStatus.Cancelled;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditAction.CancelCampaign, "Campaign", campaign.Id, $"Campaign {campaign.CampaignName} dibatalkan");

        return Map(campaign, campaign.Recipients);
    }

    public async Task<IReadOnlyList<CampaignRecipientDto>> GetRecipientsAsync(int campaignId, string? status)
    {
        var campaign = await _db.Campaigns.FirstOrDefaultAsync(c => c.Id == campaignId)
            ?? throw new KeyNotFoundException("Campaign tidak ditemukan.");

        var query = _db.CampaignRecipients
            .Include(r => r.Contact)
            .Where(r => r.CampaignId == campaignId)
            .AsQueryable();

        if (Enum.TryParse<ActivityStatus>(status, true, out var parsed))
        {
            query = query.Where(r => r.ActivityStatus == parsed);
        }

        var recipients = await query.OrderBy(r => r.RecipientNameSnapshot).ToListAsync();
        var contacts = await LoadContactsAsync(recipients.Select(r => r.ContactId).ToList());

        return recipients.Select(r => MapRecipient(r, contacts.GetValueOrDefault(r.ContactId))).ToList();
    }

    private async Task RefreshRecipientMessagesAsync(Campaign campaign)
    {
        var recipients = await _db.CampaignRecipients
            .Include(r => r.Contact)
            .Where(r => r.CampaignId == campaign.Id && r.ActivityStatus == ActivityStatus.Pending)
            .ToListAsync();

        var content = campaign.TemplateContentSnapshot ?? string.Empty;
        foreach (var recipient in recipients.Where(r => r.Contact is not null))
        {
            recipient.MessageSnapshot = _renderer.Render(content, recipient.Contact!);
        }
    }

    private async Task<Dictionary<int, Contact>> LoadContactsAsync(List<int> ids)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<int, Contact>();
        }

        return await _db.Contacts.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c);
    }

    private CampaignRecipientDto MapRecipient(CampaignRecipient r, Contact? contact)
    {
        var canProcess = contact is { IsOptedOut: false, ConsentStatus: ConsentStatus.Granted };

        return new CampaignRecipientDto        {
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
            Company = contact?.Company,
            ContactIsOptedOut = contact?.IsOptedOut ?? true,
            CanProcess = canProcess,
            ClickToChatUrl = _delivery.BuildDeliveryTarget(r.RecipientPhoneSnapshot, r.MessageSnapshot)
        };
    }

    private static CampaignProgressDto BuildProgress(ICollection<CampaignRecipient> recipients)
    {
        var total = recipients.Count;
        var pending = recipients.Count(r => r.ActivityStatus == ActivityStatus.Pending);
        var opened = recipients.Count(r => r.ActivityStatus == ActivityStatus.ChatOpened);
        var sent = recipients.Count(r => r.ActivityStatus == ActivityStatus.SentManually);
        var failed = recipients.Count(r => r.ActivityStatus == ActivityStatus.Failed);
        var skipped = recipients.Count(r => r.ActivityStatus == ActivityStatus.Skipped);
        var processed = sent + failed + skipped;

        return new CampaignProgressDto
        {
            TotalRecipients = total,
            Pending = pending,
            ChatOpened = opened,
            SentManually = sent,
            Failed = failed,
            Skipped = skipped,
            Processed = processed,
            CompletionPercentage = total == 0 ? 0 : Math.Round(processed * 100d / total, 1)
        };
    }

    private CampaignResponseDto Map(Campaign c, ICollection<CampaignRecipient> recipients) => new()
    {
        Id = c.Id,
        CampaignName = c.CampaignName,
        Description = c.Description,
        MessageTemplateId = c.MessageTemplateId,
        TemplateName = c.MessageTemplate?.TemplateName ?? "-",
        Status = c.Status.ToString(),
        ScheduledAt = c.ScheduledAt,
        StartedAt = c.StartedAt,
        CompletedAt = c.CompletedAt,
        CreatedAt = c.CreatedAt,
        UpdatedAt = c.UpdatedAt,
        Progress = BuildProgress(recipients)
    };
}
