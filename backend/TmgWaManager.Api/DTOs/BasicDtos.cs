using System.ComponentModel.DataAnnotations;

namespace TmgWaManager.Api.DTOs;

public class ErrorResultDto
{
    public string Message { get; set; } = string.Empty;
    public Dictionary<string, string[]> Fields { get; set; } = new();
}

public class PagedResultDto<T>
{
    public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

// ---------- Auth ----------

public class LoginRequestDto
{
    [Required(ErrorMessage = "Email wajib diisi")]
    [EmailAddress(ErrorMessage = "Format email tidak valid")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password wajib diisi")]
    public string Password { get; set; } = string.Empty;
}

public class AuthResponseDto
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public UserProfileDto User { get; set; } = new();
}

public class UserProfileDto
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public DateTime? LastLoginAt { get; set; }
}

// ---------- Contacts ----------

public class ContactResponseDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Company { get; set; }
    public string? Category { get; set; }
    public string? Notes { get; set; }
    public string ConsentStatus { get; set; } = string.Empty;
    public string ConsentSource { get; set; } = string.Empty;
    public DateTime? ConsentAt { get; set; }
    public bool IsOptedOut { get; set; }
    public DateTime? OptedOutAt { get; set; }
    public string? OptedOutSource { get; set; }
    public string? OptOutReason { get; set; }
    public string SourceChannel { get; set; } = string.Empty;
    public bool IsEligibleRecipient { get; set; }
    public IReadOnlyList<ContactGroupOptionDto> Groups { get; set; } = Array.Empty<ContactGroupOptionDto>();
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class ContactUpsertRequestDto
{
    [Required(ErrorMessage = "Nama wajib diisi")]
    [StringLength(200, ErrorMessage = "Nama maksimal 200 karakter")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nomor HP wajib diisi")]
    [StringLength(30, ErrorMessage = "Nomor HP maksimal 30 karakter")]
    public string PhoneNumber { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Format email tidak valid")]
    [StringLength(200)]
    public string? Email { get; set; }

    [StringLength(200)]
    public string? Company { get; set; }

    [StringLength(100)]
    public string? Category { get; set; }

    [StringLength(2000)]
    public string? Notes { get; set; }

    /// <summary>Unknown | Granted | Declined</summary>
    public string? ConsentStatus { get; set; }

    /// <summary>NotDocumented | ManualInput | ExcelImport | DirectReply | Form</summary>
    public string? ConsentSource { get; set; }

    public DateTime? ConsentAt { get; set; }

    /// <summary>Id grup yang akan di-assign ke kontak ini. Null berarti tidak mengubah keanggotaan.</summary>
    public List<int>? GroupIds { get; set; }
}

public class OptOutRequestDto
{
    [Required(ErrorMessage = "Sumber opt-out wajib diisi")]
    public string Source { get; set; } = "DirectReply";

    [StringLength(1000)]
    public string? Reason { get; set; }

    public DateTime? OccurredAt { get; set; }
}

public class OptInRequestDto
{
    [StringLength(1000)]
    public string? Reason { get; set; }

    public DateTime? OccurredAt { get; set; }
}

public class ConsentHistoryDto
{
    public int Id { get; set; }
    public int ContactId { get; set; }
    public string FromConsentStatus { get; set; } = string.Empty;
    public string ToConsentStatus { get; set; } = string.Empty;
    public bool FromIsOptedOut { get; set; }
    public bool ToIsOptedOut { get; set; }
    public string? Source { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
}

// ---------- Groups ----------

public class ContactGroupResponseDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int MemberCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class ContactGroupOptionDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ContactGroupUpsertRequestDto
{
    [Required(ErrorMessage = "Nama grup wajib diisi")]
    [StringLength(150)]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }
}

public class GroupMembersRequestDto
{
    [Required]
    public List<int> ContactIds { get; set; } = new();
}

// ---------- Templates ----------

public class MessageTemplateResponseDto
{
    public int Id { get; set; }
    public string TemplateName { get; set; } = string.Empty;
    public string MessageContent { get; set; } = string.Empty;
    public string? Description { get; set; }
    public IReadOnlyList<string> Variables { get; set; } = Array.Empty<string>();
    public int UsageCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class MessageTemplateUpsertRequestDto
{
    [Required(ErrorMessage = "Nama template wajib diisi")]
    [StringLength(150)]
    public string TemplateName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Isi pesan wajib diisi")]
    [StringLength(4000, ErrorMessage = "Isi pesan maksimal 4000 karakter")]
    public string MessageContent { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }
}

public class TemplatePreviewRequestDto
{
    [Required(ErrorMessage = "Isi pesan wajib diisi")]
    public string MessageContent { get; set; } = string.Empty;

    /// <summary>Kontak contoh yang dipakai untuk merender preview.</summary>
    [MinLength(1, ErrorMessage = "Pilih minimal 1 kontak untuk preview")]
    [MaxLength(20, ErrorMessage = "Preview maksimal 20 kontak")]
    public List<int> ContactIds { get; set; } = new();
}

public class TemplatePreviewItemDto
{
    public int ContactId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string RenderedMessage { get; set; } = string.Empty;
    public IReadOnlyList<string> MissingVariables { get; set; } = Array.Empty<string>();
}

// ---------- Import ----------

public class ImportContactRowDto
{
    public int RowNumber { get; set; }
    public string? Name { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public string? Group { get; set; }
}

public class ImportPreviewRequestDto
{
    [Required(ErrorMessage = "Baris data wajib dikirim")]
    public List<ImportContactRowDto> Rows { get; set; } = new();

    /// <summary>Bari Grup tujuan bila kolom Group kosong.</summary>
    public int? DefaultGroupId { get; set; }

    /// <summary>Unknown | Granted | Declined</summary>
    public string ConsentStatus { get; set; } = "Unknown";

    public bool DryRun { get; set; } = true;
}

public enum ImportRowDecision
{
    Valid,
    Invalid,
    Duplicate,
    WillImport
}

public class ImportRowResultDto
{
    public int RowNumber { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string? NormalizedPhone { get; set; }
    public string? FullName { get; set; }
    public string? GroupName { get; set; }
    public string? Message { get; set; }
}

public class ImportPreviewResponseDto
{
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int InvalidRows { get; set; }
    public int DuplicateRows { get; set; }
    public int ImportedRows { get; set; }
    public int CreatedGroups { get; set; }
    public IReadOnlyList<ImportRowResultDto> Rows { get; set; } = Array.Empty<ImportRowResultDto>();
}
