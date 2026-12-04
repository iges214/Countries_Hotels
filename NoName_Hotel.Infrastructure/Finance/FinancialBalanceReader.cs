using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Infrastructure.Finance;

public sealed record FinancialBalances(bool LegacyUnassessed, decimal AccommodationDue, decimal FolioDue,
    decimal Collected, decimal UnallocatedCredit, decimal EarnedRevenue, decimal PendingRefunds, decimal CompletedRefunds);

public sealed class FinancialBalanceReader(IHotelRepository repo, IFinancialPermissions permissions)
{
    public Task<FinancialBalances> ReadAsync(int branch, int bookingId, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        await repo.LockBranchAsync(branch, ct); await permissions.DemandAsync(branch, FinancialPermission.ViewReports, ct);
        var booking = await repo.Query<Booking>().SingleAsync(b => b.Id == bookingId && b.HotelId == branch, ct);
        var lines = from l in repo.Query<JournalLine>() join e in repo.Query<JournalEntry>() on l.EntryId equals e.Id where e.BookingId == bookingId select l;
        var accommodation = from l in lines join o in repo.Query<FinancialObligation>() on l.ObligationId equals o.Id
            where l.Account == JournalAccount.GuestReceivable && (o.Kind == ObligationKind.Accommodation || o.Kind == ObligationKind.AdditionalRoom || o.Kind == ObligationKind.StayExtension) select (decimal?)(l.Debit - l.Credit);
        var refunds = repo.Query<RefundRequest>().Where(r => r.BookingId == bookingId);
        return new FinancialBalances(booking.Workflow == ReservationWorkflow.Legacy,
            await accommodation.SumAsync(ct) ?? 0,
            await lines.Where(l => l.Account == JournalAccount.GuestReceivable).SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0,
            await repo.Query<Payment>().Where(p => p.BookingId == bookingId).SumAsync(p => (decimal?)p.Amount, ct) ?? 0,
            await lines.Where(l => l.Account == JournalAccount.CustomerCredit).SumAsync(l => (decimal?)(l.Credit - l.Debit), ct) ?? 0,
            await lines.Where(l => l.Account == JournalAccount.EarnedAccommodation || l.Account == JournalAccount.EarnedService || l.Account == JournalAccount.PenaltyRevenue).SumAsync(l => (decimal?)(l.Credit - l.Debit), ct) ?? 0,
            await refunds.Where(r => r.Status != RefundStatus.Completed && r.Status != RefundStatus.Rejected && r.Status != RefundStatus.Released).SumAsync(r => (decimal?)r.RequestedAmount, ct) ?? 0,
            await refunds.Where(r => r.Status == RefundStatus.Completed).SumAsync(r => (decimal?)r.RequestedAmount, ct) ?? 0);
    }, ct);
}
