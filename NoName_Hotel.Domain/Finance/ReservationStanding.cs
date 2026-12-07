using NoName_Hotel.Common.Enum;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Domain.Finance;

public enum ReservationWorkflow { Legacy = 0, PaymentEnabled = 1 }
public enum ReservationLifecycle { AwaitingPayment = 1, Reserved = 2, Cancelled = 3, Expired = 4, NoShow = 5 }
public enum FinancialStanding { LegacyUnassessed = 0, Unpaid = 1, PartiallyPaid = 2, Settled = 3 }
public enum GuaranteeStatus { None = 0, Verified = 1, ReplacementRequired = 2, Revoked = 3 }
public enum CustomerReservationState { PendingPayment, PartiallyConfirmed, Confirmed, Guaranteed, CheckedIn, CheckedOut, Cancelled, Expired, NoShow }

public readonly record struct ItemStanding(Guid ItemId, RoomCategory Category, decimal AccommodationDue, decimal Paid, bool EligibleGuarantee, ReservationPolicyRules AcceptedPolicy)
{
    public bool IsSettled => Paid >= AccommodationDue;
    public bool HasDeposit => Paid >= new Percentage(AcceptedPolicy.MinimumDepositBasisPoints).Of(new(AccommodationDue)).Amount;
}

public static class ReservationStanding
{
    public static FinancialStanding Derive(ReservationWorkflow workflow, IEnumerable<ItemStanding> items)
    {
        if (workflow == ReservationWorkflow.Legacy) return FinancialStanding.LegacyUnassessed;
        var rows = ValidItems(items);
        return rows.All(i => i.IsSettled) ? FinancialStanding.Settled : rows.Any(i => i.Paid > 0) ? FinancialStanding.PartiallyPaid : FinancialStanding.Unpaid;
    }
    public static CustomerReservationState Evaluate(IEnumerable<ItemStanding> items)
    {
        var rows = ValidItems(items);
        if (rows.All(i => i.IsSettled)) return CustomerReservationState.Confirmed;
        if (rows.All(i => i.HasDeposit)) return CustomerReservationState.PartiallyConfirmed;
        return rows.All(i => i.HasDeposit || i.EligibleGuarantee && i.Category is RoomCategory.Vvip or RoomCategory.Platinum && i.AcceptedPolicy.PayLaterAllowed)
            ? CustomerReservationState.Guaranteed : CustomerReservationState.PendingPayment;
    }
    private static ItemStanding[] ValidItems(IEnumerable<ItemStanding> items)
    {
        var rows = items.ToArray();
        if (rows.Length == 0 || rows.Select(i => i.ItemId).Distinct().Count() != rows.Length || rows.Any(i => i.ItemId == Guid.Empty || i.AccommodationDue <= 0 || i.Paid < 0))
            throw new ArgumentException("Standing requires valid item obligations and allocated payments.");
        return rows;
    }
    public static bool BlocksInventory(Booking booking, DateTimeOffset now)
    {
        if (booking.Workflow == ReservationWorkflow.PaymentEnabled) RequireLifecycle(booking.Lifecycle);
        if (booking.Status == BookingStatus.Cancelled || booking.ActualCheckOutAt.HasValue) return false;
        if (booking.Workflow == ReservationWorkflow.Legacy) return true;
        if (booking.ActualCheckInAt.HasValue) return true;
        return booking.Lifecycle switch
        {
            ReservationLifecycle.Reserved => true,
            ReservationLifecycle.AwaitingPayment => booking.HoldExpiresAtUtc is not null && now < booking.HoldExpiresAtUtc,
            ReservationLifecycle.Cancelled or ReservationLifecycle.Expired or ReservationLifecycle.NoShow => false,
            _ => throw new InvalidOperationException("Payment-enabled reservations require a defined lifecycle.")
        };
    }
    public static bool CanCheckIn(ReservationWorkflow workflow, IEnumerable<ItemStanding> items) =>
        workflow == ReservationWorkflow.Legacy || Derive(workflow, items) == FinancialStanding.Settled;
    public static bool CanCheckOut(ReservationWorkflow workflow, Money totalFolioDue) => workflow == ReservationWorkflow.Legacy || totalFolioDue.Amount <= 0;
    public static ReservationLifecycle RequireLifecycle(ReservationLifecycle? lifecycle) =>
        lifecycle is { } value && Enum.IsDefined(value) ? value
            : throw new InvalidOperationException("Payment-enabled reservations require a defined lifecycle.");
    public static void RequireTransition(ReservationLifecycle current, ReservationLifecycle next)
    {
        RequireLifecycle(current);
        RequireLifecycle(next);
        if (!(current == ReservationLifecycle.AwaitingPayment && next is ReservationLifecycle.Reserved or ReservationLifecycle.Cancelled or ReservationLifecycle.Expired
            || current == ReservationLifecycle.Reserved && next is ReservationLifecycle.Cancelled or ReservationLifecycle.NoShow))
            throw new InvalidOperationException("Invalid reservation lifecycle transition.");
    }
}
