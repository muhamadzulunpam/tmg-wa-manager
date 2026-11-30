namespace TmgWaManager.Api.Entities;

public abstract class EntityBase
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class User : EntityBase
{
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Admin;
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
}

public class Contact : EntityBase
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Selalu disimpan sebagai string bernormalisasi internasional, contoh: 6281234567890.</summary>
    public string PhoneNumber { get; set; } = string.Empty;

    public string? Email { get; set; }
    public string? Company { get; set; }
    public string? Category { get; set; }
    public string? Notes { get; set; }

    public ConsentStatus ConsentStatus { get; set; } = ConsentStatus.Unknown;
    public ConsentSource ConsentSource { get; set; } = ConsentSource.NotDocumented;
    public DateTime? ConsentAt { get; set; }

    public bool IsOptedOut { get; set; }
    public DateTime? OptedOutAt { get; set; }
    public OptOutSource? OptedOutSource { get; set; }
    public string? OptOutReason { get; set; }

    /// <summary>Asal nomor ini masuk, dipakai untuk pelaporan kualitas data.</summary>
    public string SourceChannel { get; set; } = "Manual";

    public ICollection<ContactGroupMember> GroupMemberships { get; set; } = new List<ContactGroupMember>();
    public ICollection<CampaignRecipient> CampaignRecipients { get; set; } = new List<CampaignRecipient>();
    public ICollection<ContactConsentHistory> ConsentHistory { get; set; } = new List<ContactConsentHistory>();
}

public class ContactGroup : EntityBase
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<ContactGroupMember> Members { get; set; } = new List<ContactGroupMember>();
}

public class ContactGroupMember : EntityBase
{
    public int ContactGroupId { get; set; }
    public ContactGroup? ContactGroup { get; set; }

    public int ContactId { get; set; }
    public Contact? Contact { get; set; }
}

public class MessageTemplate : EntityBase
{
    public string TemplateName { get; set; } = string.Empty;
    public string MessageContent { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<Campaign> Campaigns { get; set; } = new List<Campaign>();
}

public class Campaign : EntityBase
{
    public string CampaignName { get; set; } = string.Empty;
    public string? Description { get; set; }

    public int MessageTemplateId { get; set; }
    public MessageTemplate? MessageTemplate { get; set; }

    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public DateTime? ScheduledAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>Salinan isi template saat campaign dibuat, agar riwayat tidak berubah bila template diedit.</summary>
    public string? TemplateContentSnapshot { get; set; }

    public int CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public ICollection<CampaignRecipient> Recipients { get; set; } = new List<CampaignRecipient>();
    public ICollection<SendingActivity> Activities { get; set; } = new List<SendingActivity>();
}

public class CampaignRecipient : EntityBase
{
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }

    public int ContactId { get; set; }
    public Contact? Contact { get; set; }

    public string RecipientNameSnapshot { get; set; } = string.Empty;
    public string RecipientPhoneSnapshot { get; set; } = string.Empty;
    public string MessageSnapshot { get; set; } = string.Empty;

    public ActivityStatus ActivityStatus { get; set; } = ActivityStatus.Pending;
    public DateTime? OpenedAt { get; set; }
    public DateTime? ManuallyConfirmedAt { get; set; }
    public string? Notes { get; set; }

    public ICollection<SendingActivity> Activities { get; set; } = new List<SendingActivity>();
}

/// <summary>Log append-only dari setiap aksi admin terhadap satu penerima campaign.</summary>
public class SendingActivity : EntityBase
{
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }

    public int CampaignRecipientId { get; set; }
    public CampaignRecipient? CampaignRecipient { get; set; }

    public int ContactId { get; set; }
    public Contact? Contact { get; set; }

    public string RecipientNameSnapshot { get; set; } = string.Empty;
    public string RecipientPhoneSnapshot { get; set; } = string.Empty;
    public string MessageSnapshot { get; set; } = string.Empty;

    public ActivityStatus ActivityStatus { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime? ManuallyConfirmedAt { get; set; }
    public string? Notes { get; set; }

    public int? PerformedByUserId { get; set; }
    public User? PerformedByUser { get; set; }
}

public class ContactConsentHistory : EntityBase
{
    public int ContactId { get; set; }
    public Contact? Contact { get; set; }

    public ConsentStatus FromConsentStatus { get; set; }
    public ConsentStatus ToConsentStatus { get; set; }
    public bool FromIsOptedOut { get; set; }
    public bool ToIsOptedOut { get; set; }
    public string? Source { get; set; }
    public string? Reason { get; set; }
    public int? ChangedByUserId { get; set; }
    public User? ChangedByUser { get; set; }
}

public class AuditLog : EntityBase
{
    public int? UserId { get; set; }
    public User? User { get; set; }
    public AuditAction Action { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? Summary { get; set; }
}
