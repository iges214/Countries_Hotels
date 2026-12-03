using System.ComponentModel.DataAnnotations;

namespace NoName_Hotel.Application.DTO.AuthDto;

public record AccountDto(string FirstName, string LastName, string Email);
public record UpdateAccountDto([Required, MaxLength(100)] string FirstName, [Required, MaxLength(100)] string LastName);
public sealed record ChangePasswordDto
{
    public ChangePasswordDto() { }
    public ChangePasswordDto(string currentPassword, string newPassword, string? confirmNewPassword = null) =>
        (CurrentPassword, NewPassword, ConfirmNewPassword) = (currentPassword, newPassword, confirmNewPassword ?? "");
    [Required, MaxLength(1024)] public string CurrentPassword { get; init; } = "";
    [Required, MaxLength(1024)] public string NewPassword { get; init; } = "";
    [Required, Compare(nameof(NewPassword))] public string ConfirmNewPassword { get; init; } = "";
}
public record ForgotPasswordDto([Required, EmailAddress, MaxLength(254)] string Email);
public record ResendVerificationDto([Required, EmailAddress, MaxLength(254)] string Email);
public record ConfirmEmailDto([Required, MaxLength(450)] string UserId, [Required, MaxLength(4096)] string Token);
public sealed record ResetPasswordDto
{
    public ResetPasswordDto() { }
    public ResetPasswordDto(string recoveryToken, string newPassword, string confirmNewPassword) =>
        (RecoveryToken, NewPassword, ConfirmNewPassword) = (recoveryToken, newPassword, confirmNewPassword);
    [Required, MaxLength(128)] public string RecoveryToken { get; init; } = "";
    [Required, MaxLength(1024)] public string NewPassword { get; init; } = "";
    [Required, Compare(nameof(NewPassword))] public string ConfirmNewPassword { get; init; } = "";
}
public record VerifyRecoveryCodeDto(Guid ChallengeId, [Required, RegularExpression("^[0-9]{6}$")] string Code);
public record RecoveryRequestResponse(Guid ChallengeId, int ResendAfterSeconds = 60, int ExpiresInSeconds = 600);
public record RecoveryAuthorizationResponse(string RecoveryToken, int ExpiresInSeconds = 300);
public record AccountSecurityDto(bool HasPassword, bool GoogleLinked);
