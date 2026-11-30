namespace TmgWaManager.Api.Configuration;

public class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "TmgWaManager.Api";
    public string Audience { get; set; } = "TmgWaManager.Web";
    public int ExpiryMinutes { get; set; } = 480;
}

public class SeedAdminSettings
{
    public const string SectionName = "SeedAdmin";

    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Administrator TMG";
}

public class CorsSettings
{
    public const string SectionName = "Cors";
    public const string PolicyName = "TmgWaManagerClient";

    public string[] AllowedOrigins { get; set; } = Array.Empty<string>();
}
