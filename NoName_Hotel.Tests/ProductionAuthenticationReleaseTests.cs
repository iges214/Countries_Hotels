using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;
using Xunit.Abstractions;

namespace NoName_Hotel.Tests;

// Connections are issued only by the loopback/LocalDB test database factory.
// Release scripts are versioned test assets; no production connection is used.
public sealed class ProductionAuthenticationReleaseTests(ITestOutputHelper output)
{
    private const string Baseline = "20261123154033_EmailVerificationInfrastructure";
    private static string Script(string name) => SqlTestDatabase.Script(name);
    private static string Configure(string script, string database) => script
        .Replace("DECLARE @ExpectedDatabase sysname = N'REPLACE_WITH_TEST_DATABASE_NAME';", $"DECLARE @ExpectedDatabase sysname = N'{database}';")
        .Replace("DECLARE @ConnectedToExpectedServerConfirmed bit = 0;", "DECLARE @ConnectedToExpectedServerConfirmed bit = 1;")
        .Replace("DECLARE @AllAccountWritersStopped bit = 0;", "DECLARE @AllAccountWritersStopped bit = 1;")
        .Replace("DECLARE @BackupConfirmed bit = 0;", "DECLARE @BackupConfirmed bit = 1;");

    private async Task<(NoName_hotel_DbContext Db, string Name)> Create()
    {
        var connection = SqlTestDatabase.NewConnection();
        var name = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection).InitialCatalog;
        output.WriteLine("New isolated SQL test database: " + name);
        var db = new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>()
            .UseSqlServer(connection).Options);
        await db.Database.MigrateAsync(Baseline);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO dbo.AspNetUsers (Id,UserName,NormalizedUserName,Email,NormalizedEmail,EmailConfirmed,PasswordHash,SecurityStamp,ConcurrencyStamp,PhoneNumberConfirmed,TwoFactorEnabled,LockoutEnabled,AccessFailedCount,FirstName,LastName)
            VALUES (N'legacy-admin',N'legacy@example.test',N'LEGACY@EXAMPLE.TEST',N'legacy@example.test',N'LEGACY@EXAMPLE.TEST',1,N'fake-hash-admin',N'stamp-admin',N'concurrency-admin',0,0,1,0,N'Legacy',N'Admin'),
                   (N'new-unverified',N'new@example.test',N'NEW@EXAMPLE.TEST',N'new@example.test',N'NEW@EXAMPLE.TEST',0,N'fake-hash-new',N'stamp-new',N'concurrency-new',0,0,1,0,N'New',N'Guest');
            UPDATE dbo.EmailVerificationStates SET ActivatedAt='2026-11-27T00:00:00',LegacyAccountsConfirmed=1 WHERE Id=1;
            INSERT INTO dbo.AspNetUserRoles (UserId,RoleId) SELECT N'legacy-admin',Id FROM dbo.AspNetRoles WHERE Name=N'Administrator';
            """);
        var session = new BrowserSession { Id = Guid.NewGuid(), UserId = "legacy-admin", SecurityStamp = "stamp-admin", IdleUntil = DateTime.UtcNow.AddHours(6), ExpiresAt = DateTime.UtcNow.AddHours(24) };
        db.Add(session); db.Add(new BrowserRefreshToken { SessionId = session.Id, Hash = new string('A', 64) });
        var country = await db.Countries.Select(c => c.CountryId).FirstAsync();
        var hotel = new Hotel { Name = "Isolated release fixture", Address = "Test only", CountryId = country, TotalRooms = 2, PerNightRate = 100 };
        db.Hotels.Add(hotel); await db.SaveChangesAsync();
        var arrival = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        // Historical release scripts are tested against their original schema, not Phase 1 columns.
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Bookings (HotelId,UserId,CheckIn,CheckOut,Guest,Rooms,Totalprice,CreateAt,UpdateAt,Status) VALUES ({hotel.Id},N'legacy-admin',{arrival},{arrival.AddDays(1)},1,1,100,{DateTime.UtcNow},{DateTime.UtcNow},N'Pending')");
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        return (db, name);
    }

    private static async Task<string> Fingerprint(NoName_hotel_DbContext db)
    {
        var rows = await db.Database.SqlQueryRaw<FingerprintRow>("""
            SELECT
              (SELECT Id,PasswordHash,SecurityStamp,ConcurrencyStamp,EmailConfirmed FROM dbo.AspNetUsers ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES) AS UsersJson,
              (SELECT * FROM dbo.AspNetUserRoles ORDER BY UserId,RoleId FOR JSON PATH) AS RolesJson,
              (SELECT * FROM dbo.BrowserSessions ORDER BY Id FOR JSON PATH) AS SessionsJson,
              (SELECT * FROM dbo.BrowserRefreshTokens ORDER BY Hash FOR JSON PATH) AS RefreshJson,
              (SELECT * FROM dbo.EmailVerificationStates ORDER BY Id FOR JSON PATH) AS PolicyJson,
              (SELECT * FROM dbo.Bookings ORDER BY Id FOR JSON PATH) AS BookingsJson
            """).ToListAsync();
        return JsonSerializer.Serialize(rows.Single());
    }

    [Fact]
    public async Task Guarded_release_is_atomic_idempotent_and_preserves_active_policy_users_roles_bookings_and_sessions()
    {
        var fixture = await Create(); await using var db = fixture.Db;
        var before = await Fingerprint(db);
        var raw = Script("02-guarded-authentication-migration.sql");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync(raw), 51200, "Wrong database");
        var configured = Configure(raw, fixture.Name);
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync(configured.Replace("DECLARE @BackupConfirmed bit = 1;", "DECLARE @BackupConfirmed bit = 0;")), 51220, "verified backups");
        await db.Database.ExecuteSqlRawAsync(Configure(Script("01-read-only-preflight.sql"), fixture.Name));
        Assert.Equal(before, await Fingerprint(db));
        var postMigration = Configure(Script("03-read-only-post-migration.sql"), fixture.Name);
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync(postMigration), 51209, "not applied");
        // A later DDL failure must roll back the earlier nullable column/tables/history.
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync(configured.Replace("CREATE TABLE [dbo].[PasswordRecoveryStates]", "CREATE TABLE [dbo].[AspNetUsers]")), 2714, "already an object named");
        Assert.Equal(15, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(0, (await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN COL_LENGTH('dbo.AspNetUsers','CredentialsChangedAtUtc') IS NULL THEN 0 ELSE 1 END AS Value").ToListAsync()).Single());
        Assert.Equal(before, await Fingerprint(db));
        await db.Database.ExecuteSqlRawAsync(configured);
        Assert.Equal(before, await Fingerprint(db));
        Assert.Equal(16, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.All(await db.Users.ToListAsync(), u => Assert.Null(u.CredentialsChangedAtUtc));
        Assert.False((await db.Users.SingleAsync(u => u.Id == "new-unverified")).EmailConfirmed);
        await db.Database.ExecuteSqlRawAsync(Configure(Script("03-read-only-post-migration.sql"), fixture.Name));
        // A rerun after legitimate feature use must preserve Google-only users,
        // original pending flags and credential-revocation metadata as well.
        var used = new ApplicationUser { Id = "later-google", UserName = "later@gmail.com", Email = "later@gmail.com", EmailConfirmed = true, SecurityStamp = "later-stamp", CredentialsChangedAtUtc = DateTime.UtcNow };
        db.Users.Add(used); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var afterUse = await Fingerprint(db); var marker = (await db.Users.SingleAsync(u => u.Id == used.Id)).CredentialsChangedAtUtc;
        await db.Database.ExecuteSqlRawAsync(configured);
        Assert.Equal(afterUse, await Fingerprint(db));
        db.ChangeTracker.Clear(); Assert.Equal(marker, (await db.Users.SingleAsync(u => u.Id == used.Id)).CredentialsChangedAtUtc);
        Assert.False((await db.Users.SingleAsync(u => u.Id == "new-unverified")).EmailConfirmed);
    }

    [Theory]
    [InlineData("partial-schema")]
    [InlineData("unknown-history")]
    [InlineData("inactive-policy")]
    [InlineData("incompatible-schema")]
    public async Task Release_guards_reject_incompatible_state_without_guessing_or_changing_users(string kind)
    {
        var fixture = await Create(); await using var db = fixture.Db;
        if (kind == "partial-schema") await db.Database.ExecuteSqlRawAsync("CREATE TABLE dbo.GoogleAuthenticationAttempts (Id int NOT NULL PRIMARY KEY)");
        if (kind == "unknown-history") await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.__EFMigrationsHistory VALUES(N'20990101000000_Unknown',N'10.0.15')");
        if (kind == "inactive-policy") await db.Database.ExecuteSqlRawAsync("UPDATE dbo.EmailVerificationStates SET ActivatedAt=NULL WHERE Id=1");
        if (kind == "incompatible-schema")
        {
            await db.Database.MigrateAsync("20261129113058_AuthenticationRecoveryAndGoogle");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE dbo.PasswordRecoveryStates ALTER COLUMN GrantHash nvarchar(64) NULL");
        }
        var before = await Fingerprint(db);
        // Setup/file errors occur outside the assertion and must fail the test.
        var script = Configure(Script("02-guarded-authentication-migration.sql"), fixture.Name);
        var (number, message) = kind switch
        {
            "partial-schema" => (51208, "Partial authentication schema"),
            "unknown-history" => (51204, "Unknown migration history"),
            "inactive-policy" => (51207, "verification must already be active"),
            "incompatible-schema" => (51210, "Schema mismatch"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync(script), number, message);
        Assert.Equal(before, await Fingerprint(db));
    }

    public sealed class FingerprintRow
    {
        public string UsersJson { get; set; } = "";
        public string RolesJson { get; set; } = "";
        public string SessionsJson { get; set; } = "";
        public string RefreshJson { get; set; } = "";
        public string PolicyJson { get; set; } = "";
        public string BookingsJson { get; set; } = "";
    }
}
