using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;
using System.Text.RegularExpressions;

namespace NoName_Hotel.Tests;

public sealed class EmailVerificationSqlServerTests
{
    [Fact]
    public async Task Release_schema_script_is_atomic_guarded_idempotent_and_keeps_accounts_unchanged()
    {
        if (Environment.GetEnvironmentVariable("IGES_VERIFICATION_SQL_TESTS") != "1") return;
        var scriptPath = Environment.GetEnvironmentVariable("IGES_RELEASE_SCHEMA_SCRIPT");
        if (string.IsNullOrWhiteSpace(scriptPath)) return;
        var database = "NoNameHotel_EmailVerification_Tests_" + Guid.NewGuid().ToString("N");
        await using var db = new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>()
            .UseSqlServer($"Server=(localdb)\\MSSQLLocalDB;Database={database};Integrated Security=True;TrustServerCertificate=True").Options);
        await db.Database.MigrateAsync("20261104070132_BrowserSessionRenewal");
        // Seed/read only columns present in the historical migration-11 schema.
        // The current user model includes the later credential-change column.
        await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.AspNetUsers (Id,UserName,PasswordHash,SecurityStamp,ConcurrencyStamp,EmailConfirmed,PhoneNumberConfirmed,TwoFactorEnabled,LockoutEnabled,AccessFailedCount,FirstName,LastName) VALUES (N'release-legacy',N'release@example.test',N'release-password-marker',N'release-stamp',N'release-concurrency',0,0,0,1,0,N'Release',N'Test');");
        var script = await File.ReadAllTextAsync(scriptPath);
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(script));
        var configured = Regex.Replace(script, @"DECLARE @ExpectedDatabase sysname = N'[^']*';",
            $"DECLARE @ExpectedDatabase sysname = N'{database}';")
            .Replace("DECLARE @AllAccountWritersStopped bit = 0;", "DECLARE @AllAccountWritersStopped bit = 1;");
        // Force a later DDL batch to fail. Earlier migrations and their history must roll back.
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(configured.Replace(
            "CREATE TABLE [AccountEmailThrottles]", "CREATE TABLE [AspNetUsers]")));
        Assert.Equal(11, (await db.Database.GetAppliedMigrationsAsync()).Count());
        await db.Database.ExecuteSqlRawAsync(configured);
        Assert.Equal(15, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Null((await db.Set<EmailVerificationState>().AsNoTracking().SingleAsync()).ActivatedAt);
        var user = (await db.Database.SqlQueryRaw<HistoricalUser>("SELECT EmailConfirmed,PasswordHash,SecurityStamp,ConcurrencyStamp FROM dbo.AspNetUsers WHERE Id=N'release-legacy'").ToListAsync()).Single();
        Assert.False(user.EmailConfirmed);
        Assert.Equal("release-password-marker", user.PasswordHash);
        Assert.Equal("release-stamp", user.SecurityStamp);
        Assert.Equal("release-concurrency", user.ConcurrencyStamp);
        await db.Database.ExecuteSqlRawAsync(configured);
        Assert.Equal(15, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.False((await db.Database.SqlQueryRaw<HistoricalUser>("SELECT EmailConfirmed,PasswordHash,SecurityStamp,ConcurrencyStamp FROM dbo.AspNetUsers WHERE Id=N'release-legacy'").ToListAsync()).Single().EmailConfirmed);
    }

    [Fact]
    public async Task Offline_activation_SQL_refuses_unconfirmed_inputs_and_never_reconfirms_new_users()
    {
        if (Environment.GetEnvironmentVariable("IGES_VERIFICATION_SQL_TESTS") != "1") return;
        var database = "NoNameHotel_EmailVerification_Tests_" + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<NoName_hotel_DbContext>()
            .UseSqlServer($"Server=(localdb)\\MSSQLLocalDB;Database={database};Integrated Security=True;TrustServerCertificate=True").Options;
        await using var db = new NoName_hotel_DbContext(options);
        await db.Database.MigrateAsync();
        var legacy = new ApplicationUser { Id = "offline-admin", UserName = "offline@example.test",
            PasswordHash = "test-only-hash-marker", SecurityStamp = "security-marker", ConcurrencyStamp = "concurrency-marker" };
        db.Users.Add(legacy);
        var role = await db.Roles.SingleAsync(r => r.Name == "Administrator");
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = legacy.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        var script = await File.ReadAllTextAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../scripts/Activate-EmailVerification-Offline.sql")));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(script));
        var configured = script.Replace("DECLARE @ExpectedDatabase sysname = N'REPLACE_WITH_PRODUCTION_DATABASE_NAME';",
            $"DECLARE @ExpectedDatabase sysname = N'{database}';")
            .Replace("DECLARE @AllAccountWritersStopped bit = 0;", "DECLARE @AllAccountWritersStopped bit = 1;")
            .Replace("DECLARE @ExpectedExistingUserCount int = -1;", "DECLARE @ExpectedExistingUserCount int = 1;");
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(configured.Replace(
            "DECLARE @ExpectedExistingUserCount int = 1;", "DECLARE @ExpectedExistingUserCount int = 2;")));
        Assert.Null((await db.Set<EmailVerificationState>().AsNoTracking().SingleAsync()).ActivatedAt);
        await db.Database.ExecuteSqlRawAsync(configured);
        var confirmed = await db.Users.AsNoTracking().SingleAsync(u => u.Id == legacy.Id);
        Assert.True(confirmed.EmailConfirmed);
        Assert.Equal("test-only-hash-marker", confirmed.PasswordHash);
        Assert.Equal("security-marker", confirmed.SecurityStamp);
        Assert.Equal("concurrency-marker", confirmed.ConcurrencyStamp);
        Assert.Equal(1, await db.UserRoles.CountAsync());
        db.Users.Add(new ApplicationUser { Id = "after-offline-activation", UserName = "after@example.test" });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync(configured);
        Assert.False((await db.Users.AsNoTracking().SingleAsync(u => u.Id == "after-offline-activation")).EmailConfirmed);
        Assert.Equal(1, (await db.Set<EmailVerificationState>().AsNoTracking().SingleAsync()).LegacyAccountsConfirmed);
    }

    [Fact]
    public async Task Sql_server_migrations_and_activation_serialize_with_registration_and_never_rebackfill()
    {
        // Opt-in local integration only: no environment-supplied connection string.
        // A unique, separate LocalDB database is created and left for manual review.
        if (Environment.GetEnvironmentVariable("IGES_VERIFICATION_SQL_TESTS") != "1") return;
        var database = "NoNameHotel_EmailVerification_Tests_" + Guid.NewGuid().ToString("N");
        var connection = $"Server=(localdb)\\MSSQLLocalDB;Database={database};Integrated Security=True;TrustServerCertificate=True";
        using var root = new TestApplication(healthChecksUiEnabled: false);
        using var app = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("EmailVerification:FrontendUrl", "https://hotel.example.test");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<NoName_hotel_DbContext>();
                services.AddScoped(_ => new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>()
                    .UseSqlServer(connection, o => o.EnableRetryOnFailure()).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options));
                services.RemoveAll<IHotelMailSender>(); services.AddSingleton<IHotelMailSender, NoNetworkMail>();
            });
        });
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await db.Database.MigrateAsync();
            Assert.False((await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().StatusAsync()).Active);
            Assert.False(db.Database.HasPendingModelChanges());
        }
        Console.WriteLine("Isolated SQL Server verification database (left for manual review): " + database);
        using var registrationScope = app.Services.CreateScope();
        using var activationScope = app.Services.CreateScope();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var user = new ApplicationUser { UserName = "legacy-sql@example.test", Email = "legacy-sql@example.test" };
        var registration = registrationScope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().RegisterAsync(async active =>
        {
            Assert.False(active);
            var users = registrationScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(user, "LocalTestPassword1!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "Administrator")).Succeeded);
            entered.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(20));
            return Result<RegisteredUserDto>.Success(new() { Id = user.Id });
        });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var activation = activationScope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ActivateAsync();
        try
        {
            await Task.WhenAny(activation, Task.Delay(200));
            Assert.False(activation.IsCompleted); // It must wait for the registration transaction.
        }
        finally { release.TrySetResult(); }
        Assert.True((await registration).IsSuccess);
        Assert.Equal(1, (await activation).LegacyAccountsConfirmed);
        var hash = user.PasswordHash; var stamp = user.SecurityStamp; var concurrency = user.ConcurrencyStamp;
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var legacy = (await users.FindByIdAsync(user.Id))!;
            Assert.True(legacy.EmailConfirmed);
            Assert.Equal(hash, legacy.PasswordHash); Assert.Equal(stamp, legacy.SecurityStamp); Assert.Equal(concurrency, legacy.ConcurrencyStamp);
            Assert.Contains("Administrator", await users.GetRolesAsync(legacy));
        }
        RegisteredUserDto pending;
        using (var scope = app.Services.CreateScope())
            pending = (await scope.ServiceProvider.GetRequiredService<IUserServices>().RegisterAsync(new()
            { Email = "new-sql@example.test", Password = "LocalTestPassword1!", FirstName = "Local", LastName = "Test" })).Value!;
        Assert.True(pending.VerificationRequired);
        using (var scope = app.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>();
            Assert.Equal(1, (await store.ActivateAsync()).LegacyAccountsConfirmed);
            Assert.False((await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(pending.Id))!.EmailConfirmed);
        }
        // Multiple instances cannot reserve the same account allowance concurrently.
        async Task<bool> Reserve()
        {
            using var scope = app.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().ReserveAccountEmailAsync(user.Id, "recovery");
        }
        Assert.Single(await Task.WhenAll(Reserve(), Reserve(), Reserve()), allowed => allowed);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.MigrateAsync("20261121140530_BookingRequestIdentity"));
            Assert.True((await scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>().StatusAsync()).Active);
            // The later authentication migration has already been rolled back
            // before the active verification migration refuses its own Down.
            // Query the historical columns instead of the newer Identity model.
            Assert.False((await db.Database.SqlQueryRaw<HistoricalUser>(
                "SELECT EmailConfirmed,PasswordHash,SecurityStamp,ConcurrencyStamp FROM dbo.AspNetUsers WHERE Id={0}", pending.Id)
                .ToListAsync()).Single().EmailConfirmed);
        }
    }

    private sealed class HistoricalUser
    {
        public bool EmailConfirmed { get; set; }
        public string? PasswordHash { get; set; }
        public string? SecurityStamp { get; set; }
        public string? ConcurrencyStamp { get; set; }
    }

    private sealed class NoNetworkMail : IHotelMailSender
    {
        public bool IsConfigured => true;
        public Task SendReplyAsync(string recipient, string subject, string body, string? replyTo, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
