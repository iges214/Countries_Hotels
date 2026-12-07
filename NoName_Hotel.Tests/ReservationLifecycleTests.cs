using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Common.Enum;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class ReservationLifecycleTests
{
    internal const string LifecycleError = "Payment-enabled reservations require a defined lifecycle.";

    internal static Booking Booking(bool guest = false, Guid? checkout = null) => new()
    {
        HotelId = 1, UserId = guest ? null : "guest", GuestCheckoutId = checkout,
        Workflow = ReservationWorkflow.PaymentEnabled, Lifecycle = ReservationLifecycle.Reserved,
        CheckIn = new(2027, 1, 1), CheckOut = new(2027, 1, 3), Guest = 2, Rooms = 1, Totalprice = 200
    };

    internal static async Task<Guid> GuestAsync(NoName_hotel_DbContext db)
    {
        var challenge = new GuestEmailChallenge { Email = "isolated@example.test", ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1) };
        var grant = new GuestVerificationGrant { ChallengeId = challenge.Id, SecretHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), ExpiresAtUtc = challenge.ExpiresAtUtc };
        var checkout = new GuestCheckoutRequest { VerificationGrantId = grant.Id, ClientRequestId = Guid.NewGuid(), RequestHash = new string('A', 64), CreatedAtUtc = DateTimeOffset.UtcNow };
        db.AddRange(challenge, grant, checkout);
        await db.SaveChangesAsync();
        return checkout.Id;
    }

    public static IEnumerable<object[]> SupportedStates() =>
        from guest in new[] { false, true }
        from lifecycle in Enum.GetValues<ReservationLifecycle>()
        select new object[] { guest, lifecycle };

    [Theory]
    [MemberData(nameof(SupportedStates))]
    public async Task Guard_accepts_every_supported_lifecycle_and_preserves_original_hold(bool guest, ReservationLifecycle lifecycle)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var booking = Booking(guest, guest ? await GuestAsync(db) : null);
        var start = DateTimeOffset.UtcNow;
        booking.StartUnpaidHold(start); booking.Lifecycle = lifecycle;
        db.Add(booking); await db.SaveChangesAsync();
        booking.UpdateAt = DateTime.UtcNow;
        await db.SaveChangesAsync(); // Relevant updates must retain the same valid lifecycle and hold.
        db.ChangeTracker.Clear();
        var stored = await db.Bookings.SingleAsync(b => b.Id == booking.Id);
        Assert.Equal(lifecycle, stored.Lifecycle); Assert.Equal(booking.UserId, stored.UserId);
        Assert.Equal(booking.GuestCheckoutId, stored.GuestCheckoutId);
        Assert.Equal(start, stored.HoldStartedAtUtc); Assert.Equal(start.AddHours(2), stored.HoldExpiresAtUtc);
    }

    [Theory]
    [InlineData(false, false, null)] [InlineData(true, false, null)]
    [InlineData(false, true, null)] [InlineData(true, true, null)]
    [InlineData(false, false, 0)] [InlineData(true, false, 0)]
    [InlineData(false, true, 0)] [InlineData(true, true, 0)]
    [InlineData(false, false, 99)] [InlineData(true, false, 99)]
    [InlineData(false, true, 99)] [InlineData(true, true, 99)]
    public async Task Guard_rejects_invalid_lifecycle_on_creation_and_update_without_defaulting(bool guest, bool update, int? invalid)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var booking = Booking(guest, guest ? await GuestAsync(db) : null);
        db.Add(booking);
        if (update) await db.SaveChangesAsync();
        booking.Lifecycle = (ReservationLifecycle?)invalid;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal(LifecycleError, error.Message);
        Assert.Equal((ReservationLifecycle?)invalid, booking.Lifecycle);
        db.ChangeTracker.Clear();
        if (update) Assert.Equal(ReservationLifecycle.Reserved, (await db.Bookings.SingleAsync()).Lifecycle);
        else Assert.Empty(await db.Bookings.ToListAsync());
    }

    [Fact]
    public async Task Legacy_null_lifecycle_and_existing_inventory_rules_remain_supported()
    {
        using var app = new TestApplication(); await app.SeedAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var booking = Booking(); booking.Workflow = ReservationWorkflow.Legacy; booking.Lifecycle = null;
        db.Add(booking); await db.SaveChangesAsync();
        Assert.Null((await db.Bookings.SingleAsync()).Lifecycle);
        var now = DateTimeOffset.UtcNow;
        Assert.True(ReservationStanding.BlocksInventory(booking, now.AddYears(10)));
        booking.Status = BookingStatus.Cancelled; Assert.False(ReservationStanding.BlocksInventory(booking, now));
        booking.Status = BookingStatus.Confirmed; booking.ActualCheckOutAt = now.UtcDateTime;
        Assert.False(ReservationStanding.BlocksInventory(booking, now));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Guard_still_rejects_invalid_ownership_and_hold_duration(bool guest)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var booking = Booking(guest, guest ? await GuestAsync(db) : null);
        booking.UserId = guest ? "guest" : null; db.Add(booking);
        var ownerError = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal("A reservation must retain valid legacy or account-or-guest ownership.", ownerError.Message);
        db.ChangeTracker.Clear();
        booking = Booking(guest, booking.GuestCheckoutId); booking.StartUnpaidHold(DateTimeOffset.UtcNow); db.Add(booking);
        db.Entry(booking).Property(b => b.HoldExpiresAtUtc).CurrentValue = booking.HoldStartedAtUtc!.Value.AddHours(3);
        var holdError = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal("The original unpaid hold must last exactly two hours.", holdError.Message);
        db.ChangeTracker.Clear(); Assert.Empty(await db.Bookings.ToListAsync());
    }

    [Theory]
    [InlineData(ReservationLifecycle.AwaitingPayment, true)]
    [InlineData(ReservationLifecycle.Reserved, true)]
    [InlineData(ReservationLifecycle.Cancelled, false)]
    [InlineData(ReservationLifecycle.Expired, false)]
    [InlineData(ReservationLifecycle.NoShow, false)]
    public void Inventory_evaluates_every_supported_state_and_exact_hold_boundary(ReservationLifecycle lifecycle, bool blocks)
    {
        var now = DateTimeOffset.UtcNow; var booking = Booking(); booking.StartUnpaidHold(now); booking.Lifecycle = lifecycle;
        Assert.Equal(blocks, ReservationStanding.BlocksInventory(booking, now));
        Assert.Equal(lifecycle == ReservationLifecycle.Reserved, ReservationStanding.BlocksInventory(booking, now.AddHours(2)));
        booking.Lifecycle = ReservationLifecycle.Reserved; booking.ActualCheckInAt = now.UtcDateTime;
        Assert.True(ReservationStanding.BlocksInventory(booking, now.AddDays(1)));
        booking.ActualCheckOutAt = now.AddDays(2).UtcDateTime; Assert.False(ReservationStanding.BlocksInventory(booking, now.AddDays(3)));
    }

    [Theory]
    [InlineData(null)] [InlineData(0)] [InlineData(99)]
    public void Invalid_inventory_lifecycle_is_rejected_even_when_other_fields_would_short_circuit(int? invalid)
    {
        var booking = Booking(); booking.Lifecycle = (ReservationLifecycle?)invalid;
        void Reject() => Assert.Equal(LifecycleError, Assert.Throws<InvalidOperationException>(() => ReservationStanding.BlocksInventory(booking, DateTimeOffset.UtcNow)).Message);
        Reject(); booking.ActualCheckInAt = DateTime.UtcNow; Reject();
        booking.ActualCheckOutAt = DateTime.UtcNow; Reject(); booking.Status = BookingStatus.Cancelled; Reject();
    }

    [Fact]
    public void Lifecycle_transitions_keep_the_existing_allowed_graph_and_reject_undefined_values()
    {
        foreach (var current in Enum.GetValues<ReservationLifecycle>())
        foreach (var next in Enum.GetValues<ReservationLifecycle>())
        {
            var allowed = current == ReservationLifecycle.AwaitingPayment && next is ReservationLifecycle.Reserved or ReservationLifecycle.Cancelled or ReservationLifecycle.Expired
                || current == ReservationLifecycle.Reserved && next is ReservationLifecycle.Cancelled or ReservationLifecycle.NoShow;
            if (allowed) ReservationStanding.RequireTransition(current, next);
            else Assert.Equal("Invalid reservation lifecycle transition.", Assert.Throws<InvalidOperationException>(() => ReservationStanding.RequireTransition(current, next)).Message);
        }
        Assert.Equal(LifecycleError, Assert.Throws<InvalidOperationException>(() => ReservationStanding.RequireTransition((ReservationLifecycle)99, ReservationLifecycle.Reserved)).Message);
        Assert.Equal(LifecycleError, Assert.Throws<InvalidOperationException>(() => ReservationStanding.RequireTransition(ReservationLifecycle.Reserved, (ReservationLifecycle)0)).Message);
    }
}
