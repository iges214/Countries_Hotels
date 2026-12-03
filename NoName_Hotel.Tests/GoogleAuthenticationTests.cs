using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class GoogleAuthenticationTests
{
    [Fact]
    public async Task Google_registration_creates_one_passwordless_verified_user_with_existing_session_contract()
    {
        using var f = await AuthenticationFixture.Create();
        var challenge = await f.Challenge(); var credential = f.Credential(challenge);
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = credential, Role = "Administrator" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken((await response.Content.ReadFromJsonAsync<string>())!);
        Assert.Contains(jwt.Claims, c => c.Type == "security_stamp"); Assert.Contains(jwt.Claims, c => c.Type == "session_id");
        var cookie = response.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("iges.refresh="));
        Assert.Contains("httponly", cookie); Assert.Contains("secure", cookie); Assert.Contains("samesite=strict", cookie);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByLoginAsync("Google", "google-subject-1"))!;
        Assert.True(user.EmailConfirmed); Assert.False(await users.HasPasswordAsync(user));
        Assert.Equal(new[] { "User" }, await users.GetRolesAsync(user)); Assert.Empty(f.Mail.Messages);
        Assert.Equal(user.Id, jwt.Subject); Assert.NotEqual("google-subject-1", user.Id);
        Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task Returning_Google_subject_uses_same_local_account_even_after_Google_email_changes()
    {
        using var f = await AuthenticationFixture.Create();
        var first = await f.Challenge();
        Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { first.AttemptId, Credential = f.Credential(first) })).StatusCode);
        var second = await f.Challenge("signin");
        Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { second.AttemptId, Credential = f.Credential(second, email: AuthenticationFixture.Email) })).StatusCode);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal("google-user@gmail.com", (await users.FindByLoginAsync("Google", "google-subject-1"))!.Email);
        Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task Repeated_signup_does_not_duplicate_or_reassign_Google_accounts()
    {
        using var f = await AuthenticationFixture.Create();
        for (var i = 0; i < 2; i++)
        {
            var challenge = await f.Challenge();
            Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = f.Credential(challenge) })).StatusCode);
        }
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(3, await db.Users.CountAsync()); Assert.Single(await db.UserLogins.ToListAsync());
    }

    [Fact]
    public async Task Matching_email_never_merges_accounts_or_changes_admin_credentials()
    {
        using var f = await AuthenticationFixture.Create(); string hash, stamp;
        using (var before = f.Scope())
        {
            var user = (await before.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(f.OwnerId))!;
            hash = user.PasswordHash!; stamp = user.SecurityStamp!;
        }
        var challenge = await f.Challenge();
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = f.Credential(challenge, email: AuthenticationFixture.Email) });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.False(response.Headers.Contains("Set-Cookie"));
        using var after = f.Scope(); var users = after.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var owner = (await users.FindByIdAsync(f.OwnerId))!;
        Assert.Equal(hash, owner.PasswordHash); Assert.Equal(stamp, owner.SecurityStamp); Assert.True(owner.EmailConfirmed);
        Assert.Contains("Administrator", await users.GetRolesAsync(owner)); Assert.Empty(await users.GetLoginsAsync(owner));
    }

    [Theory]
    [InlineData("unknown-credential")]
    [InlineData("wrong-nonce")]
    [InlineData("wrong-browser")]
    [InlineData("expired")]
    [InlineData("unverified")]
    [InlineData("missing-subject")]
    public async Task Invalid_Google_proofs_never_create_users_or_sessions(string kind)
    {
        using var f = await AuthenticationFixture.Create(); var challenge = await f.Challenge();
        var token = f.Credential(challenge, verified: kind != "unverified");
        if (kind == "unknown-credential") token = "not-a-Google-token";
        if (kind == "wrong-nonce") f.Google.Identities[token] = f.Google.Identities[token] with { Nonce = "different" };
        if (kind == "missing-subject") f.Google.Identities[token] = f.Google.Identities[token] with { Subject = "" };
        if (kind == "wrong-browser") { f.Client.DefaultRequestHeaders.Remove("Cookie"); f.Client.DefaultRequestHeaders.Add("Cookie", "__Host-iges.google=wrong-browser"); }
        if (kind == "expired") f.Clock.Advance(TimeSpan.FromMinutes(5));
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = token });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.False(response.Headers.Contains("Set-Cookie"));
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(2, await db.Users.CountAsync()); Assert.Empty(await db.Set<BrowserSession>().ToListAsync());
    }

    [Fact]
    public async Task Used_Google_nonce_is_rejected_and_nonce_and_browser_secret_are_stored_only_as_hashes()
    {
        using var f = await AuthenticationFixture.Create(); var challenge = await f.Challenge(); var token = f.Credential(challenge);
        using (var scope = f.Scope())
        {
            var attempt = await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Set<GoogleAuthenticationAttempt>().SingleAsync();
            Assert.NotEqual(challenge.Nonce, attempt.NonceHash); Assert.Equal(64, attempt.NonceHash.Length); Assert.Equal(64, attempt.BrowserHash.Length);
        }
        var body = new { challenge.AttemptId, Credential = token };
        Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", body)).StatusCode);
    }

    [Theory]
    [InlineData("member@workspace.example", "workspace.example", true)]
    [InlineData("member@thirdparty.example", null, false)]
    public async Task Workspace_and_third_party_email_policy_is_enforced(string email, string? domain, bool confirmed)
    {
        using var f = await AuthenticationFixture.Create(); var challenge = await f.Challenge();
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = f.Credential(challenge, email: email, domain: domain) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = f.Scope(); var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByLoginAsync("Google", "google-subject-1"))!;
        Assert.Equal(confirmed, user.EmailConfirmed);
        Assert.Equal(confirmed, response.Headers.Contains("Set-Cookie"));
        if (!confirmed) { Assert.True((await response.Content.ReadFromJsonAsync<GooglePending>())!.VerificationRequired); Assert.Single(f.Mail.Messages); }
    }

    [Fact]
    public async Task Explicit_link_requires_password_and_preserves_owner_roles_stamp_and_existing_session()
    {
        using var f = await AuthenticationFixture.Create(); var session = await f.Session();
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        var challenge = await f.Challenge("link"); var credential = f.Credential(challenge);
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/account/google/link", new { challenge.AttemptId, Credential = credential })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/admin/me")).StatusCode);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var owner = (await users.FindByLoginAsync("Google", "google-subject-1"))!;
        Assert.Equal(f.OwnerId, owner.Id); Assert.Contains("Administrator", await users.GetRolesAsync(owner));
        Assert.True(await users.CheckPasswordAsync(owner, AuthenticationFixture.Password));
        Assert.Equal(new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken).Claims.Single(c => c.Type == "security_stamp").Value, owner.SecurityStamp);
    }

    [Fact]
    public async Task Linking_with_wrong_password_or_another_users_session_is_denied()
    {
        using var f = await AuthenticationFixture.Create(); var owner = await f.Session(); var other = await f.Session(AuthenticationFixture.Other);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        var challenge = await f.Challenge("link");
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/account/google/challenge", new { CurrentPassword = "WrongPassword1!" })).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", other.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/account/google/link", new { challenge.AttemptId, Credential = f.Credential(challenge) })).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Google_only_password_setup_needs_fresh_matching_Google_identity(bool wrongGoogleAccount)
    {
        using var f = await AuthenticationFixture.Create(); var signup = await f.Challenge();
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { signup.AttemptId, Credential = f.Credential(signup) });
        var token = (await response.Content.ReadFromJsonAsync<string>())!;
        await f.Request("google-user@gmail.com"); Assert.Empty(f.Mail.Messages);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var challenge = await f.Challenge("password");
        var credential = f.Credential(challenge, subject: wrongGoogleAccount ? "another-subject" : "google-subject-1");
        using var setup = await f.Client.PostAsJsonAsync("/api/v1/account/password/setup", new { challenge.AttemptId, Credential = credential, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword });
        Assert.Equal(wrongGoogleAccount ? HttpStatusCode.BadRequest : HttpStatusCode.NoContent, setup.StatusCode);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal(!wrongGoogleAccount, await users.HasPasswordAsync((await users.FindByLoginAsync("Google", "google-subject-1"))!));
        Assert.Equal(wrongGoogleAccount ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
    }

    [Fact]
    public async Task Locked_account_cannot_bypass_lockout_with_Google()
    {
        using var f = await AuthenticationFixture.Create(); var signup = await f.Challenge();
        Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { signup.AttemptId, Credential = f.Credential(signup) })).StatusCode);
        using (var scope = f.Scope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.SetLockoutEndDateAsync((await users.FindByLoginAsync("Google", "google-subject-1"))!, DateTimeOffset.UtcNow.AddMinutes(30))).Succeeded);
        }
        var login = await f.Challenge("signin");
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { login.AttemptId, Credential = f.Credential(login) })).StatusCode);
    }

    [Fact]
    public async Task Cross_origin_requests_and_missing_custom_header_are_rejected()
    {
        using var f = await AuthenticationFixture.Create();
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/challenge", new { Purpose = "signup" })).StatusCode);
        f.Client.DefaultRequestHeaders.Add("Origin", "https://attacker.example"); f.Client.DefaultRequestHeaders.Add("X-IGES-Google", "1");
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client.PostAsJsonAsync("/api/v1/auth/google/challenge", new { Purpose = "signup" })).StatusCode);
    }

    private sealed record GooglePending(bool VerificationRequired);

    [Theory]
    [InlineData("jwt-only")]
    [InlineData("old-signup-proof")]
    [InlineData("invalid-credential")]
    [InlineData("wrong-nonce")]
    [InlineData("wrong-browser")]
    [InlineData("expired")]
    [InlineData("cross-session")]
    [InlineData("cross-account")]
    [InlineData("wrong-purpose")]
    [InlineData("no-session")]
    public async Task Password_setup_rejects_direct_API_bypasses_and_preserves_existing_credentials(string kind)
    {
        using var f = await AuthenticationFixture.Create();
        var signup = await f.Challenge(); var signupCredential = f.Credential(signup);
        using var registered = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { signup.AttemptId, Credential = signupCredential });
        var token = (await registered.Content.ReadFromJsonAsync<string>())!;
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var challenge = await f.Challenge("password"); var credential = f.Credential(challenge);
        if (kind == "jwt-only") credential = "";
        if (kind == "old-signup-proof") { challenge = signup; credential = signupCredential; }
        if (kind == "invalid-credential") credential = "forged-credential";
        if (kind == "wrong-nonce") f.Google.Identities[credential] = f.Google.Identities[credential] with { Nonce = "wrong" };
        if (kind == "wrong-browser") { f.Client.DefaultRequestHeaders.Remove("Cookie"); f.Client.DefaultRequestHeaders.Add("Cookie", "__Host-iges.google=other-browser"); }
        if (kind == "expired") f.Clock.Advance(TimeSpan.FromMinutes(5));
        if (kind == "cross-session") f.Client.DefaultRequestHeaders.Authorization = new("Bearer", (await f.Session("google-user@gmail.com")).AccessToken);
        if (kind == "cross-account") f.Client.DefaultRequestHeaders.Authorization = new("Bearer", (await f.Session(AuthenticationFixture.Other)).AccessToken);
        if (kind == "wrong-purpose") { challenge = await f.Challenge("signin"); credential = f.Credential(challenge); }
        if (kind == "no-session") f.Client.DefaultRequestHeaders.Authorization = null;
        string? hash, stamp, googleId;
        using (var before = f.Scope())
        {
            var user = (await before.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByLoginAsync("Google", "google-subject-1"))!;
            hash = user.PasswordHash; stamp = user.SecurityStamp; googleId = user.Id;
        }
        using var result = await f.Client.PostAsJsonAsync("/api/v1/account/password/setup", new { challenge.AttemptId, Credential = credential, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword });
        Assert.Equal(kind == "no-session" ? HttpStatusCode.Unauthorized : HttpStatusCode.BadRequest, result.StatusCode);
        Assert.False(result.Headers.Contains("Set-Cookie"));
        using var after = f.Scope(); var users = after.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var unchanged = (await users.FindByIdAsync(googleId!))!;
        Assert.False(await users.HasPasswordAsync(unchanged)); Assert.Equal(hash, unchanged.PasswordHash); Assert.Equal(stamp, unchanged.SecurityStamp);
        Assert.True(unchanged.EmailConfirmed); Assert.Equal(new[] { "User" }, await users.GetRolesAsync(unchanged));
        Assert.Equal(3, await after.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Users.CountAsync());
    }

    [Fact]
    public async Task Password_setup_then_normal_change_preserves_Google_login_and_unrelated_sessions_and_rejects_replay()
    {
        using var f = await AuthenticationFixture.Create(); var signup = await f.Challenge();
        using var registered = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { signup.AttemptId, Credential = f.Credential(signup) });
        var oldToken = (await registered.Content.ReadFromJsonAsync<string>())!;
        var secondSession = await f.Session("google-user@gmail.com"); var unrelated = await f.Session(AuthenticationFixture.Other);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", oldToken);
        var challenge = await f.Challenge("password"); var body = new { challenge.AttemptId, Credential = f.Credential(challenge), NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword };
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/account/password/setup", body)).StatusCode);
        foreach (var revoked in new[] { oldToken, secondSession.AccessToken })
        {
            f.Client.DefaultRequestHeaders.Authorization = new("Bearer", revoked);
            Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        }
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", unrelated.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        using var passwordLogin = await f.Client.PostAsJsonAsync("/api/v1/auth/login", new { Email = "google-user@gmail.com", Password = AuthenticationFixture.NextPassword });
        Assert.Equal(HttpStatusCode.OK, passwordLogin.StatusCode);
        var passwordToken = (await passwordLogin.Content.ReadFromJsonAsync<string>())!;
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", passwordToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/account/password/setup", body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        var google = await f.Challenge("signin");
        using var googleLogin = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { google.AttemptId, Credential = f.Credential(google) });
        Assert.Equal(HttpStatusCode.OK, googleLogin.StatusCode);
        var googleToken = (await googleLogin.Content.ReadFromJsonAsync<string>())!;
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", googleToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/account/password", new { CurrentPassword = "Wrong1!", NewPassword = "ChangedPassword1!", ConfirmNewPassword = "ChangedPassword1!" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        // No extra Google challenge: normal change requires the current local password.
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/account/password", new { CurrentPassword = AuthenticationFixture.NextPassword, NewPassword = "ChangedPassword1!", ConfirmNewPassword = "ChangedPassword1!" })).StatusCode);
        foreach (var revoked in new[] { passwordToken, googleToken })
        {
            f.Client.DefaultRequestHeaders.Authorization = new("Bearer", revoked);
            Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        }
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", unrelated.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        using var scope = f.Scope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByLoginAsync("Google", "google-subject-1"))!;
        Assert.True(await users.CheckPasswordAsync(user, "ChangedPassword1!")); Assert.Equal(new[] { "User" }, await users.GetRolesAsync(user));
    }

    [Fact]
    public async Task Attempt_expiring_during_Google_validation_cannot_be_consumed_after_its_deadline()
    {
        using var f = await AuthenticationFixture.Create(); var challenge = await f.Challenge();
        var credential = f.Credential(challenge);
        f.Google.BeforeValidation = () => f.Clock.Advance(TimeSpan.FromMinutes(5));
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = credential });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }
}
