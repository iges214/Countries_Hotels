using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class SettingsPasswordRecoveryTests
{
    private const string Root = "/api/v1/account/password/recovery/";
    private static async Task<RecoveryRequestResponse> Request(AuthenticationFixture f, BrowserSessionTokens session)
    {
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        using var response = await f.Client.PostAsJsonAsync(Root + "request", new { Email = AuthenticationFixture.Other, UserId = "forged-owner" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = f.Scope(); var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        while (await service.ProcessNextAsync()) { }
        return (await response.Content.ReadFromJsonAsync<RecoveryRequestResponse>())!;
    }
    private static async Task<string> Verify(AuthenticationFixture f, RecoveryRequestResponse receipt)
    {
        using var response = await f.Client.PostAsJsonAsync(Root + "verify", new { receipt.ChallengeId, Code = f.Code });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecoveryAuthorizationResponse>())!.RecoveryToken;
    }
    private static object ResetBody(string token) => new { RecoveryToken = token, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword, Email = AuthenticationFixture.Other };

    [Fact]
    public async Task OTP_request_and_verification_preserve_sessions_and_allow_same_session_refresh_until_reset()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var other = await f.Session(AuthenticationFixture.Other);
        var receipt = await Request(f, owner);
        using var scope = f.Scope(); var sessions = scope.ServiceProvider.GetRequiredService<BrowserSessionService>();
        Assert.True(await sessions.IsActiveAsync(owner.SessionId, f.OwnerId));
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        var refreshed = await sessions.RefreshAsync(owner.SessionId, owner.RefreshToken, true);
        Assert.NotNull(refreshed); Assert.Equal(owner.SessionId, refreshed.SessionId);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", refreshed.AccessToken);
        var grant = await Verify(f, receipt);
        Assert.True(await sessions.IsActiveAsync(owner.SessionId, f.OwnerId));
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
        Assert.False(await sessions.IsActiveAsync(owner.SessionId, f.OwnerId));
        Assert.Null(await sessions.RefreshAsync(owner.SessionId, refreshed.RefreshToken, true));
        Assert.NotNull(await sessions.RefreshAsync(other.SessionId, other.RefreshToken, true));
    }

    [Fact]
    public async Task Invalid_authentication_does_not_create_a_challenge_or_revoke_the_valid_owner_session()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session();
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", "not-a-valid-JWT");
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.PostAsync(Root + "request", null)).StatusCode);
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Empty(await db.Set<PasswordRecoveryRequest>().ToListAsync());
        Assert.True(await scope.ServiceProvider.GetRequiredService<BrowserSessionService>().IsActiveAsync(owner.SessionId, f.OwnerId));
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
    }

    [Fact]
    public async Task Settings_request_ignores_forged_email_and_resets_only_authenticated_owner()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var second = await f.Session(); var other = await f.Session(AuthenticationFixture.Other);
        var receipt = await Request(f, owner);
        Assert.Equal(AuthenticationFixture.Email, Assert.Single(f.Mail.Messages).Recipient);
        var grant = await Verify(f, receipt);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "verify", new { receipt.ChallengeId, Code = f.Code })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var updated = (await users.FindByIdAsync(f.OwnerId))!;
        Assert.True(await users.CheckPasswordAsync(updated, AuthenticationFixture.NextPassword));
        Assert.Contains("Administrator", await users.GetRolesAsync(updated)); Assert.True(updated.EmailConfirmed);
        Assert.True(await users.CheckPasswordAsync((await users.FindByEmailAsync(AuthenticationFixture.Other))!, AuthenticationFixture.Password));
        var sessions = scope.ServiceProvider.GetRequiredService<BrowserSessionService>();
        Assert.Null(await sessions.RefreshAsync(owner.SessionId, owner.RefreshToken, true)); Assert.Null(await sessions.RefreshAsync(second.SessionId, second.RefreshToken, true));
        Assert.NotNull(await sessions.RefreshAsync(other.SessionId, other.RefreshToken, true));
        var request = await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Set<PasswordRecoveryRequest>().SingleAsync();
        Assert.StartsWith("account.v1:", request.ProtectedEmail); Assert.DoesNotContain("@", request.ProtectedEmail);
        Assert.True(request.ProtectedEmail.Length <= 2048);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
    }

    [Theory]
    [InlineData("other-owner")]
    [InlineData("other-session")]
    [InlineData("public-endpoint")]
    [InlineData("anonymous")]
    public async Task Settings_code_cannot_be_verified_outside_its_initiating_account_and_session(string attacker)
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var receipt = await Request(f, owner);
        if (attacker is "other-owner" or "other-session") f.Client.DefaultRequestHeaders.Authorization = new("Bearer", (await f.Session(attacker == "other-owner" ? AuthenticationFixture.Other : AuthenticationFixture.Email)).AccessToken);
        if (attacker == "anonymous") f.Client.DefaultRequestHeaders.Authorization = null;
        var path = attacker == "public-endpoint" ? "/api/v1/auth/verify-recovery-code" : Root + "verify";
        Assert.Equal(attacker == "anonymous" ? HttpStatusCode.Unauthorized : HttpStatusCode.BadRequest,
            (await f.Client.PostAsJsonAsync(path, new { receipt.ChallengeId, Code = f.Code })).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        Assert.NotEmpty(await Verify(f, receipt)); // A forged request did not consume the owner's code.
    }

    [Theory]
    [InlineData("other-owner")]
    [InlineData("other-session")]
    [InlineData("public-endpoint")]
    [InlineData("anonymous")]
    public async Task Settings_grant_cannot_be_reset_through_another_session_or_public_endpoint(string attacker)
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var receipt = await Request(f, owner); var grant = await Verify(f, receipt);
        if (attacker is "other-owner" or "other-session") f.Client.DefaultRequestHeaders.Authorization = new("Bearer", (await f.Session(attacker == "other-owner" ? AuthenticationFixture.Other : AuthenticationFixture.Email)).AccessToken);
        if (attacker == "anonymous") f.Client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(attacker == "anonymous" ? HttpStatusCode.Unauthorized : HttpStatusCode.BadRequest,
            (await f.Client.PostAsJsonAsync(attacker == "public-endpoint" ? "/api/v1/auth/reset-password" : Root + "reset", ResetBody(grant))).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", (await f.Session()).AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expired_or_revoked_session_cannot_complete_settings_recovery(bool expire)
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var receipt = await Request(f, owner); var grant = await Verify(f, receipt);
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        if (expire) await db.Set<BrowserSession>().Where(s => s.Id == owner.SessionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.IdleUntil, DateTime.UtcNow.AddMinutes(-1)));
        else await db.Set<BrowserSession>().Where(s => s.Id == owner.SessionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.Revoked, true));
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
        Assert.False((await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ResetAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(grant, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
        Assert.True(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().CheckPasswordAsync((await db.Users.SingleAsync(u => u.Id == f.OwnerId)), AuthenticationFixture.Password));
    }

    [Fact]
    public async Task Public_recovery_for_B_does_not_revoke_A_and_its_proof_cannot_be_adopted_by_settings()
    {
        using var f = await AuthenticationFixture.Create(); var accountA = await f.Session(); var accountB = await f.Session(AuthenticationFixture.Other);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", accountA.AccessToken);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stampA = (await users.FindByIdAsync(f.OwnerId))!.SecurityStamp;
        var receipt = await f.Request(AuthenticationFixture.Other);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "verify", new { receipt.ChallengeId, Code = f.Code })).StatusCode);
        var proof = await f.Verify(receipt.ChallengeId, f.Code); Assert.True(proof.Success);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(proof.Token!))).StatusCode);
        using var reset = await f.Client.PostAsJsonAsync("/api/v1/auth/reset-password", ResetBody(proof.Token!));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode); Assert.False(reset.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        var sessions = scope.ServiceProvider.GetRequiredService<BrowserSessionService>();
        Assert.NotNull(await sessions.RefreshAsync(accountA.SessionId, accountA.RefreshToken, true));
        Assert.Null(await sessions.RefreshAsync(accountB.SessionId, accountB.RefreshToken, true));
        var unchanged = (await users.FindByIdAsync(f.OwnerId))!; Assert.Equal(stampA, unchanged.SecurityStamp);
        Assert.True(await users.CheckPasswordAsync(unchanged, AuthenticationFixture.Password));
        Assert.True(await users.CheckPasswordAsync((await users.FindByEmailAsync(AuthenticationFixture.Other))!, AuthenticationFixture.NextPassword));
    }

    [Fact]
    public async Task Settings_resend_reuses_account_cooldown_and_invalidates_old_codes_and_grants()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var first = await Request(f, owner); var oldCode = f.Code;
        await Request(f, owner); Assert.Single(f.Mail.Messages); // Same persistent account cooldown.
        var oldGrant = await Verify(f, first);
        f.Clock.Advance(TimeSpan.FromSeconds(61)); var fresh = await Request(f, owner);
        Assert.Equal(2, f.Mail.Messages.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "verify", new { first.ChallengeId, Code = oldCode })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync(Root + "reset", ResetBody(oldGrant))).StatusCode);
        Assert.NotEmpty(await Verify(f, fresh));
    }

    [Fact]
    public async Task Settings_code_and_grant_expire_and_attempt_budget_survives_resend()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var receipt = await Request(f, owner);
        using var scope = f.Scope(); var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        var wrong = f.Code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++) Assert.False((await service.VerifyAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(receipt.ChallengeId, wrong))).IsSuccess);
        Assert.False((await service.VerifyAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(receipt.ChallengeId, f.Code))).IsSuccess);
        f.Clock.Advance(TimeSpan.FromSeconds(61)); await Request(f, owner); Assert.Single(f.Mail.Messages);
        f.Clock.Advance(TimeSpan.FromMinutes(10)); var fresh = await Request(f, owner);
        var proof = await service.VerifyAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(fresh.ChallengeId, f.Code)); Assert.True(proof.IsSuccess);
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.False((await service.ResetAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(proof.Value!.RecoveryToken, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
        f.Clock.Advance(TimeSpan.FromSeconds(61)); var expiredCode = await Request(f, owner); var code = f.Code;
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.False((await service.VerifyAccountAsync(f.OwnerId, owner.SessionId.ToString(), new(expiredCode.ChallengeId, code))).IsSuccess);
    }

    [Fact]
    public async Task Durable_settings_binding_survives_restart_with_the_same_keys_database_and_session()
    {
        var directory = Path.Combine(Path.GetTempPath(), "IGES-Settings-Recovery-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "isolated.sqlite"); var keys = new DirectoryInfo(Path.Combine(directory, "keys"));
        var clock = new AuthClock(); BrowserSessionTokens owner; RecoveryRequestResponse receipt;
        using (var first = await AuthenticationFixture.Create(database, DataProtectionProvider.Create(keys), clock))
        {
            owner = await first.Session(); first.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
            using var response = await first.Client.PostAsync(Root + "request", null); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            receipt = (await response.Content.ReadFromJsonAsync<RecoveryRequestResponse>())!;
        }
        using var second = await AuthenticationFixture.Create(database, DataProtectionProvider.Create(keys), clock);
        second.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        using (var scope = second.Scope()) Assert.True(await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ProcessNextAsync());
        Assert.Equal(AuthenticationFixture.Email, Assert.Single(second.Mail.Messages).Recipient);
        var grant = await Verify(second, receipt);
        Assert.Equal(HttpStatusCode.NoContent, (await second.Client.PostAsJsonAsync(Root + "reset", ResetBody(grant))).StatusCode);
    }

    [Fact]
    public async Task Settings_endpoints_keep_IP_rate_limits_and_do_not_accept_anonymous_requests()
    {
        using (var anonymous = await AuthenticationFixture.Create())
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Client.PostAsync(Root + "request", null)).StatusCode);
        using var f = await AuthenticationFixture.Create();
        var owner = await f.Session(); f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsync(Root + "request", null)).StatusCode);
        using var limited = await f.Client.PostAsync(Root + "request", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode); Assert.True(limited.Headers.Contains("Retry-After"));
    }
}
