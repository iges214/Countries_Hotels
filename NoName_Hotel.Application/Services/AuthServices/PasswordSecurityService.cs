using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Validation;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class PasswordSecurityService(IHotelRepository db, UserManager<ApplicationUser> users, TimeProvider clock)
{
    public Task<Result> ChangeAsync(string userId, ChangePasswordDto dto) => db.ExecuteSerializableAsync(async () =>
    {
        var errors = DtoValidation.Errors(dto);
        if (errors.Length > 0) return Result.BadRequest(errors);
        if (!await db.LockAccountAsync(userId)) return Result.BadRequest(new Error(ErrorCodes.Validation, "Account is unavailable."));
        var user = (await users.FindByIdAsync(userId))!;
        if (!await users.HasPasswordAsync(user))
            return Result.BadRequest(new Error(ErrorCodes.Validation, "Use Set password and verify your Google account first."));
        var changed = await users.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
        if (!changed.Succeeded) return IdentityFailure(changed);
        await CompleteAsync(user);
        return Result.Success();
    });

    // Called ONLY inside the same account-locked transaction as the Identity change.
    // Credential changes intentionally affect this owner; unrelated accounts stay untouched.
    public async Task CompleteAsync(ApplicationUser user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        user.CredentialsChangedAtUtc = now;
        if (!(await users.UpdateAsync(user)).Succeeded)
            throw new InvalidOperationException("Credential update could not be committed.");
        await db.Query<BrowserSession>().Where(s => s.UserId == user.Id && !s.Revoked)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Revoked, true));
        await db.Query<PasswordRecoveryState>().Where(s => s.UserId == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.ProtectedOtpHash, (string?)null)
                .SetProperty(v => v.GrantHash, (string?)null).SetProperty(v => v.GrantExpiresAt, (DateTime?)null)
                .SetProperty(v => v.UpdatedAt, now));
        await db.Query<GoogleAuthenticationAttempt>().Where(s => s.UserId == user.Id && s.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.ConsumedAt, now));
    }

    public static Result IdentityFailure(IdentityResult result) => Result.BadRequest(result.Errors.Select(e =>
        new Error(ErrorCodes.Validation, e.Description)).ToArray());
}
