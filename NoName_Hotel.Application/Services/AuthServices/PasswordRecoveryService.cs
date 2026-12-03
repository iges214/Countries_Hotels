using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Validation;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class PasswordRecoveryService(IHotelRepository db, UserManager<ApplicationUser> users,
    IEmailVerificationStore quotas, IHotelMailSender mail, IDataProtectionProvider protection,
    PasswordSecurityService security, TimeProvider clock, ILogger<PasswordRecoveryService> logger)
{
    private readonly IDataProtector emails = protection.CreateProtector("IGES.Recovery.Email.v1");
    private readonly IDataProtector hashes = protection.CreateProtector("IGES.Recovery.OtpHash.v1");
    private readonly IDataProtector accountEmails = protection.CreateProtector("IGES.Recovery.AccountEmail.v1");
    private const string AccountPrefix = "account.v1:";
    private sealed record RecoveryScope(string UserId, Guid SessionId);
    private sealed record RequestBinding(string Email, RecoveryScope? Scope);
    private static readonly Error InvalidCode = new(ErrorCodes.Validation, "The code is incorrect, expired or unavailable. Request a new code and try again.");
    private static readonly Error InvalidGrant = new(ErrorCodes.Validation, "Recovery authorization is invalid or expired. Verify a new code to continue.");

    public async Task<Result<RecoveryRequestResponse>> RequestAsync(ForgotPasswordDto dto, CancellationToken ct = default)
    {
        var errors = DtoValidation.Errors(dto);
        if (errors.Length > 0) return Result<RecoveryRequestResponse>.BadRequest(errors);
        // Same durable enqueue path for known, unknown and Google-only accounts.
        // Account lookup and provider latency cannot affect this public response.
        var request = new PasswordRecoveryRequest
        {
            Id = Guid.NewGuid(), ProtectedEmail = emails.Protect(dto.Email.Trim()), CreatedAt = Now
        };
        db.Add(request);
        await db.SaveChangesAsync(ct);
        return Result<RecoveryRequestResponse>.Success(new(request.Id));
    }

    // The email comes only from the authenticated owner. The durable encrypted
    // request is purpose-bound to that owner, session and security stamp.
    public Task<Result<RecoveryRequestResponse>> RequestAccountAsync(string userId, string sessionId, CancellationToken ct = default) =>
        db.ExecuteSerializableAsync(async () =>
        {
            if (!Guid.TryParse(sessionId, out var sid) || !await db.LockAccountAsync(userId, ct))
                return Result<RecoveryRequestResponse>.BadRequest(InvalidCode);
            var user = await users.FindByIdAsync(userId);
            var session = await ActiveSessionAsync(userId, sid, ct);
            if (user is null || session is null || session.SecurityStamp != user.SecurityStamp || string.IsNullOrWhiteSpace(user.Email))
                return Result<RecoveryRequestResponse>.BadRequest(InvalidCode);
            var request = new PasswordRecoveryRequest
            {
                Id = Guid.NewGuid(), CreatedAt = Now,
                ProtectedEmail = AccountPrefix + sid.ToString("N") + ":" + AccountProtector(userId, session).Protect(user.Email)
            };
            db.Add(request); await db.SaveChangesAsync(ct);
            return Result<RecoveryRequestResponse>.Success(new(request.Id));
        }, ct);

    public async Task<bool> ProcessNextAsync(CancellationToken ct = default)
    {
        var request = await db.ExecuteSerializableAsync(async () =>
        {
            var pending = await db.LockNextRecoveryRequestAsync(ct);
            if (pending is null) return null;
            // At most one provider attempt per request, including uncertain/crashed sends.
            // A user can request another after cooldown; never auto-flood their inbox.
            pending.ClaimedAt = Now;
            await db.SaveChangesAsync(ct);
            return pending;
        }, ct);
        if (request is null) return false;
        if (request.CreatedAt.AddMinutes(10) <= Now) return true;
        try
        {
            var binding = await ResolveAsync(request, ct);
            if (binding is null) return true;
            var email = binding.Email;
            var user = await users.FindByEmailAsync(email);
            if (user is null || !await users.HasPasswordAsync(user) || string.IsNullOrWhiteSpace(user.Email) || !mail.IsConfigured) return true;
            if (!await quotas.ReserveAccountEmailAsync(user.Id, "recovery", ct)) return true;
            var prepared = await db.ExecuteSerializableAsync(async () =>
            {
                if (!await db.LockAccountAsync(user.Id, ct)) return null;
                var owner = (await users.FindByIdAsync(user.Id))!;
                if (binding.Scope is not null && (binding.Scope.UserId != owner.Id || await ResolveAsync(request, ct) is null)) return null;
                if (owner.NormalizedEmail != users.NormalizeEmail(email) || !await users.HasPasswordAsync(owner)) return null;
                if (owner.CredentialsChangedAtUtc >= request.CreatedAt) return null;
                var state = await db.Query<PasswordRecoveryState>(true).SingleOrDefaultAsync(r => r.UserId == owner.Id, ct);
                var now = Now;
                if (state is null) { state = new() { UserId = owner.Id, FailureWindowStart = now }; db.Add(state); }
                if (state.FailureWindowStart.AddMinutes(10) <= now) { state.FailureWindowStart = now; state.FailedAttempts = 0; }
                if (state.FailedAttempts >= PasswordRecoveryOptions.MaximumFailures) return null;
                var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
                var salt = RandomNumberGenerator.GetBytes(16);
                state.ChallengeId = request.Id;
                state.Salt = Convert.ToHexString(salt);
                state.ProtectedOtpHash = Convert.ToBase64String(hashes.Protect(Derive(code, salt)));
                state.OtpExpiresAt = now.AddMinutes(PasswordRecoveryOptions.CodeLifetimeMinutes);
                state.SecurityStampHash = AuthenticationSecrets.Hash(owner.SecurityStamp ?? "");
                state.GrantHash = null;
                state.GrantExpiresAt = null;
                state.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
                return (Recipient: owner.Email!, Code: code) as (string Recipient, string Code)?;
            }, ct);
            if (prepared is not null)
            {
                var content = PasswordRecoveryTemplate.Create(prepared.Value.Code);
                await mail.SendHtmlAsync(prepared.Value.Recipient, content.Subject, content.Text, content.Html, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Password recovery submission unavailable ({ErrorType})", ex.GetType().Name);
        }
        return true;
    }

    public Task<Result<RecoveryAuthorizationResponse>> VerifyAsync(VerifyRecoveryCodeDto dto, CancellationToken ct = default) => VerifyCoreAsync(dto, null, ct);

    public Task<Result<RecoveryAuthorizationResponse>> VerifyAccountAsync(string userId, string sessionId, VerifyRecoveryCodeDto dto, CancellationToken ct = default) =>
        VerifyCoreAsync(dto, new(userId, Guid.TryParse(sessionId, out var sid) ? sid : Guid.Empty), ct);

    private async Task<Result<RecoveryAuthorizationResponse>> VerifyCoreAsync(VerifyRecoveryCodeDto dto, RecoveryScope? scope, CancellationToken ct)
    {
        if (DtoValidation.Errors(dto).Length > 0 || dto.Code is null || dto.Code.Length != 6 || dto.Code.Any(c => c < '0' || c > '9'))
            return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
        var userId = await db.Query<PasswordRecoveryState>().Where(s => s.ChallengeId == dto.ChallengeId).Select(s => s.UserId).SingleOrDefaultAsync(ct);
        if (userId is null) return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
        return await db.ExecuteSerializableAsync(async () =>
        {
            if (!await db.LockAccountAsync(userId, ct)) return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
            if (!await MatchesScopeAsync(dto.ChallengeId, userId, scope, ct)) return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
            var user = (await users.FindByIdAsync(userId))!;
            var state = await db.Query<PasswordRecoveryState>(true).SingleAsync(s => s.UserId == userId, ct);
            var now = Now;
            if (state.ChallengeId != dto.ChallengeId || state.ProtectedOtpHash is null || state.OtpExpiresAt <= now
                || state.FailedAttempts >= PasswordRecoveryOptions.MaximumFailures
                || !AuthenticationSecrets.EqualHash(state.SecurityStampHash, user.SecurityStamp ?? ""))
                return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
            var valid = false;
            try
            {
                valid = CryptographicOperations.FixedTimeEquals(hashes.Unprotect(Convert.FromBase64String(state.ProtectedOtpHash)),
                    Derive(dto.Code, Convert.FromHexString(state.Salt)));
            }
            catch (CryptographicException) { }
            if (!valid)
            {
                state.FailedAttempts++;
                state.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
                return Result<RecoveryAuthorizationResponse>.BadRequest(InvalidCode);
            }
            var secret = AuthenticationSecrets.Random();
            state.ProtectedOtpHash = null; // OTP is consumed before any reset is possible.
            state.GrantHash = AuthenticationSecrets.Hash(secret);
            state.GrantExpiresAt = now.AddMinutes(PasswordRecoveryOptions.GrantLifetimeMinutes);
            state.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return Result<RecoveryAuthorizationResponse>.Success(new($"{dto.ChallengeId:N}.{secret}"));
        }, ct);
    }

    public Task<Result> ResetAsync(ResetPasswordDto dto) => ResetCoreAsync(dto, null);

    public Task<Result> ResetAccountAsync(string userId, string sessionId, ResetPasswordDto dto) =>
        ResetCoreAsync(dto, new(userId, Guid.TryParse(sessionId, out var sid) ? sid : Guid.Empty));

    private async Task<Result> ResetCoreAsync(ResetPasswordDto dto, RecoveryScope? scope)
    {
        var errors = DtoValidation.Errors(dto);
        if (errors.Length > 0) return Result.BadRequest(errors);
        var parts = dto.RecoveryToken.Split('.');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var id)) return Result.BadRequest(InvalidGrant);
        var userId = await db.Query<PasswordRecoveryState>().Where(s => s.ChallengeId == id).Select(s => s.UserId).SingleOrDefaultAsync();
        if (userId is null) return Result.BadRequest(InvalidGrant);
        return await db.ExecuteSerializableAsync(async () =>
        {
            if (!await db.LockAccountAsync(userId)) return Result.BadRequest(InvalidGrant);
            if (!await MatchesScopeAsync(id, userId, scope, default)) return Result.BadRequest(InvalidGrant);
            var state = await db.Query<PasswordRecoveryState>().SingleAsync(s => s.UserId == userId);
            var user = (await users.FindByIdAsync(userId))!;
            if (state.ChallengeId != id || state.GrantHash is null || state.GrantExpiresAt is null || state.GrantExpiresAt <= Now
                || !AuthenticationSecrets.EqualHash(state.GrantHash, parts[1])
                || !AuthenticationSecrets.EqualHash(state.SecurityStampHash, user.SecurityStamp ?? "")
                || !await users.HasPasswordAsync(user)) return Result.BadRequest(InvalidGrant);
            // The internal Identity token is generated only after server-side OTP authorization.
            // It is never returned or emailed and cannot bypass this endpoint's grant checks.
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var result = await users.ResetPasswordAsync(user, token, dto.NewPassword);
            if (!result.Succeeded) return PasswordSecurityService.IdentityFailure(result);
            await security.CompleteAsync(user);
            return Result.Success();
        });
    }

    public async Task CleanupAsync(CancellationToken ct = default)
    {
        var cutoff = Now.AddDays(-1);
        await db.Query<PasswordRecoveryRequest>().Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
        await db.Query<PasswordRecoveryState>().Where(r => r.UpdatedAt < cutoff).ExecuteDeleteAsync(ct);
        await db.Query<GoogleAuthenticationAttempt>().Where(r => r.ExpiresAt < cutoff).ExecuteDeleteAsync(ct);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private Task<BrowserSession?> ActiveSessionAsync(string userId, Guid sessionId, CancellationToken ct) =>
        db.Query<BrowserSession>().SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId
            && !s.Revoked && s.IdleUntil > Now && s.ExpiresAt > Now, ct);

    private IDataProtector AccountProtector(string userId, BrowserSession session) => accountEmails
        .CreateProtector(userId).CreateProtector(session.Id.ToString("N")).CreateProtector(session.SecurityStamp);

    private async Task<RequestBinding?> ResolveAsync(PasswordRecoveryRequest request, CancellationToken ct)
    {
        try
        {
            if (!request.ProtectedEmail.StartsWith(AccountPrefix, StringComparison.Ordinal))
                return new(emails.Unprotect(request.ProtectedEmail), null);
            var parts = request.ProtectedEmail[AccountPrefix.Length..].Split(':', 2);
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var sid)) return null;
            var session = await db.Query<BrowserSession>().SingleOrDefaultAsync(s => s.Id == sid, ct);
            if (session is null || await ActiveSessionAsync(session.UserId, sid, ct) is null) return null;
            var owner = await users.FindByIdAsync(session.UserId);
            if (owner is null || owner.SecurityStamp != session.SecurityStamp) return null;
            var email = AccountProtector(owner.Id, session).Unprotect(parts[1]);
            if (owner.NormalizedEmail != users.NormalizeEmail(email)) return null;
            return new(email, new(owner.Id, sid));
        }
        catch (CryptographicException) { return null; }
    }

    private async Task<bool> MatchesScopeAsync(Guid challengeId, string stateUserId, RecoveryScope? scope, CancellationToken ct)
    {
        var request = await db.Query<PasswordRecoveryRequest>().SingleOrDefaultAsync(r => r.Id == challengeId, ct);
        if (request is null) return false;
        var binding = await ResolveAsync(request, ct);
        return binding is not null && binding.Scope == scope && (scope is null || scope.UserId == stateUserId);
    }
    private static byte[] Derive(string code, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(code, salt, 100_000, HashAlgorithmName.SHA256, 32);
}
