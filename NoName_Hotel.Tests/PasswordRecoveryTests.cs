using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Common.JWT;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class PasswordRecoveryTests
{
    [Fact]
    public async Task Requests_have_neutral_receipts_and_do_not_wait_for_or_reveal_account_lookup_or_provider()
    {
        using var f = await AuthenticationFixture.Create();
        using (var scope = f.Scope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new() { Email = "google-only@gmail.com", UserName = "google-only@gmail.com", EmailConfirmed = true })).Succeeded);
        }
        var receipts = new List<RecoveryRequestResponse>();
        foreach (var email in new[] { AuthenticationFixture.Email, "missing@example.test", "google-only@gmail.com" })
        {
            using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { Email = email });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
            var body = (await response.Content.ReadFromJsonAsync<RecoveryRequestResponse>())!;
            receipts.Add(body);
            Assert.NotEqual(Guid.Empty, body.ChallengeId); Assert.Equal(60, body.ResendAfterSeconds); Assert.Equal(600, body.ExpiresInSeconds);
            Assert.Empty(f.Mail.Messages);
        }
        using var drain = f.Scope();
        var service = drain.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        while (await service.ProcessNextAsync()) { }
        Assert.Equal(AuthenticationFixture.Email, Assert.Single(f.Mail.Messages).Recipient);
        Assert.Matches("^[0-9]{6}$", f.Code);
        Assert.Contains("10 minutes", f.Mail.Messages[0].Text);
        Assert.Contains("IGES Hotel", f.Mail.Messages[0].Html);
        var db = drain.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.All(await db.Set<PasswordRecoveryRequest>().ToListAsync(), r => Assert.DoesNotContain("@", r.ProtectedEmail));
        var state = Assert.Single(await db.Set<PasswordRecoveryState>().ToListAsync());
        Assert.NotEqual(f.Code, state.ProtectedOtpHash); Assert.True(state.ProtectedOtpHash!.Length > 100);
        Assert.Null(state.GrantHash);
        var wrong = f.Code == "000000" ? "111111" : "000000";
        var details = new List<string>();
        foreach (var receipt in receipts)
        {
            using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/verify-recovery-code", new { receipt.ChallengeId, Code = wrong });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            details.Add((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!);
        }
        Assert.Single(details.Distinct());
    }

    [Fact]
    public async Task Valid_code_is_consumed_and_reset_grant_is_single_use_and_revokes_only_owner_sessions()
    {
        using var f = await AuthenticationFixture.Create();
        var owner = await f.Session(); var second = await f.Session(); var other = await f.Session(AuthenticationFixture.Other);
        var request = await f.Request();
        var proof = await f.Verify(request.ChallengeId, f.Code);
        Assert.True(proof.Success);
        Assert.False((await f.Verify(request.ChallengeId, f.Code)).Success);
        using var scope = f.Scope();
        var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        var dto = new ResetPasswordDto(proof.Token!, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword);
        Assert.True((await service.ResetAsync(dto)).IsSuccess);
        Assert.False((await service.ResetAsync(dto)).IsSuccess);
        var sessions = scope.ServiceProvider.GetRequiredService<BrowserSessionService>();
        Assert.Null(await sessions.RefreshAsync(owner.SessionId, owner.RefreshToken, true));
        Assert.Null(await sessions.RefreshAsync(second.SessionId, second.RefreshToken, true));
        Assert.NotNull(await sessions.RefreshAsync(other.SessionId, other.RefreshToken, true));
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(f.OwnerId))!;
        Assert.True(await users.CheckPasswordAsync(user, AuthenticationFixture.NextPassword));
        Assert.False(await users.CheckPasswordAsync(user, AuthenticationFixture.Password));
        Assert.True(user.EmailConfirmed); Assert.Contains("Administrator", await users.GetRolesAsync(user));
        Assert.NotNull(user.CredentialsChangedAtUtc);
        var state = await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Set<PasswordRecoveryState>().AsNoTracking().SingleAsync();
        Assert.Null(state.GrantHash); Assert.Null(state.ProtectedOtpHash);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public async Task Codes_expire_at_ten_minutes(int minutes)
    {
        using var f = await AuthenticationFixture.Create();
        var request = await f.Request(); var code = f.Code;
        f.Clock.Advance(TimeSpan.FromMinutes(minutes));
        Assert.False((await f.Verify(request.ChallengeId, code)).Success);
    }

    [Fact]
    public async Task Incorrect_codes_are_limited_and_resend_does_not_reset_the_account_attempt_budget()
    {
        using var f = await AuthenticationFixture.Create();
        var first = await f.Request(); var code = f.Code; var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 3; i++) Assert.False((await f.Verify(first.ChallengeId, wrong)).Success);
        f.Clock.Advance(TimeSpan.FromSeconds(61));
        var second = await f.Request(); code = f.Code; wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 2; i++) Assert.False((await f.Verify(second.ChallengeId, wrong)).Success);
        Assert.False((await f.Verify(second.ChallengeId, code)).Success);
        Assert.False((await f.Verify(first.ChallengeId, code)).Success);
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        var fresh = await f.Request(); Assert.True((await f.Verify(fresh.ChallengeId, f.Code)).Success);
    }

    [Fact]
    public async Task Resend_enforces_cooldown_and_invalidates_both_prior_code_and_prior_grant()
    {
        using var f = await AuthenticationFixture.Create();
        var first = await f.Request(); var code = f.Code;
        await f.Request(); Assert.Single(f.Mail.Messages);
        var proof = await f.Verify(first.ChallengeId, code); Assert.True(proof.Success);
        f.Clock.Advance(TimeSpan.FromSeconds(61));
        var second = await f.Request(); Assert.Equal(2, f.Mail.Messages.Count);
        Assert.False((await f.Verify(first.ChallengeId, code)).Success);
        using var scope = f.Scope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ResetAsync(new(proof.Token!, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
        Assert.True((await f.Verify(second.ChallengeId, f.Code)).Success);
    }

    [Fact]
    public async Task Hourly_account_limit_survives_resends_and_new_service_scopes()
    {
        using var f = await AuthenticationFixture.Create();
        for (var i = 0; i < 6; i++) { await f.Request(); f.Clock.Advance(TimeSpan.FromSeconds(61)); }
        Assert.Equal(5, f.Mail.Messages.Count);
    }

    [Fact]
    public async Task Grant_expires_after_five_minutes()
    {
        using var f = await AuthenticationFixture.Create(); var request = await f.Request();
        var proof = await f.Verify(request.ChallengeId, f.Code);
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        using var scope = f.Scope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ResetAsync(new(proof.Token!, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
    }

    [Theory]
    [InlineData("forged")]
    [InlineData("missing")]
    [InlineData("other-challenge")]
    [InlineData("tampered")]
    public async Task Reset_requires_server_side_recovery_authorization(string kind)
    {
        using var f = await AuthenticationFixture.Create(); var request = await f.Request();
        var proof = await f.Verify(request.ChallengeId, f.Code);
        var token = kind switch { "forged" => "fake-token", "missing" => "", "other-challenge" => Guid.NewGuid().ToString("N") + proof.Token![32..], _ => proof.Token + "x" };
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/reset-password", new { RecoveryToken = token, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("short", "short")]
    [InlineData(AuthenticationFixture.NextPassword, "DifferentPassword1!")]
    public async Task Invalid_new_password_does_not_consume_valid_recovery_authorization(string next, string confirmation)
    {
        using var f = await AuthenticationFixture.Create(); var request = await f.Request();
        var proof = await f.Verify(request.ChallengeId, f.Code);
        using var scope = f.Scope(); var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        Assert.False((await service.ResetAsync(new(proof.Token!, next, confirmation))).IsSuccess);
        Assert.True((await service.ResetAsync(new(proof.Token!, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
    }

    [Fact]
    public async Task Old_reset_links_and_identity_tokens_cannot_bypass_OTP_authorization()
    {
        using var f = await AuthenticationFixture.Create();
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var token = await users.GeneratePasswordResetTokenAsync((await users.FindByIdAsync(f.OwnerId))!);
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/reset-password", new { Email = AuthenticationFixture.Email, Token = token, NewPassword = AuthenticationFixture.NextPassword });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Provider_failure_keeps_public_response_neutral_and_can_be_retried_after_cooldown()
    {
        using var f = await AuthenticationFixture.Create(); f.Mail.Fail = true;
        var first = await f.Request(); Assert.NotEqual(Guid.Empty, first.ChallengeId);
        using (var scope = f.Scope()) Assert.True(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().CheckPasswordAsync((await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(f.OwnerId))!, AuthenticationFixture.Password));
        f.Clock.Advance(TimeSpan.FromSeconds(61)); f.Mail.Fail = false;
        var second = await f.Request(); Assert.True((await f.Verify(second.ChallengeId, f.Code)).Success);
    }

    [Fact]
    public async Task Request_and_verification_endpoints_have_IP_limits_and_retry_after()
    {
        using var f = await AuthenticationFixture.Create();
        for (var i = 0; i < 6; i++)
        {
            using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { Email = "unknown@example.test" });
            Assert.Equal(i < 5 ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests, response.StatusCode);
            if (i == 5) Assert.NotNull(response.Headers.RetryAfter);
        }
        for (var i = 0; i < 11; i++)
        {
            using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/verify-recovery-code", new { ChallengeId = Guid.NewGuid(), Code = "000000" });
            Assert.Equal(i < 10 ? HttpStatusCode.BadRequest : HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task Password_change_invalidates_OTP_grant_and_only_affected_legacy_JWTs()
    {
        using var f = await AuthenticationFixture.Create(); var request = await f.Request();
        var proof = await f.Verify(request.ChallengeId, f.Code);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var other = (await users.FindByEmailAsync(AuthenticationFixture.Other))!;
        var jwt = scope.ServiceProvider.GetRequiredService<IOptions<JwtSettings>>().Value;
        string Legacy(string id) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(jwt.Issuer, jwt.Audience, [new Claim("sub", id)], expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.key)), SecurityAlgorithms.HmacSha256)));
        var ownerToken = Legacy(f.OwnerId); var otherToken = Legacy(other.Id);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", ownerToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        var changed = await scope.ServiceProvider.GetRequiredService<PasswordSecurityService>().ChangeAsync(f.OwnerId, new(AuthenticationFixture.Password, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword));
        Assert.True(changed.IsSuccess);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", otherToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        Assert.False((await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ResetAsync(new(proof.Token!, AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword))).IsSuccess);
    }

    [Theory]
    [InlineData("WrongPassword1!", AuthenticationFixture.NextPassword, AuthenticationFixture.NextPassword)]
    [InlineData(AuthenticationFixture.Password, "short", "short")]
    [InlineData(AuthenticationFixture.Password, AuthenticationFixture.NextPassword, "Mismatch1!")]
    public async Task Failed_password_change_keeps_sessions_and_credentials_intact(string current, string next, string confirmation)
    {
        using var f = await AuthenticationFixture.Create(); var session = await f.Session();
        using var scope = f.Scope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<PasswordSecurityService>().ChangeAsync(f.OwnerId, new(current, next, confirmation))).IsSuccess);
        Assert.NotNull(await scope.ServiceProvider.GetRequiredService<BrowserSessionService>().RefreshAsync(session.SessionId, session.RefreshToken, false));
    }

    [Fact]
    public async Task Codes_and_request_jobs_survive_application_recreation_with_persisted_database_and_keys()
    {
        var directory = Path.Combine(Path.GetTempPath(), "IGES-Auth-Restart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "isolated.sqlite"); var keys = new DirectoryInfo(Path.Combine(directory, "keys"));
        var clock = new AuthClock(); Guid id;
        using (var first = await AuthenticationFixture.Create(database, DataProtectionProvider.Create(keys), clock)) id = (await first.Request(drain: false)).ChallengeId;
        string code;
        using (var second = await AuthenticationFixture.Create(database, DataProtectionProvider.Create(keys), clock))
        {
            using var scope = second.Scope(); Assert.True(await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ProcessNextAsync());
            code = second.Code;
        }
        using var third = await AuthenticationFixture.Create(database, DataProtectionProvider.Create(keys), clock);
        Assert.True((await third.Verify(id, code)).Success);
    }

    [Fact]
    public async Task Cleanup_deletes_only_expired_authentication_artifacts_and_preserves_accounts()
    {
        using var f = await AuthenticationFixture.Create(); await f.Request(); await f.Challenge();
        f.Clock.Advance(TimeSpan.FromDays(2));
        using var scope = f.Scope(); await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().CleanupAsync();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Empty(await db.Set<PasswordRecoveryRequest>().ToListAsync()); Assert.Empty(await db.Set<PasswordRecoveryState>().ToListAsync()); Assert.Empty(await db.Set<GoogleAuthenticationAttempt>().ToListAsync());
        Assert.Equal(2, await db.Users.CountAsync());
    }
}
