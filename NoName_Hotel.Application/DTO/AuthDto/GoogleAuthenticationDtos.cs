using System.ComponentModel.DataAnnotations;

namespace NoName_Hotel.Application.DTO.AuthDto;

public record GoogleChallengeRequest([Required, RegularExpression("^(signin|signup)$")] string Purpose);
public record GoogleCredentialRequest(Guid AttemptId, [Required, MaxLength(8192)] string Credential);
public record GoogleLinkChallengeRequest([Required, MaxLength(1024)] string CurrentPassword);
public sealed record GooglePasswordSetupRequest
{
    public Guid AttemptId { get; init; }
    [Required, MaxLength(8192)] public string Credential { get; init; } = "";
    [Required, MaxLength(1024)] public string NewPassword { get; init; } = "";
    [Required, Compare(nameof(NewPassword))] public string ConfirmNewPassword { get; init; } = "";
}
public record GoogleChallengeResponse(Guid AttemptId, string Nonce, int ExpiresInSeconds = 300);
public record GoogleSignInResult(BrowserSessionTokens? Session, bool VerificationRequired);
