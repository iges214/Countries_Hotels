namespace NoName_Hotel.Domain.Entities.Models;

// Durable request receipt for every syntactically valid address, including unknowns.
// Email is encrypted with Data Protection; no OTP or Google credential is queued.
public sealed class PasswordRecoveryRequest
{
    public Guid Id { get; set; }
    public required string ProtectedEmail { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ClaimedAt { get; set; }
}

// One current generation per account. A resend replaces both OTP and reset grant.
public sealed class PasswordRecoveryState
{
    public required string UserId { get; set; }
    public Guid ChallengeId { get; set; }
    public string? ProtectedOtpHash { get; set; }
    public string Salt { get; set; } = "";
    public DateTime OtpExpiresAt { get; set; }
    public DateTime FailureWindowStart { get; set; }
    public int FailedAttempts { get; set; }
    public string SecurityStampHash { get; set; } = "";
    public string? GrantHash { get; set; }
    public DateTime? GrantExpiresAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class GoogleAuthenticationAttempt
{
    public Guid Id { get; set; }
    public required string NonceHash { get; set; }
    public required string BrowserHash { get; set; }
    public required string Purpose { get; set; }
    public string? UserId { get; set; }
    public string? SessionId { get; set; }
    public string? SecurityStampHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
