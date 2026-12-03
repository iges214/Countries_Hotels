using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.Services.AuthServices;
using System.Text.Json;

namespace NoName_Hotel.Infrastructure.Authentication;

public sealed class GoogleCredentialValidator(IOptions<GoogleAuthenticationOptions> options) : IGoogleCredentialValidator
{
    public async Task<GoogleIdentity?> ValidateAsync(string credential, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured || credential.Length > 8192) return null;
        try
        {
            // The SDK verifies Google's signature/rotating certificates, issuer, audience,
            // expiry and issued-at. Never use tokeninfo as a production validator.
            var payload = await GoogleJsonWebSignature.ValidateAsync(credential, new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = [options.Value.ClientId], ExpirationTimeClockTolerance = TimeSpan.Zero
            }).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            using var document = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(credential.Split('.')[1]));
            var claims = document.RootElement;
            if (claims.TryGetProperty("azp", out var azp) && azp.GetString() != options.Value.ClientId) return null;
            if (claims.GetProperty("aud").ValueKind == JsonValueKind.Array && !claims.TryGetProperty("azp", out _)) return null;
            if (string.IsNullOrWhiteSpace(payload.Subject) || payload.Subject.Length > 255
                || string.IsNullOrWhiteSpace(payload.Email) || payload.Email.Length > 254 || string.IsNullOrWhiteSpace(payload.Nonce)) return null;
            return new(payload.Subject, payload.Email, payload.EmailVerified, payload.HostedDomain,
                payload.GivenName ?? "", payload.FamilyName ?? "", payload.Nonce);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidJwtException or JsonException or FormatException or ArgumentException or IndexOutOfRangeException)
        { return null; }
        // Transport/timeout failures propagate as unavailability, never as valid identity.
    }
}
