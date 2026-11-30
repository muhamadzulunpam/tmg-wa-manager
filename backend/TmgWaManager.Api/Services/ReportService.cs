using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;
using TmgWaManager.Api.Interfaces;

namespace TmgWaManager.Api.Services;

public class ReportService : IReportService
{
    private static readonly string[] ActivityOrder = { "Draft", "Ready", "InProgress", "Completed", "Cancelled" };

    private readonly TmgWaManagerDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IMessageDeliveryService _delivery;

    public ReportService(TmgWaManagerDbContext db, ICurrentUserService currentUser, IMessageDeliveryService delivery)
    {
        _db = db;
        _currentUser = currentUser;
        _delivery = delivery;
    }

    public async Task<DashboardDto> GetDashboardAsync()
    {
        var contacts = _db.Contacts.AsNoTracking();

        var summary = new DashboardSummaryDto
        {
            TotalContacts = await contacts.CountAsync(),
            ActiveContacts = await contacts.CountAsync(c => !c.IsOptedOut),
            ContactsWithConsent = await contacts.CountAsync(c => c.ConsentStatus == ConsentStatus.Granted),
            OptedOutContacts = await contacts.CountAsync(c => c.IsOptedOut),
            TotalGroups = await _db.ContactGroups.AsNoTracking().CountAsync(),
            TotalTemplates = await _db.MessageTemplates.AsNoTracking().CountAsync(),
            TotalCampaigns = await _db.Campaigns.AsNoTracking().CountAsync(),
            CompletedCampaigns = await _db.Campaigns.CountAsync(c => c.Status == CampaignStatus.Completed),
            InProgressCampaigns = await _db.Campaigns.CountAsync(c => c.Status == CampaignStatus.InProgress)
        };

        var statusCounts = await _db.CampaignRecipients
            .AsNoTracking()
            .GroupBy(r => r.ActivityStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        int CountOf(ActivityStatus status) => statusCounts.FirstOrDefault(s => s.Status == status)?.Count ?? 0;

        summary.TotalRecipients = statusCounts.Sum(s => s.Count);
        summary.MessagesRecordedSent = CountOf(ActivityStatus.SentManually);
        summary.PendingRecipients = CountOf(ActivityStatus.Pending);
        summary.FailedRecipients = CountOf(ActivityStatus.Failed);
        summary.SkippedRecipients = CountOf(ActivityStatus.Skipped);
        summary.ChatOpenedRecipients = CountOf(ActivityStatus.ChatOpened);

        // "Tidak terkirim" = penerima yang belum dikonfirmasi admin sebagai Terkirim (manual).
        summary.NotSentRecipients = summary.TotalRecipients - summary.MessagesRecordedSent;
        summary.SentPercentage = summary.TotalRecipients == 0
            ? 0
            : Math.Round(summary.MessagesRecordedSent * 100d / summary.TotalRecipients, 1);

        var campaignRows = await _db.Campaigns
            .AsNoTracking()
            .Include(c => c.Recipients)
            .OrderByDescending(c => c.CreatedAt)
            .Take(8)
            .Select(c => new
            {
                c.CampaignName,
                Sent = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.SentManually),
                Opened = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.ChatOpened),
                Skipped = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Skipped),
                Failed = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Failed)
            })
            .ToListAsync();

        var statusRows = await _db.Campaigns
            .AsNoTracking()
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var since = DateTime.UtcNow.AddMonths(6);

        var monthlyCampaigns = await _db.Campaigns
            .AsNoTracking()
            .Where(c => c.CreatedAt >= since)
            .GroupBy(c => new { c.CreatedAt.Year, c.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync();

        var monthlyRecipients = await _db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.CreatedAt >= since)
            .GroupBy(r => new { r.CreatedAt.Year, r.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync();

        var monthlySent = await _db.SendingActivities
            .AsNoTracking()
            .Where(a => a.ActivityStatus == ActivityStatus.SentManually && a.CreatedAt >= since)
            .GroupBy(a => new { a.CreatedAt.Year, a.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync();

        var months = new List<MonthlyCampaignPointDto>();
        for (var i = 5; i >= 0; i--)
        {
            var month = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-i);
            var key = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            months.Add(new MonthlyCampaignPointDto
            {
                Month = key,
                CampaignsCreated = monthlyCampaigns.FirstOrDefault(x => $"{x.Year:D4}-{x.Month:D2}" == key)?.Count ?? 0,
                RecipientsAdded = monthlyRecipients.FirstOrDefault(x => $"{x.Year:D4}-{x.Month:D2}" == key)?.Count ?? 0,
                SentManually = monthlySent.FirstOrDefault(x => $"{x.Year:D4}-{x.Month:D2}" == key)?.Count ?? 0
            });
        }

        var recent = new List<RecentActivityItemDto>();

        var latestCampaigns = await _db.Campaigns
            .AsNoTracking()
            .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
            .Take(5)
            .Select(c => new RecentActivityItemDto
            {
                Type = "Campaign",
                Title = c.CampaignName,
                Detail = c.Status.ToString(),
                OccurredAt = c.UpdatedAt ?? c.CreatedAt
            })
            .ToListAsync();
        recent.AddRange(latestCampaigns);

        var latestImports = await _db.AuditLogs
            .AsNoTracking()
            .Where(a => a.Action == AuditAction.Import)
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new RecentActivityItemDto
            {
                Type = "Import",
                Title = a.Summary ?? "Import kontak",
                Detail = a.EntityType,
                OccurredAt = a.CreatedAt
            })
            .ToListAsync();
        recent.AddRange(latestImports);

        var latestSends = await _db.SendingActivities
            .AsNoTracking()
            .Where(a => a.ActivityStatus == ActivityStatus.SentManually)
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new RecentActivityItemDto
            {
                Type = "Sending",
                Title = a.RecipientNameSnapshot,
                Detail = a.RecipientPhoneSnapshot,
                OccurredAt = a.CreatedAt
            })
            .ToListAsync();
        recent.AddRange(latestSends);

        return new DashboardDto
        {
            Summary = summary,
            ActivityByCampaign = campaignRows
                .Select(c => new CampaignActivityPointDto
                {
                    Label = c.CampaignName,
                    SentManually = c.Sent,
                    ChatOpened = c.Opened,
                    Skipped = c.Skipped,
                    Failed = c.Failed
                })
                .ToList(),
            StatusDistribution = ActivityOrder
                .Select(s => new CampaignStatusPointDto
                {
                    Status = s,
                    Count = statusRows.FirstOrDefault(r => r.Status.ToString() == s)?.Count ?? 0
                })
                .ToList(),
            MonthlyTrend = months,
            RecentActivities = recent
                .OrderByDescending(a => a.OccurredAt)
                .Take(12)
                .ToList()
        };
    }

    public async Task<CampaignReportDto> GetCampaignReportAsync(DateTime? from, DateTime? to, int? campaignId)
    {
        var query = _db.Campaigns
            .AsNoTracking()
            .Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .AsQueryable();

        if (campaignId is { } cid)
        {
            query = query.Where(c => c.Id == cid);
        }

        if (from is { } f)
        {
            query = query.Where(c => c.CreatedAt >= f);
        }

        if (to is { } t)
        {
            query = query.Where(c => c.CreatedAt <= t.AddDays(1));
        }

        var campaigns = await query.OrderBy(c => c.CampaignName).ToListAsync();

        var rows = campaigns.Select(c =>
        {
            var progress = c.Recipients.Count switch
            {
                0 => new CampaignProgressDto(),
                _ => new CampaignProgressDto
                {
                    TotalRecipients = c.Recipients.Count,
                    Pending = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Pending),
                    ChatOpened = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.ChatOpened),
                    SentManually = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.SentManually),
                    Failed = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Failed),
                    Skipped = c.Recipients.Count(r => r.ActivityStatus == ActivityStatus.Skipped)
                }
            };

            progress.Processed = progress.SentManually + progress.Failed + progress.Skipped;
            progress.CompletionPercentage = progress.TotalRecipients == 0
                ? 0
                : Math.Round(progress.Processed * 100d / progress.TotalRecipients, 1);

            return new CampaignReportRowDto
            {
                CampaignId = c.Id,
                CampaignName = c.CampaignName,
                TemplateName = c.MessageTemplate?.TemplateName ?? "-",
                Status = c.Status.ToString(),
                CreatedAt = c.CreatedAt,
                StartedAt = c.StartedAt,
                CompletedAt = c.CompletedAt,
                TotalRecipients = progress.TotalRecipients,
                Pending = progress.Pending,
                ChatOpened = progress.ChatOpened,
                SentManually = progress.SentManually,
                Failed = progress.Failed,
                Skipped = progress.Skipped,
                CompletionPercentage = progress.CompletionPercentage
            };
        }).ToList();

        var totals = new CampaignProgressDto
        {
            TotalRecipients = rows.Sum(r => r.TotalRecipients),
            Pending = rows.Sum(r => r.Pending),
            ChatOpened = rows.Sum(r => r.ChatOpened),
            SentManually = rows.Sum(r => r.SentManually),
            Failed = rows.Sum(r => r.Failed),
            Skipped = rows.Sum(r => r.Skipped)
        };

        totals.Processed = totals.SentManually + totals.Failed + totals.Skipped;
        totals.CompletionPercentage = totals.TotalRecipients == 0
            ? 0
            : Math.Round(totals.Processed * 100d / totals.TotalRecipients, 1);

        return new CampaignReportDto
        {
            Meta = new ReportMetaDto
            {
                GeneratedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
                GeneratedBy = _currentUser.DisplayName ?? _currentUser.Email ?? "-",
                DateFrom = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateTo = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            },
            Rows = rows,
            Totals = totals
        };
    }

    public Task<SystemInfoDto> GetSystemInfoAsync()
    {
        return Task.FromResult(new SystemInfoDto
        {
            ApplicationName = "TMG WA Manager",
            Version = "1.0.0",
            ActiveDeliveryChannel = _delivery.ChannelKey,
            CloudApiConfigured = false,
            Channels = new[]
            {
                new DeliveryChannelDto
                {
                    Key = "ClickToChat",
                    Label = "WhatsApp Business + Click to Chat",
                    IsImplemented = true,
                    Description = "Aplikasi menyiapkan pesan dan tautan wa.me. Admin menekan Send manual di WhatsApp."
                },
                new DeliveryChannelDto
                {
                    Key = "WhatsAppCloudApi",
                    Label = "WhatsApp Cloud API (Meta)",
                    IsImplemented = false,
                    Description = "Belum diimplementasikan. Butuh langganan Meta Business, nomor terverifikasi, dan template yang disetujui Meta."
                }
            }
        });
    }

    public async Task<PagedResultDto<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 25 : pageSize;

        var total = await _db.AuditLogs.CountAsync();
        var items = await _db.AuditLogs
            .AsNoTracking()
            .Include(a => a.User)
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto
            {
                Id = a.Id,
                User = a.User == null ? "Sistem" : a.User.DisplayName,
                Action = a.Action.ToString(),
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                Summary = a.Summary,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync();

        return new PagedResultDto<AuditLogDto>
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }
}
