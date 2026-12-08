using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

internal sealed class AuthenticationFixture : IDisposable
{
    public const string Email = "owner+otp@example.test";
    public const string Other = "other@example.test";
    public const string Password = "OriginalPassword1!";
    public const string NextPassword = "RecoveredPassword1!";
    private TestApplication root = null!;
    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public HttpClient Client { get; private set; } = null!;
    public AuthClock Clock { get; }
    public TestMail Mail { get; } = new();
    public TestGoogle Google { get; } = new();
    public string OwnerId { get; private set; } = "";
    public string GoogleCookie { get; private set; } = "";

    private AuthenticationFixture(AuthClock? clock) => Clock = clock ?? new AuthClock();
    public static async Task<AuthenticationFixture> Create(string? databasePath = null, IDataProtectionProvider? protection = null, AuthClock? clock = null, string? sqlConnection = null)
    {
        var f = new AuthenticationFixture(clock);
        f.root = new TestApplication(f.Clock, healthChecksUiEnabled: false, databasePath: databasePath);
        f.App = f.root.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GoogleAuthentication:Enabled"] = "true",
                ["GoogleAuthentication:ClientId"] = "iges-tests.apps.googleusercontent.com",
                ["GoogleAuthentication:AllowedOrigins:0"] = "https://hotel.example.test",
                ["EmailVerification:FrontendUrl"] = "https://hotel.example.test",
                ["PasswordRecovery:WorkerEnabled"] = "false"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHotelMailSender>(); services.AddSingleton<IHotelMailSender>(f.Mail);
                services.RemoveAll<IGoogleCredentialValidator>(); services.AddSingleton<IGoogleCredentialValidator>(f.Google);
                services.RemoveAll<IDataProtectionProvider>(); services.AddSingleton(protection ?? new EphemeralDataProtectionProvider());
                if (sqlConnection is not null)
                {
                    var target = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sqlConnection);
                    if (target.DataSource != @"(localdb)\MSSQLLocalDB" || !target.InitialCatalog.StartsWith("IGES_Authentication_Tests_", StringComparison.Ordinal))
                        throw new InvalidOperationException("SQL tests require an explicitly isolated LocalDB target.");
                    services.RemoveAll<NoName_hotel_DbContext>();
                    services.AddScoped(_ => new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>()
                        .UseSqlServer(sqlConnection, sql => sql.EnableRetryOnFailure()).Options));
                }
            });
        });
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            if (sqlConnection is null) await db.Database.EnsureCreatedAsync();
            else await db.Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ActivateAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var email in new[] { Email, Other })
            {
                var existing = await users.FindByEmailAsync(email);
                if (existing is null)
                {
                    existing = new() { Email = email, UserName = email, EmailConfirmed = true, FirstName = "Test", LastName = "Guest" };
                    Assert.True((await users.CreateAsync(existing, Password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(existing, email == Email ? "Administrator" : "User")).Succeeded);
                }
                if (email == Email) f.OwnerId = existing.Id;
            }
        }
        f.Client = f.App.CreateClient(new() { BaseAddress = new Uri("https://hotel.example.test"), HandleCookies = false });
        f.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return f;
    }

    public IServiceScope Scope() => App.Services.CreateScope();
    public async Task<BrowserSessionTokens> Session(string email = Email)
    {
        using var scope = Scope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email))!;
        return await scope.ServiceProvider.GetRequiredService<BrowserSessionService>().StartAsync(user);
    }
    public async Task<RecoveryRequestResponse> Request(string email = Email, bool drain = true)
    {
        using var scope = Scope();
        var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        var result = await service.RequestAsync(new(email));
        Assert.True(result.IsSuccess);
        if (drain) while (await service.ProcessNextAsync()) { }
        return result.Value!;
    }
    public string Code => Regex.Match(Mail.Messages.Last(m => m.Text.Contains("password recovery code" )).Text, @"\b[0-9]{6}\b").Value;
    public async Task<ResultResponse> Verify(Guid challengeId, string code)
    {
        using var scope = Scope();
        var result = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().VerifyAsync(new(challengeId, code));
        return new(result.IsSuccess, result.Value?.RecoveryToken);
    }
    public async Task<GoogleChallengeResponse> Challenge(string purpose = "signup", string? password = null)
    {
        fHeaders();
        var path = purpose == "link" ? "/api/v1/account/google/challenge" : purpose == "password" ? "/api/v1/account/password/setup-challenge" : "/api/v1/auth/google/challenge";
        using var response = await Client.PostAsJsonAsync(path, purpose == "link" ? (object)new { CurrentPassword = password ?? Password } : new { Purpose = purpose });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GoogleCookie = response.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("__Host-iges.google=")).Split(';')[0];
        Client.DefaultRequestHeaders.Remove("Cookie"); Client.DefaultRequestHeaders.Add("Cookie", GoogleCookie);
        return (await response.Content.ReadFromJsonAsync<GoogleChallengeResponse>())!;
    }
    private void fHeaders()
    {
        Client.DefaultRequestHeaders.Remove("Origin"); Client.DefaultRequestHeaders.Add("Origin", "https://hotel.example.test");
        Client.DefaultRequestHeaders.Remove("X-IGES-Google"); Client.DefaultRequestHeaders.Add("X-IGES-Google", "1");
    }
    public string Credential(GoogleChallengeResponse challenge, string subject = "google-subject-1", string email = "google-user@gmail.com", bool verified = true, string? domain = null)
    {
        var token = "test-credential-" + Guid.NewGuid().ToString("N");
        Google.Identities[token] = new(subject, email, verified, domain, "Google", "Guest", challenge.Nonce);
        return token;
    }
    public void Dispose() { Client?.Dispose(); App?.Dispose(); root?.Dispose(); }
    public sealed record ResultResponse(bool Success, string? Token);

    internal sealed class TestMail : IHotelMailSender
    {
        public bool IsConfigured { get; set; } = true;
        public bool Fail { get; set; }
        public List<(string Recipient, string Text, string Html)> Messages { get; } = [];
        public Task SendHtmlAsync(string recipient, string subject, string text, string html, CancellationToken ct)
        {
            Messages.Add((recipient, text, html));
            if (Fail) throw new HttpRequestException("Fake provider failure");
            return Task.CompletedTask;
        }
        public Task SendReplyAsync(string recipient, string subject, string body, string? replyTo, CancellationToken ct) => SendHtmlAsync(recipient, subject, body, "", ct);
    }
    internal sealed class TestGoogle : IGoogleCredentialValidator
    {
        public Dictionary<string, GoogleIdentity> Identities { get; } = [];
        public Action? BeforeValidation { get; set; }
        public Task<GoogleIdentity?> ValidateAsync(string credential, CancellationToken ct)
        {
            BeforeValidation?.Invoke();
            return Task.FromResult(Identities.GetValueOrDefault(credential));
        }
    }
}

internal sealed class AuthClock : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan amount) => Now += amount;
}
