using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.DTO.BookingsDto;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class RoomEligibilityTests
{
    private const string Public = "/api/v1/branches/1/bookings";
    private const string Management = "/api/v1/branches/1/admin/platinum-reservations";
    private static DateOnly Day => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(15);
    private static CreateBookingDto Request(int room, int? adults = 2, int? children = 0) =>
        new(1, Day, Day.AddDays(2), 2, RoomIds: [room], RequestId: Guid.NewGuid(), Adults: adults, Children: children);

    [Theory]
    [InlineData(100, false, 9000, true, true)]
    [InlineData(160, false, 9000, true, true)]
    [InlineData(210, false, 9250, true, true)]
    [InlineData(350, false, 9500, true, false)]
    [InlineData(350, true, 9500, true, false)]
    [InlineData(480, false, 10000, false, false)]
    [InlineData(480, true, 10000, false, false)]
    public void Actual_classification_selects_approved_policy(int number, bool honeymoon, int refund, bool available, bool children)
    {
        var room = TestApplication.SeedRoom(1, 1, number);
        room.IsHoneymoonSuite = honeymoon;
        var policy = Assert.IsType<ReservationPolicyRules>(RoomEligibility.Policy(room));
        Assert.Equal(refund, policy.RefundBasisPoints);
        Assert.Equal(available, policy.PublicBooking);
        Assert.Equal(children, policy.ChildrenAllowed);
    }

    [Theory]
    [InlineData(201, false)]
    [InlineData(100, true)]
    public void Unsupported_classifications_have_no_privileges(int number, bool honeymoon)
    {
        var room = new Room { Number = number, IsHoneymoonSuite = honeymoon };
        Assert.Null(RoomEligibility.Policy(room));
        Assert.NotNull(RoomEligibility.Validate([room], 2, 2, 0, false));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(1, null)]
    [InlineData(-1, 3)]
    [InlineData(1, 2)]
    public async Task Invalid_or_missing_declarations_cannot_create_a_booking(int? adults, int? children)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        using var owner = app.AuthenticatedClient();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Public, Request(1, adults, children))).StatusCode);
        using var scope = app.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Bookings.AnyAsync());
    }

    private static async Task<int> AddRoom(TestApplication app, int number, bool honeymoon = false)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var room = TestApplication.SeedRoom(0, 1, number);
        room.IsHoneymoonSuite = honeymoon; db.Rooms.Add(room);
        await db.SaveChangesAsync();
        return room.Id;
    }

    [Theory]
    [InlineData("/api/hotels/1/bookings", false)]
    [InlineData("/api/v1/hotels/1/bookings", true)]
    [InlineData(Public, true)]
    public async Task Public_routes_reject_Platinum_even_for_an_administrator(string route, bool honeymoon)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var id = await AddRoom(app, 480, honeymoon);
        using var admin = app.AuthenticatedClient("guest", "Administrator");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(route, Request(id))).StatusCode);
    }

    [Theory]
    [InlineData(0, 2, 210)]
    [InlineData(1, 1, 100)]
    [InlineData(2, 0, 350)]
    public async Task Permitted_parties_persist_their_declared_counts(int adults, int children, int number)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var id = number == 100 ? 1 : await AddRoom(app, number);
        using var owner = app.AuthenticatedClient();
        var booking = await (await owner.PostAsJsonAsync(Public, Request(id, adults, children))).ReadSuccessAsync<GetBookingDto>();
        Assert.Equal(adults, booking.Adults);
        Assert.Equal(children, booking.Children);
        Assert.Equal(200m, booking.TotalPrice);
    }

    [Theory]
    [InlineData(350, false, false)]
    [InlineData(350, true, true)]
    [InlineData(480, true, true)]
    public async Task Family_cannot_create_or_modify_into_a_restricted_stay(int number, bool honeymoon, bool mixed)
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var id = await AddRoom(app, number, honeymoon);
        using var owner = app.AuthenticatedClient();
        int[] ids = mixed ? [1, id] : [id];
        var invalid = Request(id, 1, 1) with { RoomIds = ids, Rooms = ids.Length };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Public, invalid)).StatusCode);
        var original = await (await owner.PostAsJsonAsync(Public, Request(1, 1, 1))).ReadSuccessAsync<GetBookingDto>();
        var edit = new UpdateBookingDto(Day, Day.AddDays(3), 2, ids.Length, ids, original.RowVersion, 1, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PutAsJsonAsync($"{Public}/{original.Id}", edit)).StatusCode);
        using var scope = app.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Bookings.Include(b => b.RoomReservations).SingleAsync();
        Assert.Equal(1, Assert.Single(saved.RoomReservations).RoomId);
        Assert.Equal(original.RowVersion, saved.RowVersion);
        Assert.Equal(original.CheckOut, saved.CheckOut);
    }

    [Fact]
    public async Task Search_reports_eligibility_separately_from_physical_availability()
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var suite = await AddRoom(app, 350, true);
        var platinum = await AddRoom(app, 480);
        using var client = app.CreateClient(new() {BaseAddress = new("https://localhost")});
        const string catalogue = "/api/v1/branches/1/rooms";
        var result = await client.GetFromJsonAsync<NoName_Hotel.Common.QuerableXtensions.Paging.PageResult<NoName_Hotel.Application.DTO.Rooms.RoomDto>>(
            catalogue + "?guests=2&adults=1&children=1");
        Assert.True(result!.Data.Single(r=>r.Id==1).EligibleForPublicBooking);
        Assert.False(result.Data.Single(r=>r.Id==suite).EligibleForPublicBooking);
        Assert.False(result.Data.Single(r=>r.Id==platinum).EligibleForPublicBooking);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(catalogue + "?guests=2&adults=2&children=1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Public, Request(1))).StatusCode);
    }

    [Fact]
    public async Task Vvip_cannot_add_children_and_standard_allocations_reconcile_per_room()
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var id = await AddRoom(app, 350);
        using var customer = app.AuthenticatedClient();
        var initial = await (await customer.PostAsJsonAsync(Public, Request(id))).ReadSuccessAsync<GetBookingDto>();
        var edit = new UpdateBookingDto(Day, Day.AddDays(2), 2, 1, [id], initial.RowVersion, 1, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await customer.PutAsJsonAsync($"{Public}/{initial.Id}", edit)).StatusCode);
        using var other = app.AuthenticatedClient("other");
        var family = Request(1, 0, 3) with {Guests=3, Rooms=2, RoomIds=[2,1]};
        var created = await (await other.PostAsJsonAsync(Public, family)).ReadSuccessAsync<GetBookingDto>();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var items = await db.Set<BookingRoom>().Where(b=>b.BookingId==created.Id).OrderBy(b=>b.RoomId).ToListAsync();
        Assert.Equal(new int?[]{2,1}, items.Select(i=>i.Children));
        Assert.All(items, item=>Assert.Equal(0, item.Adults));
        var originalItem = await db.Set<BookingRoom>().SingleAsync(b=>b.BookingId==initial.Id);
        Assert.Equal(2, originalItem.Adults); Assert.Equal(0, originalItem.Children);
    }

    [Fact]
    public async Task Historical_Platinum_remains_visible_and_cancellable_without_an_age_declaration()
    {
        using var app = new TestApplication(); await app.SeedAsync();
        var id = await AddRoom(app, 480);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var historic = new Booking { HotelId=1, UserId="guest", Guest=2, Rooms=1, CheckIn=Day, CheckOut=Day.AddDays(2), Totalprice=200,
            RoomReservations=[new BookingRoom { RoomId=id, NightlyRate=100 }] };
        db.Bookings.Add(historic); await db.SaveChangesAsync();
        using var owner = app.AuthenticatedClient();
        var page = await owner.GetFromJsonAsync<NoName_Hotel.Common.QuerableXtensions.Paging.PageResult<GetBookingDto>>(Public);
        var visible = Assert.Single(page!.Data);
        Assert.Null(visible.Adults); Assert.Null(visible.Children);
        var edit = new UpdateBookingDto(Day, Day.AddDays(3), 2, 1, [id], visible.RowVersion, 2, 0);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PutAsJsonAsync($"{Public}/{historic.Id}", edit)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"{Public}/{historic.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task SQL_Platinum_creation_enforces_branch_grant_ownership_replay_and_inventory()
    {
        using var app = new TestApplication(healthChecksUiEnabled:false, sqlConnection:SqlTestDatabase.NewConnection());
        await app.SeedAsync();
        var id = await AddRoom(app, 480, true);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
        var customer = await db.Users.AsTracking().SingleAsync(u => u.Id == "other");
        customer.EmailConfirmed = true; customer.Email = customer.UserName; customer.NormalizedEmail = customer.Email!.ToUpperInvariant();
        var staff = await db.Users.AsTracking().SingleAsync(u => u.Id == "guest");
        staff.Email = staff.UserName; staff.NormalizedEmail = staff.Email!.ToUpperInvariant();
        db.HotelAdmins.Add(new HotelAdmin {HotelId=1, UserId=staff.Id}); await db.SaveChangesAsync();
        using var manager = app.AuthenticatedClient("guest", "Hotel Admin");
        using var system = app.AuthenticatedClient("other", "Administrator");
        using var owner = app.AuthenticatedClient("other");
        var input = Request(id);
        var request = new { customerEmail = customer.Email, booking = input };
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(Management, request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await system.PostAsJsonAsync(Management, request)).StatusCode);
        var grant = new {staffEmail=staff.Email, reason="Assigned Platinum reservation duty"};
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/v1/branches/1/admin/platinum-grants", grant)).StatusCode);
        var granted = await system.PostAsJsonAsync("/api/v1/branches/1/admin/platinum-grants", grant);
        Assert.True(granted.StatusCode == HttpStatusCode.NoContent, await granted.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/v1/branches/2/admin/platinum-reservations",
            new {customerEmail=customer.Email, booking=input with {HotelId=2}})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(Management,
            new {customerEmail=customer.Email, booking=input with {Adults=1, Children=1}})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(Management,
            new {customerEmail="missing@example.test", booking=input})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(Management,
            new {customerEmail=customer.Email, booking=input with {ExpectedTotal=1m}})).StatusCode);
        var replies = await Task.WhenAll(manager.PostAsJsonAsync(Management, request), manager.PostAsJsonAsync(Management, request), owner.PostAsJsonAsync(Public, input));
        var created = await replies[0].ReadSuccessAsync<GetBookingDto>();
        Assert.Equal(created.Id, (await replies[1].ReadSuccessAsync<GetBookingDto>()).Id);
        Assert.Equal(HttpStatusCode.Conflict, replies[2].StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(Management, new {customerEmail=staff.Email, booking=input})).StatusCode);
        var saved = await db.Bookings.Include(b=>b.RoomReservations).SingleAsync();
        Assert.Equal(customer.Id, saved.UserId); Assert.NotEqual(input.RequestId, saved.ClientRequestId);
        Assert.Equal(2, Assert.Single(saved.RoomReservations).Adults);
        Assert.Equal(0, Assert.Single(saved.RoomReservations).Children);
        var audit = await db.Set<FinancialAuditEvent>().SingleAsync(a=>a.EntityType=="PlatinumReservation");
        Assert.Equal(staff.Id, audit.ActorId); Assert.Equal(created.Id.ToString(), audit.EntityId);
        var edit = new UpdateBookingDto(Day, Day.AddDays(3), 2, 2, [1,id], created.RowVersion, 2, 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"{Management}/{created.Id}", edit)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"{Management}/{created.Id}", edit with { Adults=1, Children=1 })).StatusCode);
        var changed = await (await manager.PutAsJsonAsync($"{Management}/{created.Id}", edit)).ReadSuccessAsync<GetBookingDto>();
        Assert.Equal(600m, changed.TotalPrice);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"{Management}/{created.Id}", edit)).StatusCode);
        Assert.Equal(staff.Id, (await db.Set<FinancialAuditEvent>().SingleAsync(a=>a.EntityType=="PlatinumReservationChange")).ActorId);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"{Public}/{created.Id}/cancel", null)).StatusCode);
    }
}
