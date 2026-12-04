using NoName_Hotel.Common.Enum;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Domain.Entities.Models
{
    public class Booking
    {
        public int Id { get; set; }

        public Hotel? Hotel { get; set; }
        public required int HotelId { get; set; }

        public ApplicationUser? User { get; set; }
        public required string? UserId { get; set; }
        // Existing routes deliberately create Legacy bookings until the coordinated checkout phase.
        public ReservationWorkflow Workflow { get; set; } = ReservationWorkflow.Legacy;
        public ReservationLifecycle? Lifecycle { get; set; }
        public Guid? GuestCheckoutId { get; set; }
        public DateTimeOffset? HoldStartedAtUtc { get; private set; }
        public DateTimeOffset? HoldExpiresAtUtc { get; private set; }
        public void StartUnpaidHold(DateTimeOffset start)
        {
            if (Workflow != ReservationWorkflow.PaymentEnabled || HoldStartedAtUtc.HasValue)
                throw new InvalidOperationException("Only a new payment reservation can start a hold, once.");
            HoldStartedAtUtc = start; HoldExpiresAtUtc = start + ApprovedReservationPolicies.UnpaidHold;
            Lifecycle = ReservationLifecycle.AwaitingPayment;
        }

        public DateOnly CheckIn { get; set; }
        public DateOnly CheckOut { get; set; }
        public DateTime? ActualCheckInAt { get; set; }
        public DateTime? ActualCheckOutAt { get; set; }

        public int Guest { get; set; }
        public int Rooms { get; set; } = 1;
        public ICollection<BookingRoom> RoomReservations { get; set; } = [];

        public byte[] RowVersion { get; set; } = [];
        public Guid? ClientRequestId { get; set; }
        public string? CreateRequestHash { get; set; }

        public decimal Totalprice { get; set; }

        public DateTime CreateAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdateAt { get; set; }

        public BookingStatus Status { get; set; } = BookingStatus.Pending;



    }
}
