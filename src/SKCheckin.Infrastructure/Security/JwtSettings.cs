namespace SKCheckin.Infrastructure.Security;

public class JwtSettings
{
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 60;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Secret) ||
            Secret.Contains("OVERRIDE_VIA") ||
            Secret.Contains("CHANGE_ME") ||
            Secret.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT Secret is not configured properly. " +
                "Set a strong secret (>= 32 chars) via environment variable 'JwtSettings__Secret'.");
        }
    }
}
