using TmgWaManager.Api.DTOs;
using TmgWaManager.Api.Entities;

namespace TmgWaManager.Api.Interfaces;

public interface ICurrentUserService
{
    int? UserId { get; }
    string? Email { get; }
    string? DisplayName { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string storedHash);
}

public interface IJwtTokenGenerator
{
    (string Token, DateTime ExpiresAtUtc) Generate(User user);
}

public interface IAuthService
{
    Task<AuthResponseDto> LoginAsync(LoginRequestDto request);
    Task<UserProfileDto?> GetCurrentProfileAsync();
}

public interface IAuditService
{
    Task LogAsync(AuditAction action, string entityType, object? entityId = null, string? summary = null);
}

/// <summary>
/// Abstraksi pengiriman pesan. Implementasi MVP: <c>ClickToChatDeliveryService</c>.
/// Implementasi masa depan: <c>WhatsAppCloudApiService</c> tanpa mengubah logic campaign/kontak.
/// </summary>
public interface IMessageDeliveryService
{
    string ChannelKey { get; }
    string ChannelLabel { get; }
    bool IsAutomated { get; }

    /// <summary>Membentuk alamat yang dipakai admin untuk melanjutkan ke WhatsApp.</summary>
    string BuildDeliveryTarget(string internationalPhone, string message);

    Task<DeliveryReadinessDto> AssessReadinessAsync(Contact contact, string message);
}

public class DeliveryReadinessDto
{
    public bool CanDeliver { get; set; }
    public string? Reason { get; set; }
    public string TargetUrl { get; set; } = string.Empty;
}

public interface IPhoneNormalizationService
{
    /// <summary>Menghasilkan nomor internasional (62...) atau null bila tidak valid.</summary>
    string? Normalize(string? rawPhone);

    bool IsValid(string? rawPhone, out string? normalized, out string? error);

    string ToWhatsAppDigits(string internationalPhone);
}

public interface ITemplateRendererService
{
    IReadOnlyList<string> ExtractVariables(string content);
    string Render(string content, Contact contact);
    IReadOnlyList<string> FindMissingVariables(string content, Contact contact);
}

public interface IContactService
{
    Task<PagedResultDto<ContactResponseDto>> GetAsync(
        string? search, int? groupId, string? consentStatus, bool? optedOut, int page, int pageSize);
    Task<ContactResponseDto?> GetByIdAsync(int id);
    Task<ContactResponseDto> CreateAsync(ContactUpsertRequestDto request);
    Task<ContactResponseDto?> UpdateAsync(int id, ContactUpsertRequestDto request);
    Task<bool> DeleteAsync(int id);
    Task<IReadOnlyList<ConsentHistoryDto>> GetConsentHistoryAsync(int contactId);
    Task<ContactResponseDto> SetOptOutAsync(int contactId, OptOutRequestDto request);
    Task<ContactResponseDto> SetOptInAsync(int contactId, OptInRequestDto request);
    Task<ImportPreviewResponseDto> ImportAsync(ImportPreviewRequestDto request);
    Task<IReadOnlyList<ContactLookupDto>> GetEligibleLookupAsync(int? groupId);
}

public class ContactLookupDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? Company { get; set; }
}

public interface IContactGroupService
{
    Task<IReadOnlyList<ContactGroupResponseDto>> GetAsync();
    Task<ContactGroupResponseDto> CreateAsync(ContactGroupUpsertRequestDto request);
    Task<ContactGroupResponseDto?> UpdateAsync(int id, ContactGroupUpsertRequestDto request);
    Task<bool> DeleteAsync(int id);
    Task<IReadOnlyList<ContactLookupDto>> GetMembersAsync(int groupId);
    Task<int> AddMembersAsync(int groupId, GroupMembersRequestDto request);
    Task<int> RemoveMembersAsync(int groupId, GroupMembersRequestDto request);
}

public interface IMessageTemplateService
{
    Task<IReadOnlyList<MessageTemplateResponseDto>> GetAsync();
    Task<MessageTemplateResponseDto?> GetByIdAsync(int id);
    Task<MessageTemplateResponseDto> CreateAsync(MessageTemplateUpsertRequestDto request);
    Task<MessageTemplateResponseDto?> UpdateAsync(int id, MessageTemplateUpsertRequestDto request);
    Task<bool> DeleteAsync(int id);
    Task<IReadOnlyList<TemplatePreviewItemDto>> PreviewAsync(TemplatePreviewRequestDto request);
}

public interface ICampaignService
{
    Task<IReadOnlyList<CampaignResponseDto>> GetAsync(
        string? status,
        string? search,
        int? month = null,
        int? year = null,
        int? campaignId = null);
    Task<CampaignDetailDto?> GetByIdAsync(int id);
    Task<CampaignResponseDto> CreateAsync(CampaignUpsertRequestDto request);
    Task<CampaignResponseDto?> UpdateAsync(int id, CampaignUpsertRequestDto request);
    Task<bool> DeleteAsync(int id);
    Task<AddRecipientsResultDto> AddRecipientsAsync(int campaignId, AddRecipientsRequestDto request);
    Task<bool> RemoveRecipientAsync(int campaignId, int recipientId);
    Task<CampaignResponseDto?> StartAsync(int campaignId);
    Task<CampaignResponseDto?> CompleteAsync(int campaignId);
    Task<CampaignResponseDto?> CancelAsync(int campaignId);
    Task<IReadOnlyList<CampaignRecipientDto>> GetRecipientsAsync(int campaignId, string? status);
}

public interface ISendingActivityService
{
    Task<CampaignRecipientDto> MarkOpenedAsync(int recipientId, CampaignRecipientStatusUpdateDto request);
    Task<CampaignRecipientDto> ConfirmSentAsync(int recipientId, CampaignRecipientStatusUpdateDto request);
    Task<CampaignRecipientDto> MarkFailedAsync(int recipientId, CampaignRecipientStatusUpdateDto request);
    Task<CampaignRecipientDto> MarkSkippedAsync(int recipientId, CampaignRecipientStatusUpdateDto request);
    Task<PagedResultDto<SendingActivityDto>> GetHistoryAsync(
        int? campaignId, string? search, string? status, DateTime? from, DateTime? to, int page, int pageSize);
    Task<IReadOnlyList<SendingActivityDto>> GetCampaignActivitiesAsync(int campaignId);
}

public interface IReportService
{
    Task<DashboardDto> GetDashboardAsync();
    Task<CampaignReportDto> GetCampaignReportAsync(DateTime? from, DateTime? to, int? campaignId);
    Task<SystemInfoDto> GetSystemInfoAsync();
    Task<PagedResultDto<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize);
}
