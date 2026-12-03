using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Validation;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class GoogleAuthenticationService(IHotelRepository db, UserManager<ApplicationUser> users,
    IGoogleCredentialValidator validator, IOptions<GoogleAuthenticationOptions> configured, IConfiguration configuration,
    IEmailVerificationStore verificationStore, EmailVerificationService verification, BrowserSessionService sessions,
    PasswordSecurityService passwordSecurity, TimeProvider clock)
{
    private static readonly Error Invalid = new(ErrorCodes.BadRequest, "Google sign-in could not be verified. Please start again.");
    private static readonly Error LinkRequired = new(ErrorCodes.Conflict, "Use your existing sign-in method, then connect Google from account settings. No accounts have been merged.");
    public GoogleAuthenticationOptions Options => configured.Value;

    public async Task<Result<GoogleChallengeResponse>> ChallengeAsync(string purpose, string browserSecret,
        string? userId = null, string? sessionId = null, string? currentPassword = null, CancellationToken ct = default)
    {
        if (!Options.IsConfigured) return Result<GoogleChallengeResponse>.Failure(new Error(ErrorCodes.Unavailable, "Google sign-in is currently unavailable."));
        if (purpose is not ("signin" or "signup" or "link" or "password")) return Result<GoogleChallengeResponse>.BadRequest(Invalid);
        string? stampHash = null;
        if (purpose is "link" or "password")
        {
            var owner = userId is null ? null : await users.FindByIdAsync(userId);
            if (owner is null || string.IsNullOrEmpty(sessionId) || await users.IsLockedOutAsync(owner)) return Result<GoogleChallengeResponse>.BadRequest(Invalid);
            if (purpose == "link")
            {
                if (!await users.HasPasswordAsync(owner) || string.IsNullOrEmpty(currentPassword)
                    || !await users.CheckPasswordAsync(owner, currentPassword))
                {
                    await users.AccessFailedAsync(owner);
                    return Result<GoogleChallengeResponse>.BadRequest(new Error(ErrorCodes.Validation, "The current password could not be verified."));
                }
                await users.ResetAccessFailedCountAsync(owner);
            }
            else if (await users.HasPasswordAsync(owner) || !(await users.GetLoginsAsync(owner)).Any(l => l.LoginProvider == "Google"))
                return Result<GoogleChallengeResponse>.BadRequest(Invalid);
            stampHash = AuthenticationSecrets.Hash(owner.SecurityStamp ?? "");
        }
        var nonce = AuthenticationSecrets.Random();
        var now = clock.GetUtcNow().UtcDateTime;
        var attempt = new GoogleAuthenticationAttempt
        {
            Id = Guid.NewGuid(), NonceHash = AuthenticationSecrets.Hash(nonce), BrowserHash = AuthenticationSecrets.Hash(browserSecret),
            Purpose = purpose, UserId = userId, SessionId = sessionId, SecurityStampHash = stampHash,
            CreatedAt = now, ExpiresAt = now.AddMinutes(5)
        };
        db.Add(attempt);
        await db.SaveChangesAsync(ct);
        return Result<GoogleChallengeResponse>.Success(new(attempt.Id, nonce));
    }

    private async Task<(GoogleIdentity Identity, GoogleAuthenticationAttempt Attempt)?> ConsumeAsync(GoogleCredentialRequest dto,
        string browserSecret, string[] purposes, string? userId, string? sessionId, CancellationToken ct)
    {
        if (!Options.IsConfigured || string.IsNullOrWhiteSpace(dto.Credential) || dto.Credential.Length > 8192
            || DtoValidation.Errors(dto).Length > 0 || string.IsNullOrEmpty(browserSecret)) return null;
        var attempt = await db.Query<GoogleAuthenticationAttempt>().SingleOrDefaultAsync(a => a.Id == dto.AttemptId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (attempt is null || attempt.ConsumedAt is not null || attempt.ExpiresAt <= now || !purposes.Contains(attempt.Purpose)
            || attempt.UserId != userId || attempt.SessionId != sessionId || !AuthenticationSecrets.EqualHash(attempt.BrowserHash, browserSecret)) return null;
        var identity = await validator.ValidateAsync(dto.Credential, ct);
        if (identity is null || !identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Subject) || identity.Subject.Length > 255
            || !new EmailAddressAttribute().IsValid(identity.Email) || identity.Email.Length > 254
            || !AuthenticationSecrets.EqualHash(attempt.NonceHash, identity.Nonce)) return null;
        if (userId is not null)
        {
            var user = await users.FindByIdAsync(userId);
            if (user is null || await users.IsLockedOutAsync(user) || user.TwoFactorEnabled
                || attempt.SecurityStampHash is null || !AuthenticationSecrets.EqualHash(attempt.SecurityStampHash, user.SecurityStamp ?? "")) return null;
        }
        now = clock.GetUtcNow().UtcDateTime; // Validation/network time cannot extend the attempt lifetime.
        var changed = await db.Query<GoogleAuthenticationAttempt>().Where(a => a.Id == attempt.Id && a.ConsumedAt == null && a.ExpiresAt > now)
            .ExecuteUpdateAsync(a => a.SetProperty(v => v.ConsumedAt, now), ct);
        return changed == 1 ? (identity, attempt) : null;
    }

    public async Task<Result<GoogleSignInResult>> SignInAsync(GoogleCredentialRequest dto, string browserSecret, CancellationToken ct = default)
    {
        var proof = await ConsumeAsync(dto, browserSecret, ["signin", "signup"], null, null, ct);
        if (proof is null) return Result<GoogleSignInResult>.BadRequest(Invalid);
        var identity = proof.Value.Identity;
        var owner = await users.FindByLoginAsync("Google", identity.Subject);
        if (owner is null)
        {
            if (await users.FindByEmailAsync(identity.Email) is not null) return Result<GoogleSignInResult>.Failure(LinkRequired);
            if (proof.Value.Attempt.Purpose != "signup" || !configuration.GetValue("Registration:Enabled", true))
                return Result<GoogleSignInResult>.BadRequest(new Error(ErrorCodes.Validation, "Create an account to continue, or use your existing sign-in method."));
            var authoritative = identity.Email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(identity.HostedDomain);
            if (!authoritative && (!verification.IsConfigured || !(await verificationStore.StatusAsync(ct)).Active))
                return Result<GoogleSignInResult>.Failure(new Error(ErrorCodes.Unavailable, "Email verification is currently unavailable."));
            // Same registration lock as manual registration. Create, role and Google
            // link either all commit or all roll back. Provider-key PK is a backstop.
            var created = await verificationStore.RegisterAsync(async _ =>
            {
                await db.LockGoogleLoginAsync(identity.Subject, ct);
                var linked = await users.FindByLoginAsync("Google", identity.Subject);
                if (linked is not null) return Result<RegisteredUserDto>.Success(new() { Id = linked.Id });
                if (await users.FindByEmailAsync(identity.Email) is not null) return Result<RegisteredUserDto>.Failure(LinkRequired);
                var user = new ApplicationUser
                {
                    UserName = identity.Email, Email = identity.Email, EmailConfirmed = authoritative,
                    FirstName = Limit(identity.FirstName), LastName = Limit(identity.LastName)
                };
                foreach (var operation in new Func<Task<IdentityResult>>[]
                {
                    () => users.CreateAsync(user), () => users.AddToRoleAsync(user, RoleNames.User),
                    () => users.AddLoginAsync(user, new UserLoginInfo("Google", identity.Subject, "Google"))
                })
                {
                    if (!(await operation()).Succeeded) return Result<RegisteredUserDto>.BadRequest(Invalid);
                }
                return Result<RegisteredUserDto>.Success(new() { Id = user.Id, VerificationRequired = !authoritative });
            }, ct);
            if (!created.IsSuccess) return Result<GoogleSignInResult>.Failure(created.Errors);
            owner = (await users.FindByIdAsync(created.Value!.Id))!;
            if (created.Value.VerificationRequired) await verification.SendAsync(owner, ct);
        }
        if (await users.IsLockedOutAsync(owner) || owner.TwoFactorEnabled) return Result<GoogleSignInResult>.BadRequest(Invalid);
        if (!owner.EmailConfirmed) return Result<GoogleSignInResult>.Success(new(null, true));
        return Result<GoogleSignInResult>.Success(new(await sessions.StartAsync(owner), false));
    }

    public async Task<Result> LinkAsync(string userId, string sessionId, GoogleCredentialRequest dto, string browserSecret, CancellationToken ct = default)
    {
        var proof = await ConsumeAsync(dto, browserSecret, ["link"], userId, sessionId, ct);
        if (proof is null) return Result.BadRequest(Invalid);
        return await db.ExecuteSerializableAsync(async () =>
        {
            await db.LockGoogleLoginAsync(proof.Value.Identity.Subject, ct);
            if (!await db.LockAccountAsync(userId, ct)) return Result.BadRequest(Invalid);
            var user = (await users.FindByIdAsync(userId))!;
            if (!AuthenticationSecrets.EqualHash(proof.Value.Attempt.SecurityStampHash!, user.SecurityStamp ?? "")
                || await users.IsLockedOutAsync(user) || !Guid.TryParse(sessionId, out var sid)
                || !await sessions.IsActiveAsync(sid, userId)) return Result.BadRequest(Invalid);
            var existing = await users.FindByLoginAsync("Google", proof.Value.Identity.Subject);
            if (existing is not null) return existing.Id == userId ? Result.Success() : Result.Failure(LinkRequired);
            if ((await users.GetLoginsAsync(user)).Any(l => l.LoginProvider == "Google")) return Result.Failure(LinkRequired);
            var result = await users.AddLoginAsync(user, new UserLoginInfo("Google", proof.Value.Identity.Subject, "Google"));
            return result.Succeeded ? Result.Success() : PasswordSecurityService.IdentityFailure(result);
        }, ct);
    }

    public async Task<Result> SetPasswordAsync(string userId, string sessionId, GooglePasswordSetupRequest dto, string browserSecret, CancellationToken ct = default)
    {
        var errors = DtoValidation.Errors(dto);
        if (errors.Length > 0) return Result.BadRequest(errors);
        var proof = await ConsumeAsync(new(dto.AttemptId, dto.Credential), browserSecret, ["password"], userId, sessionId, ct);
        if (proof is null) return Result.BadRequest(Invalid);
        return await db.ExecuteSerializableAsync(async () =>
        {
            if (!await db.LockAccountAsync(userId, ct)) return Result.BadRequest(Invalid);
            var owner = (await users.FindByIdAsync(userId))!;
            var linked = await users.FindByLoginAsync("Google", proof.Value.Identity.Subject);
            if (linked?.Id != userId || await users.HasPasswordAsync(owner)
                || !AuthenticationSecrets.EqualHash(proof.Value.Attempt.SecurityStampHash!, owner.SecurityStamp ?? "")
                || await users.IsLockedOutAsync(owner) || !Guid.TryParse(sessionId, out var sid)
                || !await sessions.IsActiveAsync(sid, userId)) return Result.BadRequest(Invalid);
            var result = await users.AddPasswordAsync(owner, dto.NewPassword);
            if (!result.Succeeded) return PasswordSecurityService.IdentityFailure(result);
            await passwordSecurity.CompleteAsync(owner);
            return Result.Success();
        }, ct);
    }

    private static string Limit(string value) => value.Trim()[..Math.Min(value.Trim().Length, 100)];
}
