using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class ReservationLifecycleSqlTests
{
    private const string Foundation = "20261204224439_FinancialFoundation";
    private const string Correction = "20261207095034_RequirePaymentReservationLifecycle";

    // These fixtures always own a newly issued, local-only database and delete only that database.
    private sealed class Fixture(NoName_hotel_DbContext db) : IAsyncDisposable
    {
        public NoName_hotel_DbContext Db => db;
        public static async Task<Fixture> Create(string? migration = null)
        {
            var db = new NoName_hotel_DbContext(new DbContextOptionsBuilder<NoName_hotel_DbContext>()
                .UseSqlServer(SqlTestDatabase.NewConnection()).Options);
            var fixture = new Fixture(db);
            try
            {
                await db.Database.MigrateAsync(migration);
                db.Users.Add(new ApplicationUser { Id = "guest", UserName = "isolated@example.test" });
                db.Hotels.Add(new Hotel { Name = "Phase 1A isolated", Address = "Test only", CountryId = 1, TotalRooms = 2, PerNightRate = 100 });
                await db.SaveChangesAsync();
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync()
        {
            try { await db.Database.EnsureDeletedAsync(); }
            finally { await db.DisposeAsync(); }
        }
    }

    private static async Task<int> InsertAsync(NoName_hotel_DbContext db, bool guest, int? lifecycle, bool hold = false, bool legacy = false)
    {
        var checkout = guest ? (Guid?)await ReservationLifecycleTests.GuestAsync(db) : null;
        var user = guest ? null : "guest";
        var workflow = legacy ? 0 : 1;
        DateTimeOffset? start = hold ? DateTimeOffset.Parse("2026-12-07T12:00:00Z") : null;
        var expires = start?.AddHours(2);
        // Explicit raw DML bypasses the persistence guard. Every other column is valid.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Bookings (HotelId,UserId,CheckIn,CheckOut,Guest,Rooms,Totalprice,CreateAt,UpdateAt,Status,Workflow,Lifecycle,GuestCheckoutId,HoldStartedAtUtc,HoldExpiresAtUtc)
            VALUES (1,{user},'2027-01-01','2027-01-03',2,1,200,SYSUTCDATETIME(),SYSUTCDATETIME(),N'Pending',{workflow},{lifecycle},{checkout},{start},{expires})
            """);
        return await db.Bookings.MaxAsync(b => b.Id);
    }

    private static async Task RejectLifecycleAsync(Func<Task> action, bool nullLifecycle)
    {
        var error = await Assert.ThrowsAsync<SqlException>(action);
        Assert.Equal(547, error.Number);
        // Undefined values can hit either of the two lifecycle constraints, depending on SQL's check order.
        Assert.True(error.Message.Contains("CK_Bookings_WorkflowOwner", StringComparison.Ordinal)
            || !nullLifecycle && error.Message.Contains("CK_Bookings_Lifecycle", StringComparison.Ordinal), error.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task SQL_accepts_supported_states_and_rejects_null_inserts_and_invalid_updates_at_the_lifecycle_constraint(bool guest)
    {
        await using var f = await Fixture.Create(); var db = f.Db;
        foreach (var state in Enum.GetValues<ReservationLifecycle>())
        {
            var id = await InsertAsync(db, guest, (int)state, hold: true);
            Assert.Equal(state, (await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Lifecycle);
            if (state != ReservationLifecycle.AwaitingPayment) await InsertAsync(db, guest, (int)state);
        }
        // The same otherwise-valid account/guest insert succeeds with Reserved, fails only when lifecycle is null.
        var count = await db.Bookings.CountAsync();
        await RejectLifecycleAsync(async () => { await InsertAsync(db, guest, null); }, nullLifecycle: true);
        Assert.Equal(count, await db.Bookings.CountAsync());
        var validId = await InsertAsync(db, guest, (int)ReservationLifecycle.Reserved);
        var version = (await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == validId)).RowVersion;
        foreach (var invalid in new int?[] { null, 0, 99 })
        {
            await RejectLifecycleAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET Lifecycle={invalid} WHERE Id={validId}"), invalid is null);
            var unchanged = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == validId);
            Assert.Equal(ReservationLifecycle.Reserved, unchanged.Lifecycle); Assert.Equal(version, unchanged.RowVersion);
        }
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET Lifecycle={(int)ReservationLifecycle.Cancelled} WHERE Id={validId}"));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task SQL_retains_ownership_workflow_and_hold_guards(bool guest)
    {
        await using var f = await Fixture.Create(); var db = f.Db;
        var id = await InsertAsync(db, guest, (int)ReservationLifecycle.Reserved);
        var invalidUser = guest ? "guest" : null;
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET UserId={invalidUser} WHERE Id={id}"), 547, "CK_Bookings_WorkflowOwner");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET Workflow=0 WHERE Id={id}"), 547, "CK_Bookings_WorkflowOwner");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET Lifecycle=1 WHERE Id={id}"), 547, "CK_Bookings_Hold");
        var heldId = await InsertAsync(db, guest, (int)ReservationLifecycle.AwaitingPayment, hold: true);
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET HoldExpiresAtUtc=HoldStartedAtUtc WHERE Id={heldId}"), 547, "CK_Bookings_Hold");
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET HoldExpiresAtUtc=NULL WHERE Id={heldId}"), 547, "CK_Bookings_Hold");
        Assert.Equal(ReservationLifecycle.AwaitingPayment, (await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == heldId)).Lifecycle);
        var legacyId = await InsertAsync(db, false, null, legacy: true);
        await SqlTestDatabase.RejectedAsync(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Bookings SET Lifecycle=2 WHERE Id={legacyId}"), 547, "CK_Bookings_WorkflowOwner");
        Assert.Null((await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == legacyId)).Lifecycle);
    }

    private static async Task<string> Fingerprint(NoName_hotel_DbContext db) =>
        (await db.Database.SqlQueryRaw<string>("SELECT (SELECT * FROM Bookings ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES) AS Value").ToListAsync()).Single();

    [Fact]
    public async Task Migration_preserves_legacy_and_all_supported_account_and_guest_states_without_rewriting_data()
    {
        await using var f = await Fixture.Create(Foundation); var db = f.Db;
        await InsertAsync(db, false, null, legacy: true);
        foreach (var guest in new[] { false, true })
        foreach (var state in Enum.GetValues<ReservationLifecycle>()) await InsertAsync(db, guest, (int)state, hold: true);
        var before = await Fingerprint(db);
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(Correction, Assert.Single(await db.Database.GetPendingMigrationsAsync()));
        await db.Database.MigrateAsync();
        Assert.Equal(before, await Fingerprint(db));
        Assert.Equal(18, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var trusted = (await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sys.check_constraints WHERE name='CK_Bookings_WorkflowOwner' AND is_disabled=0 AND is_not_trusted=0").ToListAsync()).Single();
        Assert.Equal(1, trusted);
        await RejectLifecycleAsync(async () => { await InsertAsync(db, false, null); }, true);
    }

    [Theory]
    [InlineData(false, null)] [InlineData(true, null)]
    [InlineData(false, 99)] [InlineData(true, 99)]
    public async Task Migration_refuses_invalid_existing_lifecycle_with_explicit_diagnostic_and_no_changes(bool guest, int? invalid)
    {
        await using var f = await Fixture.Create(Foundation); var db = f.Db;
        // Null is accepted by the original CHECK's UNKNOWN result. Undefined values need an explicitly
        // untrusted old-schema fixture, representing imported/corrupt data; never disable checks in the corrected schema.
        if (invalid.HasValue) await db.Database.ExecuteSqlRawAsync("ALTER TABLE Bookings NOCHECK CONSTRAINT CK_Bookings_WorkflowOwner, CK_Bookings_Lifecycle");
        await InsertAsync(db, guest, invalid);
        var before = await Fingerprint(db);
        var constraintsBefore = (await db.Database.SqlQueryRaw<string>("SELECT (SELECT name,definition,is_disabled,is_not_trusted FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('Bookings') ORDER BY name FOR JSON PATH) AS Value").ToListAsync()).Single();
        await SqlTestDatabase.RejectedAsync(() => db.Database.MigrateAsync(), 51303, "Explicit remediation is required");
        Assert.Equal(before, await Fingerprint(db));
        Assert.Equal(17, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.DoesNotContain(Correction, await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal(constraintsBefore, (await db.Database.SqlQueryRaw<string>("SELECT (SELECT name,definition,is_disabled,is_not_trusted FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('Bookings') ORDER BY name FOR JSON PATH) AS Value").ToListAsync()).Single());
    }
}
