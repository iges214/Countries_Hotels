using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Application.Services;

public static class RoomEligibility
{
    public static ReservationPolicyRules? Policy(Room room) =>
        RoomNumbering.CategoryFor(room.Number) is RoomCategory category
        && (!room.IsHoneymoonSuite || RoomNumbering.CanBeHoneymoonSuite(room.Number))
            ? ApprovedReservationPolicies.Resolve(category, room.IsTwinRoom, room.IsHoneymoonSuite) : null;

    public static bool ValidCounts(int guests, int? adults, int? children) =>
        adults is >= 0 and <= 10 && children is >= 0 and <= 10 && guests is >= 1 and <= 10 && adults + children == guests;

    public static string? Validate(IReadOnlyList<Room> rooms, int guests, int? adults, int? children, bool platinumManagement)
    {
        if (!ValidCounts(guests, adults, children))
            return "Declare adults and children (including infants) for every guest.";
        if (rooms.Count > guests)
            return "Each selected room needs at least one guest.";
        foreach (var room in rooms)
        {
            var policy = Policy(room);
            if (policy is null) return "This room classification is unavailable for booking.";
            if (!policy.PublicBooking && !platinumManagement) return "Contact management to reserve Platinum accommodation.";
            if (!policy.ChildrenAllowed && children > 0) return "A reservation with children cannot include VVIP, Honeymoon or Platinum rooms.";
        }
        if (platinumManagement && !rooms.Any(r => r.Category == RoomCategory.Platinum))
            return "Select Platinum accommodation for this management reservation.";
        return null;
    }

    // Assign one guest per selected room, then fill spare capacity in stable room-ID order.
    public static void Assign(ICollection<BookingRoom> items, IReadOnlyList<Room> rooms, int adults, int children)
    {
        var spare = adults + children - rooms.Count;
        foreach (var room in rooms.OrderBy(r => r.Id))
        {
            var extra = Math.Min(spare, room.MaxGuests - 1);
            var count = 1 + extra;
            var item = items.Single(i => i.RoomId == room.Id);
            item.Adults = Math.Min(adults, count);
            item.Children = count - item.Adults;
            adults -= item.Adults.Value;
            spare -= extra;
        }
    }
}
