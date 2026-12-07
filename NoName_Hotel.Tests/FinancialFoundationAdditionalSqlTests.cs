using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;
using NoName_Hotel.Infrastructure.Finance;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed partial class FinancialFoundationSqlTests
{
    [Fact]
    public async Task Guest_grants_are_single_use_payload_bound_and_scoped_independently_of_accounts()
    {
        using var f = await BookingFixture.Create();
        var grantId = Guid.NewGuid(); var requestId = Guid.NewGuid(); const string secret = "isolated-guest-grant-secret";
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            var challenge = new GuestEmailChallenge { Email = "guest-otp@example.test", ProtectedCodeVerifier = "isolated-fixture", ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10), VerifiedAtUtc = DateTimeOffset.UtcNow };
            db.Add(challenge); db.Add(new GuestVerificationGrant { Id = grantId, ChallengeId = challenge.Id, SecretHash = AuthenticationSecrets.Hash(secret), ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(5) });
            await db.SaveChangesAsync();
        }
        async Task<Guid?> Consume(string value)
        { using var scope = f.Scope(); return await scope.ServiceProvider.GetRequiredService<GuestCapabilityStore>().ConsumeCheckoutGrantAsync(grantId, value, requestId, new string('A', 64)); }
        Assert.Null(await Consume("wrong-secret"));
        var replies = await Task.WhenAll(Consume(secret), Consume(secret)); Assert.NotNull(replies[0]); Assert.Equal(replies[0], replies[1]);
        using var final = f.Scope(); var dbFinal = final.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(1, await dbFinal.Set<GuestCheckoutRequest>().CountAsync());
        Assert.NotNull((await dbFinal.Set<GuestVerificationGrant>().SingleAsync()).ConsumedAtUtc);
        Assert.False((await dbFinal.Users.SingleAsync(u => u.Id == "guest")).EmailConfirmed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => final.ServiceProvider.GetRequiredService<GuestCapabilityStore>().ConsumeCheckoutGrantAsync(grantId, secret, Guid.NewGuid(), new string('B', 64)));
        dbFinal.ChangeTracker.Clear();
        var capability = new BalancePaymentCapability { BookingId = f.BookingId, SecretHash = AuthenticationSecrets.Hash("isolated-balance"), ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(5) };
        dbFinal.Add(capability); await dbFinal.SaveChangesAsync();
        var store = final.ServiceProvider.GetRequiredService<GuestCapabilityStore>();
        Assert.False(await store.ConsumeBalanceCapabilityAsync(capability.Id, secret));
        Assert.True(await store.ConsumeBalanceCapabilityAsync(capability.Id, "isolated-balance"));
        Assert.False(await store.ConsumeBalanceCapabilityAsync(capability.Id, "isolated-balance"));
        dbFinal.ChangeTracker.Clear(); dbFinal.Add(new BookingContact { BookingId = f.BookingId });
        var incomplete = await Assert.ThrowsAsync<InvalidOperationException>(() => dbFinal.SaveChangesAsync()); Assert.Contains("contact snapshot", incomplete.Message);
    }

    [Fact]
    public async Task Portfolio_migration_refuses_occupied_tables_before_dropping_any_table()
    {
        using var fixture = await BookingFixture.Create();
        using var scope = fixture.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        await db.Database.MigrateAsync("20261207095034_RequirePaymentReservationLifecycle");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO ReservationPolicyVersions (Id, PolicyKey, Version, Category, EffectiveFromUtc, PublishedAtUtc, PublishedBy, RulesJson)
            VALUES (NEWID(),'fixture',1,1,'2027-01-01','2027-01-01','fixture',NCHAR(123)+NCHAR(125))
            """);
        await SqlTestDatabase.RejectedAsync(() => db.Database.MigrateAsync(), 51400, "ReservationPolicyVersions contains data");
        Assert.Equal(1, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM ReservationPolicyVersions").SingleAsync());
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM CardAuthorizations").SingleAsync());
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync("DELETE FROM ReservationPolicyVersions"), 51301, "append-only");
        Assert.Equal(18, (await db.Database.GetAppliedMigrationsAsync()).Count());
    }

    [Fact]
    public async Task Payment_requires_verified_matching_evidence_and_collects_an_intent_only_once()
    {
        using var fixture = await BookingFixture.Create();
        using var scope = fixture.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var intent = new PaymentIntent { BookingId = fixture.BookingId, OperationKey = "room-payment", Amount = 50, Purpose = PaymentPurpose.FullAccommodation };
        var first = new PaymentAttempt { IntentId = intent.Id, Provider = PaymentProvider.PaystackTest, Reference = "first", ProviderTransactionId = "10" };
        var second = new PaymentAttempt { IntentId = intent.Id, Provider = PaymentProvider.PaystackTest, Reference = "second", ProviderTransactionId = "11", Status = PaymentAttemptStatus.VerifiedSuccess };
        db.AddRange(intent, first, second);
        await db.SaveChangesAsync();
        Task Collect(Guid attemptId, decimal amount) => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            db.Add(new Payment { BookingId = fixture.BookingId, AttemptId = attemptId, Amount = amount, Method = PaymentMethod.TestOnline, VerifiedAtUtc = DateTimeOffset.UtcNow });
            try { await db.SaveChangesAsync(); await tx.CommitAsync(); }
            finally { db.ChangeTracker.Clear(); }
        });
        Assert.Contains("verified matching", (await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(first.Id, 50))).Message);
        Assert.Contains("verified matching", (await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(second.Id, 49))).Message);
        await Collect(second.Id, 50);
        db.Attach(first);
        first.Status = PaymentAttemptStatus.VerifiedSuccess;
        await db.SaveChangesAsync();
        var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(first.Id, 50));
        Assert.Contains("already been collected", duplicate.Message);
        Assert.Single(await db.Set<Payment>().ToListAsync());
    }

    [Fact]
    public async Task Provider_identity_precision_and_destructive_rollback_are_guarded_in_SQL()
    {
        using var f = await BookingFixture.Create(); using var scope = f.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var i1 = new PaymentIntent { BookingId = f.BookingId, OperationKey = "provider-1", Amount = 1, Purpose = PaymentPurpose.FullAccommodation, CreatedAtUtc = DateTimeOffset.UtcNow };
        var i2 = new PaymentIntent { BookingId = f.BookingId, OperationKey = "provider-2", Amount = 1, Purpose = PaymentPurpose.FullAccommodation, CreatedAtUtc = DateTimeOffset.UtcNow };
        db.AddRange(i1, i2); await db.SaveChangesAsync();
        var attempt = new PaymentAttempt { IntentId = i1.Id, Provider = PaymentProvider.PaystackTest, Reference = "provider-reference-1", ProviderTransactionId = "18446744073709551615", CreatedAtUtc = DateTimeOffset.UtcNow };
        db.Add(attempt); await db.SaveChangesAsync(); Assert.Equal(8, attempt.RowVersion.Length);
        db.Add(new PaymentAttempt { IntentId = i2.Id, Provider = PaymentProvider.PaystackTest, Reference = "provider-reference-2", ProviderTransactionId = attempt.ProviderTransactionId, CreatedAtUtc = DateTimeOffset.UtcNow });
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); Assert.IsType<Microsoft.Data.SqlClient.SqlException>(duplicate.InnerException);
        Assert.Equal(2601, ((Microsoft.Data.SqlClient.SqlException)duplicate.InnerException!).Number); db.ChangeTracker.Clear();
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Payments (Id,AttemptId,BookingId,Method,Amount,CurrencyCode,IsSimulated,VerifiedAtUtc) VALUES (NEWID(),{attempt.Id},{f.BookingId},1,-1,'NGN',1,SYSUTCDATETIME())"), 547, "CHECK");
        Assert.Equal(19, (await db.Database.GetAppliedMigrationsAsync()).Count());
        // EF commits individual downgrade steps. Test the foundation's original destructive
        // rollback guard at its own schema boundary, after the constraint-only correction is undone.
        await db.Database.MigrateAsync("20261204224439_FinancialFoundation");
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        await SqlTestDatabase.RejectedAsync(() => db.Database.MigrateAsync(PreviousMigration), 51302, "rollback is refused");
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        await db.Database.MigrateAsync();
        Assert.Equal(19, (await db.Database.GetAppliedMigrationsAsync()).Count());
    }
}
