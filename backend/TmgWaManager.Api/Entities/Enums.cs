namespace TmgWaManager.Api.Entities;

public enum UserRole
{
    Admin
}

/// <summary>
/// Status izin menghubungi. Hanya <see cref="Granted"/> yang boleh dijadikan penerima campaign.
/// </summary>
public enum ConsentStatus
{
    Unknown = 0,
    Granted = 1,
    Declined = 2
}

public enum ConsentSource
{
    NotDocumented = 0,
    ManualInput = 1,
    ExcelImport = 2,
    DirectReply = 3,
    Form = 4
}

public enum CampaignStatus
{
    Draft = 0,
    Ready = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

/// <summary>
/// Status aktivitas pengiriman manual. Ini BUKAN status delivery WhatsApp:
/// ChatOpened hanya berarti tautan click-to-chat dibuka, SentManually butuh konfirmasi admin.
/// </summary>
public enum ActivityStatus
{
    Pending = 0,
    ChatOpened = 1,
    SentManually = 2,
    Failed = 3,
    Skipped = 4
}

public enum OptOutSource
{
    DirectReply = 0,
    PhoneCall = 1,
    Email = 2,
    InPerson = 3,
    AdminDecision = 4,
    Import = 5
}

public enum AuditAction
{
    Login = 0,
    LoginFailed = 1,
    Create = 2,
    Update = 3,
    Delete = 4,
    Import = 5,
    Export = 6,
    StartCampaign = 7,
    CancelCampaign = 8,
    CompleteCampaign = 9,
    RecordActivity = 10,
    OptOut = 11,
    OptIn = 12
}
