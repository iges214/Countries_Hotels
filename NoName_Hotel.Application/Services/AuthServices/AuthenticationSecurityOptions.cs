using System.Security.Cryptography;
using System.Text;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class GoogleAuthenticationOptions
{
    public bool Enabled { get; set; }
    public string ClientId { get; set; } = "";
    public string[] AllowedOrigins { get; set; } = ["https://igeshotel.online"];
    public bool IsConfigured => Enabled && ClientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
        && AllowedOrigins.Length > 0;
}

public sealed class PasswordRecoveryOptions
{
    public bool WorkerEnabled { get; set; } = true;
    public const int CodeLifetimeMinutes = 10;
    public const int GrantLifetimeMinutes = 5;
    public const int MaximumFailures = 5;
}

public static class AuthenticationSecrets
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static string Random() => Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    public static bool EqualHash(string stored, string candidate)
    {
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(stored), Convert.FromHexString(Hash(candidate))); }
        catch (FormatException) { return false; }
    }
}
