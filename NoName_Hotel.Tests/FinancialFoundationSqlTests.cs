using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;
using NoName_Hotel.Infrastructure.Finance;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed partial class FinancialFoundationSqlTests
{
    private const string PreviousMigration = "20261129113058_AuthenticationRecoveryAndGoogle";

    [Fact]
    public async Task Upgrade_preserves_all_legacy_states_rowversions_assignments_and_capacity_without_financial_backfill()
    {
        var options = new DbContextOptionsBuilder<NoName_hotel_DbContext>().UseSqlServer(SqlTestDatabase.NewConnection()).Options;
        await using var db = new NoName_hotel_DbContext(options);
        await db.Database.MigrateAsync(PreviousMigration);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO AspNetUsers (Id,UserName,FirstName,LastName,EmailConfirmed,PhoneNumberConfirmed,TwoFactorEnabled,LockoutEnabled,AccessFailedCount)
            VALUES (N'legacy-phase1',N'legacy-phase1@example.test',N'Legacy',N'Guest',0,0,0,1,0);
            INSERT INTO Hotels (Name,Address,CountryId,Rating,PerNightRate,TotalRooms,City,State,CurrencyCode,TimeZoneId,IsActive,IsDefaultBranch)
            VALUES (N'Isolated Phase 1',N'Test only',1,4,100,2,N'Warri',N'Delta',N'NGN',N'Africa/Lagos',1,0);
            INSERT INTO Rooms (HotelId,Number,Description,BedType,Amenities,MaxGuests,SizeSquareMetres,PerNightRate,IsPublished,IsOperational,IsHoneymoonSuite)
            VALUES (1,100,N'Test room',N'King',N'Test',2,25,100,0,1,0);
            INSERT INTO Bookings (HotelId,UserId,CheckIn,CheckOut,Guest,Rooms,Totalprice,CreateAt,UpdateAt,Status,ActualCheckInAt,ActualCheckOutAt,ClientRequestId,CreateRequestHash)
            VALUES (1,N'legacy-phase1','2027-01-01','2027-01-03',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Pending',NULL,NULL,NEWID(),REPLICATE('A',64)),
            (1,N'legacy-phase1','2027-01-04','2027-01-06',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Confirmed',NULL,NULL,NULL,NULL),
            (1,N'legacy-phase1','2027-01-07','2027-01-09',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Cancelled',NULL,NULL,NULL,NULL),
            (1,N'legacy-phase1','2027-01-10','2027-01-12',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Confirmed','2027-01-10',NULL,NULL,NULL),
            (1,N'legacy-phase1','2027-01-13','2027-01-15',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Confirmed','2027-01-13','2027-01-15',NULL,NULL);
            INSERT INTO BookingRooms (BookingId,RoomId,NightlyRate,Guests) VALUES (2,1,100,NULL);
            """);
        const string fingerprintSql = "SELECT Id,HotelId,UserId,CheckIn,CheckOut,Guest,Rooms,Totalprice,CreateAt,UpdateAt,Status,ActualCheckInAt,ActualCheckOutAt,ClientRequestId,CreateRequestHash,RowVersion FROM Bookings ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES";
        // SQL JSON scalar via a wrapper keeps the multi-row JSON intact.
        var before = (await db.Database.SqlQueryRaw<string>($"SELECT ({fingerprintSql}) AS Value").ToListAsync()).Single();
        await db.Database.MigrateAsync(); db.ChangeTracker.Clear();
        var after = (await db.Database.SqlQueryRaw<string>($"SELECT ({fingerprintSql}) AS Value").ToListAsync()).Single();
        Assert.Equal(before, after);
        var bookings = await db.Bookings.Include(b => b.RoomReservations).OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(5, bookings.Count); Assert.All(bookings, b => { Assert.Equal(ReservationWorkflow.Legacy, b.Workflow); Assert.Null(b.Lifecycle); Assert.Null(b.HoldExpiresAtUtc); Assert.Null(b.GuestCheckoutId); });
        var item = Assert.Single(bookings[1].RoomReservations);
        Assert.NotEqual(Guid.Empty, item.ItemId); Assert.Null(item.Adults); Assert.Null(item.Children); Assert.Equal(100, item.NightlyRate); Assert.Null(item.StayFrom);
        Assert.True(ReservationStanding.BlocksInventory(bookings[0], DateTimeOffset.UtcNow.AddYears(2)));
        Assert.False(ReservationStanding.BlocksInventory(bookings[2], DateTimeOffset.UtcNow));
        Assert.False(ReservationStanding.BlocksInventory(bookings[4], DateTimeOffset.UtcNow));
        Assert.False(BookingAvailability.HasCapacity(1, 1, bookings[0].CheckIn, bookings[0].CheckOut, [bookings[0]]));
        Assert.Equal(0, await db.Set<Payment>().CountAsync()); Assert.Equal(0, await db.Set<JournalEntry>().CountAsync());
        Assert.Equal(0, await db.Set<BookingContact>().CountAsync()); Assert.Equal(0, await db.Set<ReservationItemSnapshot>().CountAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        db.Update(bookings[0]); await db.SaveChangesAsync(); // EF Update flags unchanged properties too.
        bookings[0].Workflow = ReservationWorkflow.PaymentEnabled;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Collections_are_idempotent_and_concurrent_allocations_and_refunds_are_capped()
    {
        using var f = await AccountingFixture.Create();
        Guid payment;
        using (var scope = f.Scope())
        {
            var service = scope.ServiceProvider.GetRequiredService<FinancialPostingService>();
            payment = await service.RecordSimulatedCollectionAsync(1, f.BookingId, "receipt-one", new(100), PaymentMethod.SimulatedCash);
            Assert.Equal(payment, await service.RecordSimulatedCollectionAsync(1, f.BookingId, "receipt-one", new(100), PaymentMethod.SimulatedCash));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordSimulatedCollectionAsync(1, f.BookingId, "receipt-one", new(101), PaymentMethod.SimulatedCash));
        }
        async Task<bool> Allocate(string key)
        {
            using var scope = f.Scope();
            try { await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().AllocateAsync(1, payment, f.ObligationId, key, new(80)); return true; }
            catch (InvalidOperationException ex) { Assert.Contains("Allocations exceed", ex.Message); return false; }
        }
        var winners = await Task.WhenAll(Allocate("allocation-a"), Allocate("allocation-b"));
        Assert.Single(winners, x => x);
        Guid allocationId;
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            Assert.Equal(1, await db.Set<Payment>().CountAsync());
            var allocation = await db.Set<PaymentAllocation>().SingleAsync(); allocationId = allocation.Id;
            Assert.Equal(80, allocation.Amount); Assert.Equal(20, (await db.Set<Payment>().SingleAsync()).Amount - allocation.Amount);
            Assert.Equal(0, await db.Set<JournalLine>().Where(l => l.Account == JournalAccount.EarnedAccommodation).CountAsync());
        }
        async Task<bool> Refund(string key)
        {
            using var scope = f.Scope();
            try { await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().ReserveRefundCapacityAsync(1, allocationId, key, new(60), RefundKind.AuthorizedCorrection); return true; }
            catch (InvalidOperationException ex) { Assert.Contains("Refund capacity", ex.Message); return false; }
        }
        Assert.Single(await Task.WhenAll(Refund("refund-a"), Refund("refund-b")), x => x);
        using var final = f.Scope();
        var finalDb = final.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        Assert.Equal(60, await finalDb.Set<RefundAllocation>().SumAsync(a => a.Amount));
        Assert.Equal(RefundStatus.PendingReview, (await finalDb.Set<RefundRequest>().SingleAsync()).Status);
        Assert.Equal(3, await finalDb.Set<JournalEntry>().CountAsync()); // No refund journal before actual completion.
        var balances = await final.ServiceProvider.GetRequiredService<FinancialBalanceReader>().ReadAsync(1, f.BookingId);
        Assert.True(balances.LegacyUnassessed); Assert.Equal(100, balances.Collected); Assert.Equal(20, balances.UnallocatedCredit);
        Assert.Equal(0, balances.EarnedRevenue); Assert.Equal(60, balances.PendingRefunds); Assert.Equal(0, balances.CompletedRefunds);
    }

    [Fact]
    public async Task Retention_constraints_append_only_triggers_and_posting_uniqueness_are_real_SQL_guards()
    {
        using var f = await AccountingFixture.Create();
        using var scope = f.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().RecordSimulatedCollectionAsync(1, f.BookingId, "retained", new(100), PaymentMethod.SimulatedCash);
        var payment = await db.Set<Payment>().SingleAsync();
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Payments SET Amount=1 WHERE Id={payment.Id}"), 51301, "append-only");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM Payments WHERE Id={payment.Id}"), 51301, "append-only");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM Bookings WHERE Id={f.BookingId}"), 547, "REFERENCE");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlRawAsync("DELETE FROM AspNetUsers WHERE Id=N'guest'"), 547, "REFERENCE");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Payments (Id,AttemptId,BookingId,Method,Amount,CurrencyCode,IsSimulated,VerifiedAtUtc) VALUES (NEWID(),{payment.AttemptId},{f.BookingId},2,1,'NGN',1,SYSUTCDATETIME())"), 2601, "duplicate");
        db.ChangeTracker.Clear(); db.Remove(await db.Set<PaymentAttempt>().SingleAsync());
        var retained = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); Assert.Contains("retained", retained.Message);
        db.ChangeTracker.Clear(); db.Remove(await db.Set<FinancialAuditEvent>().FirstAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Outbox_is_transactional_claims_are_exclusive_and_expired_leases_are_fenced_after_restart()
    {
        using var f = await AccountingFixture.Create();
        var now = DateTimeOffset.UtcNow;
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync();
                scope.ServiceProvider.GetRequiredService<IDurableWorkStore>().Stage(new() { Kind = WorkKind.TransactionalOutbox, LogicalKey = "rollback", PayloadType = "test", DueAtUtc = now });
                await db.SaveChangesAsync(); await transaction.RollbackAsync();
            });
        }
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            Assert.Equal(0, await db.Set<DurableWorkItem>().CountAsync());
            db.Add(new DurableWorkItem { Kind = WorkKind.ScheduledJob, LogicalKey = "lease-test", PayloadType = "test", DueAtUtc = now.AddMinutes(-1) }); await db.SaveChangesAsync();
        }
        async Task<WorkLease?> Claim()
        {
            using var scope = f.Scope(); return await scope.ServiceProvider.GetRequiredService<IDurableWorkStore>().ClaimAsync(TimeSpan.FromMinutes(1));
        }
        var claims = await Task.WhenAll(Claim(), Claim()); var original = Assert.Single(claims, c => c is not null)!;
        using (var scope = f.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            await db.Set<DurableWorkItem>().Where(w => w.Id == original.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.LeaseUntilUtc, now.AddMinutes(-1)));
        }
        var recovered = (await Claim())!; Assert.NotEqual(original.LeaseId, recovered.LeaseId); Assert.Equal(2, recovered.Attempt);
        using var restarted = f.Scope(); var store = restarted.ServiceProvider.GetRequiredService<IDurableWorkStore>();
        Assert.False(await store.CompleteAsync(original.Id, original.LeaseId));
        Assert.True(await store.FailAsync(recovered.Id, recovered.LeaseId, WorkFailure.ProviderUncertain, TimeSpan.Zero));
        var last = (await Claim())!;
        Assert.True(await store.CompleteAsync(last.Id, last.LeaseId)); Assert.False(await store.CompleteAsync(last.Id, last.LeaseId));
        Assert.Null(await Claim());
        using (var exhausted = f.Scope())
        {
            var db = exhausted.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            db.Add(new DurableWorkItem { Kind = WorkKind.ScheduledJob, LogicalKey = "exhausted", DueAtUtc = now.AddMinutes(-1), MaximumAttempts = 1 }); await db.SaveChangesAsync();
            var limited = exhausted.ServiceProvider.GetRequiredService<IDurableWorkStore>();
            var lease = (await limited.ClaimAsync(TimeSpan.FromMinutes(1)))!;
            Assert.True(await limited.FailAsync(lease.Id, lease.LeaseId, WorkFailure.Transient, TimeSpan.Zero));
            Assert.Equal(WorkStatus.NeedsReview, (await db.Set<DurableWorkItem>().AsNoTracking().SingleAsync(w => w.Id == lease.Id)).Status);
        }
    }

    [Fact]
    public async Task Financial_permissions_require_explicit_grants_branch_access_and_independent_review()
    {
        using var f = await AccountingFixture.Create();
        using (var staff = f.Scope("other", "Hotel Admin"))
        {
            var permissions = staff.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            Assert.False(await permissions.AllowsAsync(1, FinancialPermission.ReviewRefund));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => permissions.GrantAsync(1, "other", FinancialPermission.ReviewRefund, "unauthorized"));
        }
        using (var system = f.Scope())
            await system.ServiceProvider.GetRequiredService<IFinancialPermissions>().GrantAsync(1, "other", FinancialPermission.ReviewRefund, "Independent reviewer");
        using (var staff = f.Scope("other", "Hotel Admin"))
        {
            var permissions = staff.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            Assert.False(await permissions.AllowsAsync(1, FinancialPermission.ReviewRefund)); // Role + grant do not replace assignment.
            var db = staff.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>(); db.Add(new HotelAdmin { HotelId = 1, UserId = "other" }); await db.SaveChangesAsync();
            Assert.True(await permissions.AllowsAsync(1, FinancialPermission.ReviewRefund));
            Assert.False(await permissions.AllowsAsync(2, FinancialPermission.ReviewRefund));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => permissions.DemandIndependentReviewAsync(1, FinancialPermission.ReviewRefund, "other", true, "self approval"));
            await permissions.DemandIndependentReviewAsync(1, FinancialPermission.ReviewRefund, "guest", false, "independent");
        }
        using (var system = f.Scope())
        {
            var db = system.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            var permissions = system.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            var posting = system.ServiceProvider.GetRequiredService<FinancialPostingService>();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => posting.RecordSimulatedCollectionAsync(1, f.BookingId,
                "permission-transfer", new(10), PaymentMethod.SimulatedBankTransfer));
            Assert.False(await db.Set<PaymentIntent>().AnyAsync(i => i.OperationKey == "permission-transfer"));
            await permissions.GrantAsync(1, "guest", FinancialPermission.VerifyTransfer, "Authorize simulated transfer verification");
            var transferId = await posting.RecordSimulatedCollectionAsync(1, f.BookingId, "permission-transfer", new(10), PaymentMethod.SimulatedBankTransfer);
            Assert.True(await db.Set<FinancialAuditEvent>().AnyAsync(a => a.Action == FinancialAuditAction.VerifyTransfer && a.EntityId == transferId.ToString()));
            await permissions.DemandIndependentReviewAsync(1, FinancialPermission.ReviewRefund, "guest", true, "Documented system administrator exception");
            await db.SaveChangesAsync();
            Assert.True(await db.Set<FinancialAuditEvent>().AnyAsync(a => a.IsAdministratorException && a.ApprovedBy == "guest"));
            var grant = await db.Set<FinancialPermissionGrant>().SingleAsync(g => g.UserId == "other");
            await permissions.RevokeAsync(grant.Id, "Remove review access");
        }
        using var revoked = f.Scope("other", "Hotel Admin");
        Assert.False(await revoked.ServiceProvider.GetRequiredService<IFinancialPermissions>().AllowsAsync(1, FinancialPermission.ReviewRefund));
    }

    [Fact]
    public async Task Published_policies_and_item_snapshots_are_retained_and_cannot_be_overwritten()
    {
        using var f = await AccountingFixture.Create(); using var scope = f.Scope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var at = DateTimeOffset.UtcNow.AddDays(-1);
        var policy = ReservationPolicyVersion.Publish(RoomCategory.Normal, 1, ApprovedReservationPolicies.Resolve(RoomCategory.Normal), at, at, "test-approver");
        db.Add(policy); await db.SaveChangesAsync();
        var item = await db.BookingRooms.SingleAsync();
        var snapshot = new ReservationItemSnapshot { ItemId = item.ItemId, PolicyVersionId = policy.Id, Category = RoomCategory.Normal,
            NightlyRate = item.NightlyRate, OriginalArrival = new(2027, 1, 1), OriginalDeparture = new(2027, 1, 3), RulesJson = policy.RulesJson,
            TermsVersion = "terms-1", DisclaimerVersion = "demo-1", AcceptedAtUtc = DateTimeOffset.UtcNow };
        db.Add(snapshot); await db.SaveChangesAsync();
        var preserved = snapshot.RulesJson;
        db.Add(ReservationPolicyVersion.Publish(RoomCategory.Normal, 2, policy.Rules() with { RefundBasisPoints = 8000 }, at.AddHours(1), at, "test-approver")); await db.SaveChangesAsync();
        Assert.Equal(preserved, (await db.Set<ReservationItemSnapshot>().AsNoTracking().SingleAsync()).RulesJson);
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ReservationPolicyVersions SET Version=99 WHERE Id={policy.Id}"), 51301, "append-only");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM ReservationItemSnapshots WHERE Id={snapshot.Id}"), 51301, "append-only");
        snapshot.RulesJson = "{}"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    private sealed class AccountingFixture(TestApplication app, int bookingId, Guid obligationId) : IDisposable
    {
        public int BookingId => bookingId;
        public Guid ObligationId => obligationId;
        public IServiceScope Scope(string user = "guest", string role = "Administrator")
        {
            var scope = app.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            { User = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, user), new(ClaimTypes.Role, role)], "Phase1IsolatedTest")) };
            return scope;
        }
        public static async Task<AccountingFixture> Create()
        {
            var app = new TestApplication(healthChecksUiEnabled: false, sqlConnection: SqlTestDatabase.NewConnection());
            await app.SeedAsync();
            int bookingId; var obligationId = Guid.NewGuid();
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
                var booking = new Booking { HotelId = 1, UserId = "guest", CheckIn = new(2027, 1, 1), CheckOut = new(2027, 1, 3), Guest = 2, Rooms = 1, Totalprice = 200,
                    RoomReservations = [new() { RoomId = 1, NightlyRate = 100 }] };
                db.Add(booking); await db.SaveChangesAsync(); bookingId = booking.Id;
            }
            var f = new AccountingFixture(app, bookingId, obligationId);
            using var admin = f.Scope(); var permissions = admin.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            foreach (var permission in new[] { FinancialPermission.RecordSimulatedPayment, FinancialPermission.ReviewRefund, FinancialPermission.Adjust, FinancialPermission.PublishPolicy, FinancialPermission.ViewReports, FinancialPermission.StaffReservationManagement })
                await permissions.GrantAsync(1, "guest", permission, "Isolated Phase 1 fixture authorization");
            obligationId = await admin.ServiceProvider.GetRequiredService<FinancialPostingService>().PostObligationAsync(1, bookingId, "fixture-obligation", new(100), ObligationKind.Adjustment);
            return new AccountingFixture(app, bookingId, obligationId);
        }
        public void Dispose() => app.Dispose();
    }
}
