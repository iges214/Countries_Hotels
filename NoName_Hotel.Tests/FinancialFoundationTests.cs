using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Common.Enum;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Finance;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class FinancialFoundationTests
{
    [Theory]
    [InlineData(RoomCategory.Normal, false, false, 9000, 24, 48, 1, false)]
    [InlineData(RoomCategory.Normal, true, false, 9000, 24, 48, 1, false)]
    [InlineData(RoomCategory.Vip, false, false, 9250, 24, 36, 2, false)]
    [InlineData(RoomCategory.Vvip, false, false, 9500, 12, 24, 3, true)]
    [InlineData(RoomCategory.Vvip, false, true, 9500, 12, 24, 3, true)]
    [InlineData(RoomCategory.Platinum, false, false, 10000, 6, 12, null, true)]
    [InlineData(RoomCategory.Platinum, false, true, 10000, 6, 12, null, true)]
    public void Approved_categories_and_designations_resolve_exact_rules(RoomCategory category, bool twin, bool honeymoon,
        int refund, int deadline, int rescheduleHours, int? allowance, bool premium)
    {
        var p = ApprovedReservationPolicies.Resolve(category, twin, honeymoon);
        Assert.Equal(5000, p.MinimumDepositBasisPoints); Assert.Equal(refund, p.RefundBasisPoints);
        Assert.Equal(TimeSpan.FromHours(deadline), p.RefundDeadline); Assert.Equal(TimeSpan.FromHours(rescheduleHours), p.ReschedulingDeadline);
        Assert.Equal(allowance, p.Rescheduling.FreeChanges); Assert.Equal(allowance is null, p.Rescheduling.IsUnlimited);
        Assert.Equal(premium, p.AccountRequired); Assert.Equal(premium, p.PayLaterAllowed); Assert.Equal(!premium, p.ChildrenAllowed);
        Assert.Equal(category != RoomCategory.Platinum, p.PublicBooking);
        Assert.Equal(category == RoomCategory.Vvip ? 2000 : category == RoomCategory.Platinum ? 1000 : null, p.LateCancellationBasisPoints);
        Assert.Equal(category == RoomCategory.Vvip ? 4000 : category == RoomCategory.Platinum ? 2500 : null, p.NoShowBasisPoints);
        Assert.Equal(18, ApprovedReservationPolicies.ChildAgeExclusiveUpperBound);
        Assert.Equal(50m, ApprovedReservationPolicies.CardVerificationCredit.Amount);
    }
    [Fact]
    public void Unknown_categories_and_invalid_designations_fail_closed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ApprovedReservationPolicies.Resolve((RoomCategory)99));
        Assert.Throws<ArgumentException>(() => ApprovedReservationPolicies.Resolve(RoomCategory.Vip, honeymoon: true));
        Assert.Throws<ArgumentException>(() => ApprovedReservationPolicies.Resolve(RoomCategory.Vvip, twin: true));
    }
    [Theory]
    [InlineData("1.005", "1.01", 101)]
    [InlineData("-1.005", "-1.01", -101)]
    [InlineData("50", "50", 5000)]
    [InlineData("9999999999999999.99", "9999999999999999.99", 999999999999999999)]
    public void Money_rounds_away_from_zero_and_roundtrips_kobo(string input, string expected, long units)
    {
        var money = new Money(decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), money.Amount);
        Assert.Equal(units, money.MinorUnits); Assert.Equal(money, Money.FromMinorUnits(units));
    }
    [Fact]
    public void Invalid_financial_amounts_and_implicit_conversion_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new Money(1, "USD"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(0).RequirePositive());
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(-1).RequirePositive());
        Assert.Throws<ArgumentException>(() => Money.RequireExactPositive(1.001m, "NGN"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(Money.Maximum + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Percentage(10001));
    }
    [Fact]
    public void Largest_remainder_is_stable_and_reconciles_every_kobo()
    {
        var keys = new[] { Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003") };
        var weights = keys.Reverse().ToDictionary(k => k, _ => 1m);
        var parts = new Money(100).Distribute(weights);
        Assert.Equal(33.34m, parts[keys[0]].Amount); Assert.Equal(33.33m, parts[keys[1]].Amount);
        Assert.Equal(10000, parts.Values.Sum(v => v.MinorUnits));
        for (var kobo = 1; kobo < 101; kobo++)
            Assert.Equal(kobo, Money.FromMinorUnits(kobo).Distribute(weights).Values.Sum(v => v.MinorUnits));
        Assert.Throws<ArgumentException>(() => new Money(1).Distribute(new Dictionary<Guid, decimal> { [keys[0]] = -1 }));
    }
    [Fact]
    public void Refund_uses_submission_time_paid_allocation_and_accepted_policy()
    {
        var arrival = DateTimeOffset.Parse("2027-01-10T14:00:00+01:00");
        var policy = ApprovedReservationPolicies.Resolve(RoomCategory.Vip);
        Assert.Equal(46.25m, PolicyCalculations.Refund(policy, new(50), arrival.AddHours(-24), arrival).Amount);
        Assert.Equal(0, PolicyCalculations.Refund(policy, new(50), arrival.AddHours(-24).AddTicks(1), arrival).Amount);
        Assert.Equal(350, PolicyCalculations.GuaranteedPenalty(ApprovedReservationPolicies.Resolve(RoomCategory.Vvip), new(1000), new(50), noShow: true).Amount);
        Assert.Throws<ArgumentException>(() => PolicyCalculations.GuaranteedPenalty(policy, new(1000), new(0), true));
    }
    [Fact]
    public void Published_versions_serialize_snapshot_rules_without_retroactive_change()
    {
        var at = DateTimeOffset.Parse("2026-12-04T00:00:00Z");
        var original = ApprovedReservationPolicies.Resolve(RoomCategory.Vip);
        var v1 = ReservationPolicyVersion.Publish(RoomCategory.Vip, 1, original, at, at, "reviewer");
        var accepted = v1.RulesJson;
        var v2 = ReservationPolicyVersion.Publish(RoomCategory.Vip, 2, original with { RefundBasisPoints = 9000 }, at.AddDays(1), at, "reviewer");
        Assert.NotEqual(accepted, v2.RulesJson); Assert.Equal(9250, JsonSerializer.Deserialize<ReservationPolicyRules>(accepted)!.RefundBasisPoints);
        Assert.Equal(original, v1.Rules());
        Assert.Throws<ArgumentException>(() => ReservationPolicyVersion.Publish(RoomCategory.Vip, 3, original, at.AddTicks(-1), at, "reviewer"));
    }
    private static ItemStanding Item(RoomCategory category, decimal paid, bool guarantee = false) =>
        new(Guid.NewGuid(), category, 1000, paid, guarantee, ApprovedReservationPolicies.Resolve(category));
    [Fact]
    public void Mixed_room_guarantees_never_extend_to_standard_or_vip()
    {
        Assert.Equal(CustomerReservationState.PendingPayment, ReservationStanding.Evaluate([Item(RoomCategory.Normal, 0, true), Item(RoomCategory.Vvip, 50, true)]));
        Assert.Equal(CustomerReservationState.PendingPayment, ReservationStanding.Evaluate([Item(RoomCategory.Vip, 0, true)]));
        Assert.Equal(CustomerReservationState.Guaranteed, ReservationStanding.Evaluate([Item(RoomCategory.Normal, 500), Item(RoomCategory.Vvip, 50, true)]));
        Assert.Equal(CustomerReservationState.PartiallyConfirmed, ReservationStanding.Evaluate([Item(RoomCategory.Vip, 500)]));
        Assert.Equal(CustomerReservationState.Confirmed, ReservationStanding.Evaluate([Item(RoomCategory.Platinum, 1000)]));
        Assert.False(ReservationStanding.CanCheckIn(ReservationWorkflow.PaymentEnabled, [Item(RoomCategory.Vvip, 50, true)]));
        Assert.True(ReservationStanding.CanCheckIn(ReservationWorkflow.PaymentEnabled, [Item(RoomCategory.Vvip, 1000)]));
        Assert.False(ReservationStanding.CanCheckOut(ReservationWorkflow.PaymentEnabled, new(1)));
    }
    [Fact]
    public void Legacy_and_hold_deadlines_preserve_inventory_and_do_not_claim_payment()
    {
        var now = DateTimeOffset.UtcNow;
        var b = new Booking { HotelId = 1, UserId = "legacy", Status = BookingStatus.Pending };
        Assert.True(ReservationStanding.BlocksInventory(b, now.AddYears(1)));
        Assert.Equal(FinancialStanding.LegacyUnassessed, ReservationStanding.Derive(b.Workflow, []));
        Assert.True(ReservationStanding.CanCheckIn(b.Workflow, []));
        Assert.Throws<InvalidOperationException>(() => b.StartUnpaidHold(now));
        b = new Booking { HotelId = 1, UserId = "future", Workflow = ReservationWorkflow.PaymentEnabled };
        b.StartUnpaidHold(now);
        Assert.True(ReservationStanding.BlocksInventory(b, now.AddHours(2).AddTicks(-1)));
        Assert.False(ReservationStanding.BlocksInventory(b, now.AddHours(2)));
        Assert.Throws<InvalidOperationException>(() => b.StartUnpaidHold(now.AddHours(1)));
        b.Lifecycle = ReservationLifecycle.Reserved;
        Assert.True(ReservationStanding.BlocksInventory(b, now.AddDays(1)));
        b.Lifecycle = ReservationLifecycle.Expired;
        Assert.False(ReservationStanding.BlocksInventory(b, now));
        Assert.Throws<InvalidOperationException>(() => ReservationStanding.RequireTransition(ReservationLifecycle.Expired, ReservationLifecycle.Reserved));
    }
    [Fact]
    public void Journal_rejects_unbalanced_or_ambiguous_lines()
    {
        var entry = new JournalEntry { SourceKey = "test", Lines = [new() { Debit = 10 }, new() { Credit = 10 }] };
        entry.Validate(); entry.Lines[1].Credit = 9;
        Assert.Throws<InvalidOperationException>(entry.Validate);
        entry.Lines[1].Credit = 10; entry.Lines[1].Debit = 10;
        Assert.Throws<InvalidOperationException>(entry.Validate);
    }
    [Fact]
    public void Prepaid_no_show_retains_actual_paid_amount_and_waives_only_the_remainder()
    {
        var partial = PolicyCalculations.PrepaidNoShow(new(1000), new(500));
        Assert.Equal(500, partial.Retained.Amount); Assert.Equal(500, partial.Waived.Amount);
        var full = PolicyCalculations.PrepaidNoShow(new(1000), new(1000));
        Assert.Equal(1000, full.Retained.Amount); Assert.Equal(0, full.Waived.Amount);
        Assert.Throws<ArgumentException>(() => PolicyCalculations.PrepaidNoShow(new(1000), new(1001)));
    }
    [Fact]
    public void Secrets_are_purpose_protected_and_absent_from_serialized_authorization_and_audit()
    {
        var protector = new FinancialSecrets(new EphemeralDataProtectionProvider());
        var cipher = protector.ProtectAuthorization("AUTH_test_secret");
        Assert.DoesNotContain("AUTH_test_secret", cipher); Assert.Equal("AUTH_test_secret", protector.UnprotectAuthorization(cipher));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => protector.UnprotectWorkPayload(cipher[6..]));
        var auth = new CardAuthorization(); auth.StoreProtectedToken(cipher);
        Assert.DoesNotContain(cipher, JsonSerializer.Serialize(auth)); Assert.DoesNotContain(cipher, Newtonsoft.Json.JsonConvert.SerializeObject(auth));
        Assert.Throws<ArgumentException>(() => auth.StoreProtectedToken("AUTH_plaintext"));
        var audit = FinancialAudit.Values(new Dictionary<string, object?> { ["token"] = "AUTH_test_secret", ["status"] = "AUTH_test_secret", ["amount"] = 50m, ["currency"] = "NGN" });
        Assert.DoesNotContain("AUTH_test_secret", audit); Assert.Contains("50", audit);
        Assert.DoesNotContain("AUTH_test_secret", FinancialAudit.Reason("Correct AUTH_test_secret and https://example.test/pay?token=secret"));
    }
}
