using System.ComponentModel.DataAnnotations;

namespace TmgWaManager.Api.DTOs;

// ---------- Campaigns ----------

public class CampaignResponseDto
{
    public int Id { get; set; }
    public string CampaignName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int MessageTemplateId { get; set; }
    public string TemplateName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime? ScheduledAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public CampaignProgressDto Progress { get; set; } = new();
}

public class CampaignDetailDto : CampaignResponseDto
{
    public string TemplateContent { get; set; } = string.Empty;
    public IReadOnlyList<CampaignRecipientDto> Recipients { get; set; } = Array.Empty<CampaignRecipientDto>();
}

public class CampaignProgressDto
{
    public int TotalRecipients { get; set; }
    public int Pending { get; set; }
    public int ChatOpened { get; set; }
    public int SentManually { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public int Processed { get; set; }
    public double CompletionPercentage { get; set; }
}

public class CampaignUpsertRequestDto
{
    [Required(ErrorMessage = "Nama campaign wajib diisi")]
    [StringLength(200)]
    public string CampaignName { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Template wajib dipilih")]
    public int MessageTemplateId { get; set; }

    public DateTime? ScheduledAt { get; set; }
}

public class CampaignRecipientDto
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public int ContactId { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string RecipientPhone { get; set; } = string.Empty;
    public string MessageSnapshot { get; set; } = string.Empty;
    public string ActivityStatus { get; set; } = string.Empty;
    public DateTime? OpenedAt { get; set; }
    public DateTime? ManuallyConfirmedAt { get; set; }
    public string? Notes { get; set; }
    public string? Company { get; set; }
    public bool ContactIsOptedOut { get; set; }

    /// <summary>Kontak masih consent + tidak opt-out, jadi boleh diproses click-to-chat.</summary>
    public bool CanProcess { get; set; }

    /// <summary>wa.me/{phone}?text={encoded} — dibuat server agar konsisten dan aman.</summary>
    public string ClickToChatUrl { get; set; } = string.Empty;
}

public class AddRecipientsRequestDto
{
    /// <summary>Id kontak individual.</summary>
    public List<int> ContactIds { get; set; } = new();

    /// <summary>Id grup; seluruh kontak eligible dalam grup akan ditambahkan.</summary>
    public List<int> GroupIds { get; set; } = new();
}

public class AddRecipientsResultDto
{
    public int Added { get; set; }
    public int SkippedAlreadyExist { get; set; }
    public int SkippedOptedOut { get; set; }
    public int SkippedNoConsent { get; set; }
    public int SkippedInvalidPhone { get; set; }
    public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
}

public class CampaignRecipientStatusUpdateDto
{
    [StringLength(2000)]
    public string? Notes { get; set; }
}

// ---------- Sending activities ----------

public class SendingActivityDto
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public string CampaignName { get; set; } = string.Empty;
    public int CampaignRecipientId { get; set; }
    public int ContactId { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string RecipientPhone { get; set; } = string.Empty;
    public string MessageSnapshot { get; set; } = string.Empty;
    public string ActivityStatus { get; set; } = string.Empty;
    public DateTime? OpenedAt { get; set; }
    public DateTime? ManuallyConfirmedAt { get; set; }
    public string? Notes { get; set; }
    public string? PerformedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

// ---------- Reports ----------

public class DashboardSummaryDto
{
    public int TotalContacts { get; set; }
    public int ActiveContacts { get; set; }
    public int ContactsWithConsent { get; set; }
    public int OptedOutContacts { get; set; }
    public int TotalGroups { get; set; }
    public int TotalTemplates { get; set; }
    public int TotalCampaigns { get; set; }
    public int CompletedCampaigns { get; set; }
    public int InProgressCampaigns { get; set; }
    public int MessagesRecordedSent { get; set; }
    public int PendingRecipients { get; set; }
    public int FailedRecipients { get; set; }
    public int SkippedRecipients { get; set; }
    public int ChatOpenedRecipients { get; set; }

    /// <summary>Seluruh penerima dari semua campaign (basis persentase terkirim).</summary>
    public int TotalRecipients { get; set; }

    /// <summary>Penerima yang belum berstatus Terkirim (manual): menunggu, chat dibuka, gagal, dan dilewati.</summary>
    public int NotSentRecipients { get; set; }

    /// <summary>Persentase penerima yang sudah dikonfirmasi terkirim, dibulatkan satu desimal.</summary>
    public double SentPercentage { get; set; }
}

public class CampaignActivityPointDto
{
    public string Label { get; set; } = string.Empty;
    public int SentManually { get; set; }
    public int ChatOpened { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
}

public class CampaignStatusPointDto
{
    public string Status { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class MonthlyCampaignPointDto
{
    public string Month { get; set; } = string.Empty;
    public int CampaignsCreated { get; set; }
    public int RecipientsAdded { get; set; }
    public int SentManually { get; set; }
}

public class RecentActivityItemDto
{
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public DateTime OccurredAt { get; set; }
}

public class DashboardDto
{
    public DashboardSummaryDto Summary { get; set; } = new();
    public IReadOnlyList<CampaignActivityPointDto> ActivityByCampaign { get; set; } = Array.Empty<CampaignActivityPointDto>();
    public IReadOnlyList<CampaignStatusPointDto> StatusDistribution { get; set; } = Array.Empty<CampaignStatusPointDto>();
    public IReadOnlyList<MonthlyCampaignPointDto> MonthlyTrend { get; set; } = Array.Empty<MonthlyCampaignPointDto>();
    public IReadOnlyList<RecentActivityItemDto> RecentActivities { get; set; } = Array.Empty<RecentActivityItemDto>();
}

public class CampaignReportRowDto
{
    public int CampaignId { get; set; }
    public string CampaignName { get; set; } = string.Empty;
    public string TemplateName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int TotalRecipients { get; set; }
    public int Pending { get; set; }
    public int ChatOpened { get; set; }
    public int SentManually { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public double CompletionPercentage { get; set; }
}

public class ReportMetaDto
{
    public string GeneratedAtUtc { get; set; } = string.Empty;
    public string GeneratedBy { get; set; } = string.Empty;
    public string? DateFrom { get; set; }
    public string? DateTo { get; set; }
    public string Disclaimer { get; set; } =
        "Angka Sent/Failed/Skipped adalah catatan manual admin, bukan konfirmasi delivery resmi dari WhatsApp.";
}

public class CampaignReportDto
{
    public ReportMetaDto Meta { get; set; } = new();
    public IReadOnlyList<CampaignReportRowDto> Rows { get; set; } = Array.Empty<CampaignReportRowDto>();
    public CampaignProgressDto Totals { get; set; } = new();
}

// ---------- Settings / audit ----------

public class AuditLogDto
{
    public int Id { get; set; }
    public string? User { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? Summary { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class DeliveryChannelDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool IsImplemented { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class SystemInfoDto
{
    public string ApplicationName { get; set; } = "TMG WA Manager";
    public string Version { get; set; } = "1.0.0";
    public string ActiveDeliveryChannel { get; set; } = "ClickToChat";
    public bool CloudApiConfigured { get; set; }
    public IReadOnlyList<DeliveryChannelDto> Channels { get; set; } = Array.Empty<DeliveryChannelDto>();
}
