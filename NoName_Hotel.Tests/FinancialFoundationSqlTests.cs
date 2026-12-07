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
        try
        {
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
            Assert.Equal(0, await db.Set<Payment>().CountAsync());
            Assert.Equal(0, await db.Set<BookingContact>().CountAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            db.Update(bookings[0]); await db.SaveChangesAsync(); // EF Update flags unchanged properties too.
            bookings[0].Workflow = ReservationWorkflow.PaymentEnabled;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Financial_permissions_require_explicit_grants_branch_access_and_revocation()
    {
        using var f = await BookingFixture.Create();
        using (var staff = f.Scope("other", "Hotel Admin"))
        {
            var permissions = staff.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            Assert.False(await permissions.AllowsAsync(1, FinancialPermission.StaffReservationManagement));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => permissions.GrantAsync(1, "other", FinancialPermission.StaffReservationManagement, "unauthorized"));
        }
        using (var system = f.Scope())
            await system.ServiceProvider.GetRequiredService<IFinancialPermissions>().GrantAsync(1, "other", FinancialPermission.StaffReservationManagement, "Independent reviewer");
        using (var staff = f.Scope("other", "Hotel Admin"))
        {
            var permissions = staff.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            Assert.False(await permissions.AllowsAsync(1, FinancialPermission.StaffReservationManagement)); // Role + grant do not replace assignment.
            var db = staff.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>(); db.Add(new HotelAdmin { HotelId = 1, UserId = "other" }); await db.SaveChangesAsync();
            Assert.True(await permissions.AllowsAsync(1, FinancialPermission.StaffReservationManagement));
            Assert.False(await permissions.AllowsAsync(2, FinancialPermission.StaffReservationManagement));
        }
        using (var system = f.Scope())
        {
            var db = system.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            var permissions = system.ServiceProvider.GetRequiredService<IFinancialPermissions>();
            var grant = await db.Set<FinancialPermissionGrant>().SingleAsync(g => g.UserId == "other");
            await permissions.RevokeAsync(grant.Id, "Remove review access");
        }
        using var revoked = f.Scope("other", "Hotel Admin");
        Assert.False(await revoked.ServiceProvider.GetRequiredService<IFinancialPermissions>().AllowsAsync(1, FinancialPermission.StaffReservationManagement));
    }

    private sealed class BookingFixture(TestApplication app, int bookingId) : IDisposable
    {
        public int BookingId => bookingId;
        public IServiceScope Scope(string user = "guest", string role = "Administrator")
        {
            var scope = app.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            { User = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, user), new(ClaimTypes.Role, role)], "Phase1IsolatedTest")) };
            return scope;
        }
        public static async Task<BookingFixture> Create()
        {
            var app = new TestApplication(healthChecksUiEnabled: false, sqlConnection: SqlTestDatabase.NewConnection());
            await app.SeedAsync();
            int bookingId;
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
                var booking = new Booking { HotelId = 1, UserId = "guest", CheckIn = new(2027, 1, 1), CheckOut = new(2027, 1, 3), Guest = 2, Rooms = 1, Totalprice = 200,
                    RoomReservations = [new() { RoomId = 1, NightlyRate = 100 }] };
                db.Add(booking); await db.SaveChangesAsync(); bookingId = booking.Id;
            }
            return new BookingFixture(app, bookingId);
        }
        public void Dispose()
        {
            try
            {
                using var scope = app.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
                SqlTestDatabase.ValidateIssuedConnection(db.Database.GetConnectionString()!);
                db.Database.EnsureDeleted();
            }
            finally { app.Dispose(); }
        }
    }
}
