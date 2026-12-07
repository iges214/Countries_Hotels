using System.Text.Json;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Domain.Finance;

public sealed record ReschedulingLimit(int? FreeChanges)
{
    public bool IsUnlimited => FreeChanges is null;
    public bool Permits(int used) => used >= 0 && (IsUnlimited || used < FreeChanges);
}

public sealed record ReservationPolicyRules(
    int MinimumDepositBasisPoints, int RefundBasisPoints, TimeSpan RefundDeadline,
    TimeSpan ReschedulingDeadline, ReschedulingLimit Rescheduling,
    int? LateCancellationBasisPoints, int? NoShowBasisPoints,
    bool AccountRequired, bool PublicBooking, bool ChildrenAllowed, bool PayLaterAllowed)
{
    public void Validate()
    {
        _ = new Percentage(MinimumDepositBasisPoints); _ = new Percentage(RefundBasisPoints);
        if (LateCancellationBasisPoints is int late) _ = new Percentage(late);
        if (NoShowBasisPoints is int absent) _ = new Percentage(absent);
        if (RefundDeadline < TimeSpan.Zero || ReschedulingDeadline < TimeSpan.Zero || Rescheduling.FreeChanges < 0
            || PayLaterAllowed != (LateCancellationBasisPoints.HasValue && NoShowBasisPoints.HasValue))
            throw new ArgumentException("Invalid reservation policy.");
    }
}

public static class ApprovedReservationPolicies
{
    public static readonly TimeSpan UnpaidHold = TimeSpan.FromHours(2);
    public static readonly TimeSpan FirstReminder = TimeSpan.FromHours(1);
    public static readonly TimeSpan FinalWarning = TimeSpan.FromMinutes(105);
    public static readonly TimeOnly CheckInTime = new(14, 0);
    public static readonly TimeOnly LateArrivalReminder = new(20, 0);
    public static readonly TimeOnly NextDayNoShowTime = new(12, 0);
    public static readonly Money CardVerificationCredit = new(50);
    public const int ChildAgeExclusiveUpperBound = 18;

    // Category wins over designations: Twin is Normal, and Platinum Honeymoon stays Platinum.
    public static ReservationPolicyRules Resolve(RoomCategory category, bool twin = false, bool honeymoon = false)
    {
        if (twin && category != RoomCategory.Normal || honeymoon && category is not (RoomCategory.Vvip or RoomCategory.Platinum))
            throw new ArgumentException("The room designation does not match its category.");
        return category switch
        {
            RoomCategory.Normal => new(5000, 9000, TimeSpan.FromHours(24), TimeSpan.FromHours(48), new(1), null, null, false, true, true, false),
            RoomCategory.Vip => new(5000, 9250, TimeSpan.FromHours(24), TimeSpan.FromHours(36), new(2), null, null, false, true, true, false),
            RoomCategory.Vvip => new(5000, 9500, TimeSpan.FromHours(12), TimeSpan.FromHours(24), new(3), 2000, 4000, true, true, false, true),
            RoomCategory.Platinum => new(5000, 10000, TimeSpan.FromHours(6), TimeSpan.FromHours(12), new(null), 1000, 2500, true, false, false, true),
            _ => throw new ArgumentOutOfRangeException(nameof(category), "Unknown categories have no implicit policy.")
        };
    }
}

public static class PolicyCalculations
{
    public static (Money Retained, Money Waived) PrepaidNoShow(Money accommodationValue, Money allocatedPaid)
    {
        accommodationValue.RequirePositive();
        if (allocatedPaid.Currency != accommodationValue.Currency || allocatedPaid.Amount <= 0 || allocatedPaid.Amount > accommodationValue.Amount)
            throw new ArgumentException("Use the actual prepaid accommodation allocation.");
        return (allocatedPaid, new(accommodationValue.Amount - allocatedPaid.Amount, accommodationValue.Currency));
    }
    public static Money Refund(ReservationPolicyRules policy, Money actuallyPaid, DateTimeOffset submittedAt, DateTimeOffset originalArrival)
    {
        if (actuallyPaid.Amount < 0) throw new ArgumentOutOfRangeException(nameof(actuallyPaid));
        return submittedAt <= originalArrival - policy.RefundDeadline ? new Percentage(policy.RefundBasisPoints).Of(actuallyPaid) : new(0, actuallyPaid.Currency);
    }
    public static Money GuaranteedPenalty(ReservationPolicyRules policy, Money accommodationValue, Money paid, bool noShow)
    {
        accommodationValue.RequirePositive();
        if (!policy.PayLaterAllowed || paid.Currency != accommodationValue.Currency || paid.Amount < 0)
            throw new ArgumentException("This item is not eligible for this guarantee.");
        var rate = noShow ? policy.NoShowBasisPoints : policy.LateCancellationBasisPoints;
        return new(Math.Max(0, new Percentage(rate!.Value).Of(accommodationValue).Amount - paid.Amount));
    }
    public static bool ConsumesDateReschedule(DateOnly oldArrival, DateOnly oldDeparture, DateOnly newArrival, DateOnly newDeparture)
        => oldArrival != newArrival || oldDeparture != newDeparture;
}
