using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using NoName_Hotel.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class EmailVerificationTests
{
    private const string Email = "new+guest@example.test";
    private const string Password = "ValidPassword1!";

    [Fact]
    public async Task Registration_maintenance_does_not_create_accounts_or_sessions()
    {
        using var root = new TestApplication(healthChecksUiEnabled: false);
        using var app = root.WithWebHostBuilder(builder => builder.UseSetting("Registration:Enabled", "false"));
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Database.EnsureCreatedAsync();
        using var client = app.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new { Email, Password, FirstName = "Ada", LastName = "Guest" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        using var check = app.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.Set<BrowserSession>().ToListAsync());
    }

    [Fact]
    public async Task Registration_sends_branded_identity_link_and_never_authenticates_until_explicit_confirmation()
    {
        using var f = await Fixture.Create();
        var registered = await f.Register();
        Assert.True(registered.VerificationRequired);
        var message = Assert.Single(f.Mail.Messages);
        Assert.Contains("IGES Hotel and Suites", message.Html);
        Assert.Contains("24 hours", message.Text);
        Assert.Contains("&lt;Ada&gt;", message.Html);
        var dto = f.Confirmation();
        var link = f.Link();
        Assert.Equal("https://hotel.example.test/verify-email", link.GetLeftPart(UriPartial.Path));
        Assert.Equal("", link.Query);
        Assert.DoesNotContain("returnTo", link.AbsoluteUri);
        using (var scope = f.App.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(registered.Id);
            Assert.False(user!.EmailConfirmed);
            Assert.NotEqual(Password, user.PasswordHash);
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Set<BrowserSession>().ToListAsync());
        }
        using var denied = await f.Client.PostAsJsonAsync("/api/v1/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.False(denied.Headers.Contains("Set-Cookie"));
        Assert.Equal("email_confirmation_required", (await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        // Scanner GET requests never mutate confirmation state.
        Assert.False((await f.Client.GetAsync("/api/v1/auth/confirm-email")).IsSuccessStatusCode);
        using var confirmed = await f.Client.PostAsJsonAsync("/api/v1/auth/confirm-email", dto);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.False(confirmed.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/auth/confirm-email", dto)).StatusCode);
        using var login = await f.Client.PostAsJsonAsync("/api/v1/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True(login.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("tampered")]
    [InlineData("malformed")]
    [InlineData("wrong-user")]
    [InlineData("wrong-purpose")]
    [InlineData("expired")]
    public async Task Invalid_tokens_never_confirm_accounts(string kind)
    {
        using var f = await Fixture.Create(expired: kind == "expired");
        var registered = await f.Register();
        var dto = f.Confirmation();
        if (kind == "tampered") dto = dto with { Token = dto.Token[..20] + (dto.Token[20] == 'A' ? "B" : "A") + dto.Token[21..] };
        if (kind == "malformed") dto = dto with { Token = "%%%" };
        if (kind == "wrong-user")
        {
            using var scope = f.App.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var other = new ApplicationUser { UserName = "other@example.test", Email = "other@example.test" };
            Assert.True((await users.CreateAsync(other, Password)).Succeeded);
            dto = dto with { UserId = other.Id };
        }
        if (kind == "wrong-purpose")
        {
            using var scope = f.App.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var token = await users.GeneratePasswordResetTokenAsync((await users.FindByIdAsync(registered.Id))!);
            dto = dto with { Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)) };
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await f.Client.PostAsJsonAsync("/api/v1/auth/confirm-email", dto)).StatusCode);
        using var check = f.App.Services.CreateScope();
        Assert.False((await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(registered.Id))!.EmailConfirmed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resend_is_neutral_cooldown_is_durable_and_provider_failure_preserves_pending_account(bool providerFails)
    {
        using var f = await Fixture.Create(fail: providerFails);
        var registered = await f.Register();
        foreach (var email in new[] { Email, "missing@example.test" })
        {
            var response = await f.Client.PostAsJsonAsync("/api/v1/auth/resend-verification", new { Email = email });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }
        Assert.Single(f.Mail.Messages); // registration and resend share the allowance
        f.Clock.Advance(TimeSpan.FromSeconds(61));
        using (var scope = f.App.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<EmailVerificationService>().ResendAsync(new(Email));
        Assert.Equal(2, f.Mail.Messages.Count);
        using var check = f.App.Services.CreateScope();
        Assert.False((await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(registered.Id))!.EmailConfirmed);
    }

    [Fact]
    public async Task Confirmed_accounts_do_not_receive_resends_and_unknowns_have_identical_responses()
    {
        using var f = await Fixture.Create();
        await f.Register();
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/auth/confirm-email", f.Confirmation())).StatusCode);
        f.Clock.Advance(TimeSpan.FromHours(2));
        foreach (var email in new[] { Email, "missing@example.test" })
            Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/auth/resend-verification", new { Email = email })).StatusCode);
        Assert.Single(f.Mail.Messages);
    }

    [Fact]
    public async Task Resend_has_an_IP_limit_with_retry_after()
    {
        using var f = await Fixture.Create();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/auth/resend-verification", new { Email })).StatusCode);
        using var rejected = await f.Client.PostAsJsonAsync("/api/v1/auth/resend-verification", new { Email });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Duplicate_registration_cannot_replace_password_roles_or_confirmation()
    {
        using var f = await Fixture.Create();
        var registered = await f.Register();
        var duplicate = await f.Client.PostAsJsonAsync("/api/v1/auth/register", new
        { Email, Password = "DifferentPassword1!", FirstName = "Other", LastName = "User", Role = "Administrator" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        using var scope = f.App.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(registered.Id))!;
        Assert.True(await users.CheckPasswordAsync(user, Password));
        Assert.Equal(new[] { "User" }, await users.GetRolesAsync(user));
        Assert.Single(f.Mail.Messages);
    }

    [Fact]
    public async Task Activation_preserves_legacy_admin_credentials_roles_sessions_and_is_never_repeated()
    {
        using var f = await Fixture.Create(active: false);
        string id, hash, stamp, concurrency;
        using (var scope = f.App.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = Email, Email = Email };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "Administrator")).Succeeded);
            id = user.Id; hash = user.PasswordHash!; stamp = user.SecurityStamp!; concurrency = user.ConcurrencyStamp!;
        }
        using var before = await f.Client.PostAsJsonAsync("/api/v1/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var token = (await before.Content.ReadAsStringAsync()).Trim('"');
        var sessionId = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.Single(c => c.Type == "session_id").Value;
        var cookie = before.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/admin/me")).StatusCode);
        using (var scope = f.App.Services.CreateScope())
        {
            var state = await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ActivateAsync();
            Assert.Equal(1, state.LegacyAccountsConfirmed);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(id))!;
            Assert.True(user.EmailConfirmed);
            Assert.Equal(hash, user.PasswordHash); Assert.Equal(stamp, user.SecurityStamp); Assert.Equal(concurrency, user.ConcurrencyStamp);
            Assert.Contains("Administrator", await users.GetRolesAsync(user));
        }
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/admin/me")).StatusCode);
        using var refresh = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/auth/session/{sessionId}/refresh") { Content = JsonContent.Create(new { Activity = true }) };
        refresh.Headers.Add("X-IGES-Session", "1"); refresh.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.SendAsync(refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.PostAsJsonAsync("/api/v1/auth/login", new { Email, Password })).StatusCode);
        RegisteredUserDto pending;
        using (var scope = f.App.Services.CreateScope())
            pending = (await scope.ServiceProvider.GetRequiredService<IUserServices>().RegisterAsync(new()
            { Email = "after@example.test", Password = Password, FirstName = "After", LastName = "Activation" })).Value!;
        using (var scope = f.App.Services.CreateScope())
        {
            var state = await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ActivateAsync();
            Assert.Equal(1, state.LegacyAccountsConfirmed);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.False((await users.FindByIdAsync(pending.Id))!.EmailConfirmed);
            Assert.True((await users.FindByIdAsync(id))!.EmailConfirmed);
        }
    }

    [Fact]
    public async Task Password_recovery_does_not_bypass_required_confirmation_and_lockout_is_preserved()
    {
        using var f = await Fixture.Create();
        var registered = await f.Register();
        using var scope = f.App.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(registered.Id))!;
        var token = await users.GeneratePasswordResetTokenAsync(user);
        Assert.True((await users.ResetPasswordAsync(user, token, "ChangedPassword1!")).Succeeded);
        var service = scope.ServiceProvider.GetRequiredService<IUserServices>();
        var denied = await service.LoginUserAsync(new() { Email = Email, Password = "ChangedPassword1!" });
        Assert.Equal("email_confirmation_required", Assert.Single(denied.Errors).Code);
        for (var i = 0; i < 5; i++) Assert.False((await service.LoginUserAsync(new() { Email = Email, Password = "WrongPassword1!" })).IsSuccess);
        Assert.True(await users.IsLockedOutAsync((await users.FindByIdAsync(registered.Id))!));
    }

    [Fact]
    public async Task Hourly_account_limits_and_shared_daily_monthly_budgets_survive_new_scopes()
    {
        using var f = await Fixture.Create();
        var registered = await f.Register();
        for (var i = 1; i < 6; i++)
        {
            f.Clock.Advance(TimeSpan.FromSeconds(61));
            using var scope = f.App.Services.CreateScope();
            Assert.Equal(i < 5, await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ReserveAccountEmailAsync(registered.Id, "verification"));
        }
        f.Clock.Advance(TimeSpan.FromHours(1));
        using (var scope = f.App.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>();
            Assert.True(await store.ReserveAccountEmailAsync(registered.Id, "verification"));
            Assert.True(await store.ReserveGlobalEmailAsync());
            Assert.False(await store.ReserveGlobalEmailAsync()); // shared minimum interval
            f.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(await store.ReserveGlobalEmailAsync());
        }
        using (var scope = f.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await db.Set<EmailVerificationState>().ExecuteUpdateAsync(set => set.SetProperty(s => s.DailyAttempts, 90));
            f.Clock.Advance(TimeSpan.FromSeconds(2));
            Assert.False(await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ReserveGlobalEmailAsync());
        }
        f.Clock.Advance(TimeSpan.FromDays(1));
        using (var scope = f.App.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>();
            Assert.True(await store.ReserveGlobalEmailAsync());
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await db.Set<EmailVerificationState>().ExecuteUpdateAsync(set => set.SetProperty(s => s.MonthlyAttempts, 2500));
            f.Clock.Advance(TimeSpan.FromSeconds(2));
            Assert.False(await store.ReserveGlobalEmailAsync());
        }
    }

    [Theory]
    [InlineData("https://evil.test/path")]
    [InlineData("http://hotel.example.test")]
    [InlineData("https://hotel.example.test/?redirect=evil")]
    public async Task Misconfigured_origins_reject_new_registration_without_creating_accounts(string origin)
    {
        using var f = await Fixture.Create(origin: origin);
        using var response = await f.Client.PostAsJsonAsync("/api/v1/auth/register", new { Email, Password, FirstName = "Ada", LastName = "Guest" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var scope = f.App.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Users.ToListAsync());
    }

    [Fact]
    public async Task Shared_sender_budget_does_not_commit_or_detach_callers_pending_changes()
    {
        using var f = await Fixture.Create();
        var registered = await f.Register();
        using var scope = f.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var user = await db.Users.AsTracking().SingleAsync(u => u.Id == registered.Id);
        user.FirstName = "Pending edit";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["HotelMail:Provider"] = "Resend", ["Resend:ApiKey"] = "fake-test-key", ["Resend:From"] = "no-reply@igeshotel.online" }).Build();
        using var http = new HttpClient(new AcceptedHttp());
        var sender = new HotelMailSender(config, new ResendMailClient(http, config, NullLogger<ResendMailClient>.Instance),
            scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>());
        await sender.SendReplyAsync("recipient@example.test", "Subject", "Reply", null, default);
        Assert.NotEqual(EntityState.Detached, db.Entry(user).State);
        using (var check = f.App.Services.CreateScope())
            Assert.Equal("<Ada>", (await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.Id))!.FirstName);
        await db.SaveChangesAsync();
        using (var check = f.App.Services.CreateScope())
            Assert.Equal("Pending edit", (await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.Id))!.FirstName);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync("recipient@example.test", "Subject", "Reply", default));
    }

    private sealed class AcceptedHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"18a66483-9d3e-4d96-a1f3-92ad367a1da2\"}") });
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan value) => now += value;
    }

    private sealed class RecordingMail(bool fail) : IHotelMailSender
    {
        public bool IsConfigured => true;
        public List<(string Text, string Html)> Messages { get; } = [];
        public Task SendHtmlAsync(string recipient, string subject, string text, string html, CancellationToken cancellationToken)
        { Messages.Add((text, html)); return fail ? Task.FromException(new InvalidOperationException("Test provider failure")) : Task.CompletedTask; }
        public Task SendReplyAsync(string recipient, string subject, string body, string? replyTo, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Fixture : IDisposable
    {
        private TestApplication root = null!;
        public WebApplicationFactory<Program> App { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public TestClock Clock { get; } = new();
        public RecordingMail Mail { get; private set; } = null!;
        public static async Task<Fixture> Create(bool active = true, bool fail = false, bool expired = false, string origin = "https://hotel.example.test")
        {
            var f = new Fixture { Mail = new RecordingMail(fail) };
            f.root = new TestApplication(f.Clock, healthChecksUiEnabled: false);
            f.App = f.root.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("EmailVerification:FrontendUrl", origin);
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IHotelMailSender>(); services.AddSingleton<IHotelMailSender>(f.Mail);
                    services.RemoveAll<IDataProtectionProvider>(); services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                    if (expired) services.PostConfigure<EmailConfirmationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromSeconds(-1));
                });
            });
            using (var scope = f.App.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Database.EnsureCreatedAsync();
                if (active) await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ActivateAsync();
            }
            f.Client = f.App.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
            return f;
        }
        public async Task<RegisteredUserDto> Register()
        {
            using var response = await Client.PostAsJsonAsync("/api/v1/auth/register", new { Email, Password, FirstName = "<Ada>", LastName = "Guest" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            return (await response.Content.ReadFromJsonAsync<RegisteredUserDto>())!;
        }
        public Uri Link() => new(Mail.Messages[0].Text.Split('\n').Single(line => line.StartsWith("https://")));
        public ConfirmEmailDto Confirmation()
        {
            var fragment = QueryHelpers.ParseQuery(Link().Fragment[1..]);
            return new(fragment["userId"].ToString(), fragment["token"].ToString());
        }
        public void Dispose() { Client?.Dispose(); App?.Dispose(); root?.Dispose(); }
    }
}
