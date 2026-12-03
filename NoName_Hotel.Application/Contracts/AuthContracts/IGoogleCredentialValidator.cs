namespace NoName_Hotel.Application.Contracts.AuthContracts;

public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? HostedDomain,
    string FirstName, string LastName, string Nonce);

public interface IGoogleCredentialValidator
{
    // Implementations must cryptographically validate BEFORE returning any claims.
    Task<GoogleIdentity?> ValidateAsync(string credential, CancellationToken cancellationToken);
}
