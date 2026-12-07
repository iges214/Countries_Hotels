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
        using var f = await AccountingFixture.Create();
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
    public async Task Cumulative_guest_refunds_cannot_exceed_the_item_policy_cap()
    {
        using var f = await AccountingFixture.Create(); using var scope = f.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>(); var service = scope.ServiceProvider.GetRequiredService<FinancialPostingService>();
        var at = DateTimeOffset.UtcNow.AddDays(-1);
        var policy = ReservationPolicyVersion.Publish(RoomCategory.Normal, 1, ApprovedReservationPolicies.Resolve(RoomCategory.Normal), at, at, "test-approver");
        db.Add(policy); await db.SaveChangesAsync();
        var item = await db.BookingRooms.SingleAsync();
        var snapshot = new ReservationItemSnapshot { ItemId = item.ItemId, PolicyVersionId = policy.Id, Category = RoomCategory.Normal, NightlyRate = 100,
            OriginalArrival = new(2027, 1, 1), OriginalDeparture = new(2027, 1, 3), RulesJson = policy.RulesJson, TermsVersion = "terms-1", DisclaimerVersion = "demo-1", AcceptedAtUtc = DateTimeOffset.UtcNow };
        db.Add(snapshot); await db.SaveChangesAsync();
        var obligation = await service.PostObligationAsync(1, f.BookingId, "accommodation", new(100), ObligationKind.Accommodation, snapshot.Id);
        var payment = await service.RecordSimulatedCollectionAsync(1, f.BookingId, "policy-refund-payment", new(100), PaymentMethod.SimulatedCash);
        var allocation = await service.AllocateAsync(1, payment, obligation, "policy-allocation", new(100));
        await service.ReserveRefundCapacityAsync(1, allocation, "refund-60", new(60), RefundKind.GuestCancellation);
        await service.ReserveRefundCapacityAsync(1, allocation, "refund-30", new(30), RefundKind.GuestCancellation);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReserveRefundCapacityAsync(1, allocation, "refund-extra", new(1), RefundKind.GuestCancellation));
        Assert.Contains("policy eligibility", error.Message);
        db.ChangeTracker.Clear(); Assert.Equal(90, await db.Set<RefundAllocation>().SumAsync(a => a.Amount));
    }

    [Fact]
    public async Task Adjustment_reversals_are_linked_balanced_idempotent_and_block_later_allocation()
    {
        using var f = await AccountingFixture.Create(); using var scope = f.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>(); var service = scope.ServiceProvider.GetRequiredService<FinancialPostingService>();
        var original = await db.Set<JournalEntry>().SingleAsync();
        var id = await service.ReverseJournalAsync(1, original.Id, "reverse-adjustment", "Correct isolated adjustment");
        Assert.Equal(id, await service.ReverseJournalAsync(1, original.Id, "reverse-adjustment", "Correct isolated adjustment"));
        var balances = await scope.ServiceProvider.GetRequiredService<FinancialBalanceReader>().ReadAsync(1, f.BookingId); Assert.Equal(0, balances.FolioDue);
        var payment = await service.RecordSimulatedCollectionAsync(1, f.BookingId, "reversal-credit", new(100), PaymentMethod.SimulatedCash);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.AllocateAsync(1, payment, f.ObligationId, "reversed-allocation", new(1)));
        Assert.Contains("reversed obligation", error.Message);
        db.ChangeTracker.Clear(); var reversal = await db.Set<JournalEntry>().Include(e => e.Lines).SingleAsync(e => e.Id == id);
        Assert.Equal(original.Id, reversal.ReversesEntryId); Assert.Equal(0, reversal.Lines.Sum(l => l.Debit - l.Credit));
        var collection = await db.Set<JournalEntry>().SingleAsync(e => e.SourceKey == "collection/" + payment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReverseJournalAsync(1, collection.Id, "invalid-reversal", "Cannot bypass collection corrections"));
    }

    [Fact]
    public async Task Provider_identity_precision_and_destructive_rollback_are_guarded_in_SQL()
    {
        using var f = await AccountingFixture.Create(); using var scope = f.Scope();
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
        Assert.Equal(18, (await db.Database.GetAppliedMigrationsAsync()).Count());
        // EF commits individual downgrade steps. Test the foundation's original destructive
        // rollback guard at its own schema boundary, after the constraint-only correction is undone.
        await db.Database.MigrateAsync("20261204224439_FinancialFoundation");
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        await SqlTestDatabase.RejectedAsync(() => db.Database.MigrateAsync(PreviousMigration), 51302, "rollback is refused");
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        await db.Database.MigrateAsync();
        Assert.Equal(18, (await db.Database.GetAppliedMigrationsAsync()).Count());
    }
}
