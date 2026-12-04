using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;
using Xunit;
using Xunit.Abstractions;

namespace NoName_Hotel.Tests;

public sealed class AuthenticationSqlServerTests(ITestOutputHelper output)
{
    private string NewDatabase()
    {
        var connection = SqlTestDatabase.NewConnection();
        output.WriteLine("Isolated test database: " + new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection).InitialCatalog);
        return connection;
    }

    [Fact]
    public async Task Settings_recovery_preserves_SQL_sessions_until_successful_reset()
    {
        using var f = await AuthenticationFixture.Create(sqlConnection: NewDatabase());
        var owner = await f.Session(); var other = await f.Session(AuthenticationFixture.Other);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        using var request = await f.Client.PostAsync("/api/v1/account/password/recovery/request", null);
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);
        var receipt = (await request.Content.ReadFromJsonAsync<NoName_Hotel.Application.DTO.AuthDto.RecoveryRequestResponse>())!;
        using (var scope = f.Scope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().ProcessNextAsync());
            Assert.True(await scope.ServiceProvider.GetRequiredService<BrowserSessionService>().IsActiveAsync(owner.SessionId, f.OwnerId));
        }
        Assert.Equal(AuthenticationFixture.Email, Assert.Single(f.Mail.Messages).Recipient);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        using var verified = await f.Client.PostAsJsonAsync("/api/v1/account/password/recovery/verify", new { receipt.ChallengeId, Code = f.Code });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var grant = (await verified.Content.ReadFromJsonAsync<NoName_Hotel.Application.DTO.AuthDto.RecoveryAuthorizationResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await f.Client.PostAsJsonAsync("/api/v1/account/password/recovery/reset", new { grant.RecoveryToken, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync("/api/v1/account")).StatusCode);
        using var after = f.Scope(); var sessions = after.ServiceProvider.GetRequiredService<BrowserSessionService>();
        Assert.Null(await sessions.RefreshAsync(owner.SessionId, owner.RefreshToken, true));
        Assert.NotNull(await sessions.RefreshAsync(other.SessionId, other.RefreshToken, true));
    }

    [Fact]
    public async Task Additive_migration_preserves_twelve_existing_accounts_admin_roles_booking_and_sessions()
    {
        await using var db = new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>().UseSqlServer(NewDatabase()).Options);
        await db.Database.MigrateAsync("20261123154033_EmailVerificationInfrastructure");
        // Insert only the old schema's columns: the current EF user model already
        // knows the new nullable column, which is deliberately absent at this point.
        for (var i = 0; i < 12; i++)
        {
            var id = "legacy-local-" + i; var email = $"legacy-{i}@example.test";
            var hash = new PasswordHasher<ApplicationUser>().HashPassword(new(), AuthenticationFixture.Password);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO [AspNetUsers] ([Id],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount],[FirstName],[LastName]) VALUES ({id},{email},{email.ToUpperInvariant()},{email},{email.ToUpperInvariant()},1,{hash},{"stamp-" + i},{"concurrency-" + i},0,0,1,0,N'Legacy',N'Guest')");
        }
        var adminRole = await db.Roles.Where(r => r.Name == "Administrator").Select(r => r.Id).SingleAsync();
        db.UserRoles.Add(new() { UserId = "legacy-local-0", RoleId = adminRole });
        var session = new BrowserSession { Id = Guid.NewGuid(), UserId = "legacy-local-0", SecurityStamp = "stamp-0", IdleUntil = DateTime.UtcNow.AddHours(6), ExpiresAt = DateTime.UtcNow.AddHours(24) };
        db.Add(session); db.Add(new BrowserRefreshToken { SessionId = session.Id, Hash = AuthenticationSecrets.Hash("isolated-test-refresh") });
        var countryId = await db.Countries.Select(c => c.CountryId).FirstAsync();
        var hotel = new Hotel { Name = "Isolated migration hotel", Address = "Local test fixture", CountryId = countryId, TotalRooms = 2, PerNightRate = 100 };
        db.Hotels.Add(hotel); await db.SaveChangesAsync();
        var booking = new Booking { HotelId = hotel.Id, UserId = "legacy-local-0", Guest = 2, Rooms = 1, CheckIn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), CheckOut = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Totalprice = 100 };
        // This fixture deliberately targets migration 15. Never write future columns through the current model.
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Bookings (HotelId,UserId,CheckIn,CheckOut,Guest,Rooms,Totalprice,CreateAt,UpdateAt,Status) VALUES ({booking.HotelId},{booking.UserId},{booking.CheckIn},{booking.CheckOut},{booking.Guest},{booking.Rooms},{booking.Totalprice},{booking.CreateAt},{booking.UpdateAt},{booking.Status.ToString()})");
        booking.Id = await db.Database.SqlQueryRaw<int>("SELECT TOP (1) Id AS Value FROM Bookings ORDER BY Id DESC").SingleAsync();
        const string select = "SELECT [Id],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[EmailConfirmed] FROM [AspNetUsers] ORDER BY [Id]";
        var before = JsonSerializer.Serialize(await db.Database.SqlQueryRaw<LegacySnapshot>(select).ToListAsync());
        await db.Database.MigrateAsync(); db.ChangeTracker.Clear();
        Assert.Equal(before, JsonSerializer.Serialize(await db.Database.SqlQueryRaw<LegacySnapshot>(select).ToListAsync()));
        Assert.Equal(12, await db.Users.CountAsync()); Assert.All(await db.Users.ToListAsync(), user => Assert.Null(user.CredentialsChangedAtUtc));
        Assert.Equal(adminRole, (await db.UserRoles.SingleAsync()).RoleId);
        Assert.Equal(booking.Id, (await db.Bookings.SingleAsync()).Id);
        Assert.False((await db.Set<BrowserSession>().SingleAsync()).Revoked);
        Assert.Equal("stamp-0", (await db.Set<BrowserSession>().SingleAsync()).SecurityStamp);
        Assert.Equal(AuthenticationSecrets.Hash("isolated-test-refresh"), (await db.Set<BrowserRefreshToken>().SingleAsync()).Hash);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Concurrent_Google_nonce_replay_issues_only_one_session()
    {
        using var f = await AuthenticationFixture.Create(sqlConnection: NewDatabase());
        var challenge = await f.Challenge(); var credential = f.Credential(challenge);
        var replies = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => f.Client.PostAsJsonAsync("/api/v1/auth/google/sign-in", new { challenge.AttemptId, Credential = credential })));
        Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.OK)); Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(3, await db.Users.CountAsync()); Assert.Single(await db.UserLogins.ToListAsync()); Assert.Single(await db.Set<BrowserSession>().ToListAsync());
        foreach (var reply in replies) reply.Dispose();
    }

    [Fact]
    public async Task Concurrent_password_resets_consume_recovery_authorization_once()
    {
        using var f = await AuthenticationFixture.Create(sqlConnection: NewDatabase());
        var request = await f.Request(); var grant = await f.Verify(request.ChallengeId, f.Code);
        var replies = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => f.Client.PostAsJsonAsync("/api/v1/auth/reset-password", new { RecoveryToken = grant.Token, NewPassword = AuthenticationFixture.NextPassword, ConfirmNewPassword = AuthenticationFixture.NextPassword })));
        Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.NoContent)); Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        foreach (var reply in replies) reply.Dispose();
    }

    [Fact]
    public async Task Concurrent_linking_of_one_Google_subject_cannot_merge_two_local_accounts()
    {
        using var f = await AuthenticationFixture.Create(sqlConnection: NewDatabase());
        var firstSession = await f.Session(); var secondSession = await f.Session(AuthenticationFixture.Other);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", firstSession.AccessToken);
        var first = await f.Challenge("link"); var firstToken = f.Credential(first);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", secondSession.AccessToken);
        var second = await f.Challenge("link"); var secondToken = f.Credential(second);
        using var messageOne = new HttpRequestMessage(HttpMethod.Post, "/api/v1/account/google/link") { Content = JsonContent.Create(new { first.AttemptId, Credential = firstToken }) };
        messageOne.Headers.Authorization = new("Bearer", firstSession.AccessToken);
        using var messageTwo = new HttpRequestMessage(HttpMethod.Post, "/api/v1/account/google/link") { Content = JsonContent.Create(new { second.AttemptId, Credential = secondToken }) };
        messageTwo.Headers.Authorization = new("Bearer", secondSession.AccessToken);
        var replies = await Task.WhenAll(f.Client.SendAsync(messageOne), f.Client.SendAsync(messageTwo));
        Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.NoContent)); Assert.Equal(1, replies.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        using var scope = f.Scope(); var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(2, await db.Users.CountAsync()); Assert.Single(await db.UserLogins.ToListAsync());
        foreach (var reply in replies) reply.Dispose();
    }

    public sealed class LegacySnapshot
    {
        public string Id { get; set; } = "";
        public string? PasswordHash { get; set; }
        public string? SecurityStamp { get; set; }
        public string? ConcurrencyStamp { get; set; }
        public bool EmailConfirmed { get; set; }
    }
}
