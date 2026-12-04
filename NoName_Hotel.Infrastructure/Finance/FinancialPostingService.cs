using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Infrastructure.Finance;

/// <summary>Internal accounting primitives only. No controller, gateway or customer workflow calls these yet.</summary>
public sealed class FinancialPostingService(IHotelRepository repo, IFinancialPermissions permissions, IUserServices actor, TimeProvider clock)
{
    public Task<Guid> PostObligationAsync(int branch, int bookingId, string operationKey, Money amount, ObligationKind kind,
        Guid? itemSnapshotId = null, int? offeringId = null, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        await LockAndDemand(branch, bookingId, kind == ObligationKind.Adjustment ? FinancialPermission.Adjust : FinancialPermission.StaffReservationManagement, ct);
        amount.RequirePositive();
        if (kind is ObligationKind.CancellationPenalty or ObligationKind.NoShowPenalty || !Enum.IsDefined(kind))
            throw new InvalidOperationException("Penalties require a later approved assessment workflow.");
        if (kind is ObligationKind.Accommodation or ObligationKind.AdditionalRoom or ObligationKind.StayExtension && !itemSnapshotId.HasValue)
            throw new InvalidOperationException("Accommodation obligations require an accepted item snapshot.");
        var previous = await repo.Query<FinancialObligation>().SingleOrDefaultAsync(o => o.BookingId == bookingId && o.SourceKey == operationKey, ct);
        if (previous is not null) return previous.Amount == amount.Amount && previous.Kind == kind && previous.ItemSnapshotId == itemSnapshotId && previous.OfferingId == offeringId
            ? previous.Id : throw new InvalidOperationException("Obligation identity is bound to different details.");
        var obligation = new FinancialObligation { BookingId = bookingId, SourceKey = operationKey, Amount = amount.Amount, CurrencyCode = amount.Currency,
            Kind = kind, ItemSnapshotId = itemSnapshotId, OfferingId = offeringId, CreatedAtUtc = clock.GetUtcNow() };
        repo.Add(obligation);
        var deferred = kind == ObligationKind.Service ? JournalAccount.DeferredService : kind == ObligationKind.Adjustment ? JournalAccount.AuthorizedAdjustment : JournalAccount.DeferredAccommodation;
        repo.Add(Entry(branch, bookingId, "obligation/" + obligation.Id, "Post simulated obligation", [
            new() { Account = JournalAccount.GuestReceivable, Debit = amount.Amount, ObligationId = obligation.Id },
            new() { Account = deferred, Credit = amount.Amount, ObligationId = obligation.Id }]));
        repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.Adjustment, nameof(FinancialObligation), obligation.Id.ToString(), operationKey, clock.GetUtcNow(), "Post simulated obligation"));
        await repo.SaveChangesAsync(ct); return obligation.Id;
    }, ct);
    public Task<Guid> RecordSimulatedCollectionAsync(int branch, int bookingId, string operationKey, Money amount,
        PaymentMethod method, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        await LockAndDemand(branch, bookingId, FinancialPermission.RecordSimulatedPayment, ct);
        amount.RequirePositive();
        if (method is not (PaymentMethod.SimulatedCash or PaymentMethod.SimulatedPos or PaymentMethod.SimulatedBankTransfer))
            throw new InvalidOperationException("Provider collections require the later verified gateway workflow.");
        if (method == PaymentMethod.SimulatedBankTransfer)
            await permissions.DemandAsync(branch, FinancialPermission.VerifyTransfer, ct);
        var previous = await repo.Query<PaymentIntent>().SingleOrDefaultAsync(i => i.BookingId == bookingId && i.OperationKey == operationKey, ct);
        if (previous is not null)
        {
            var recorded = await (from p in repo.Query<Payment>() join a in repo.Query<PaymentAttempt>() on p.AttemptId equals a.Id where a.IntentId == previous.Id select p).SingleAsync(ct);
            if (recorded.Amount != amount.Amount || recorded.CurrencyCode != amount.Currency || recorded.Method != method)
                throw new InvalidOperationException("Operation identity is already bound to different collection details.");
            return recorded.Id;
        }
        var intent = new PaymentIntent { BookingId = bookingId, OperationKey = operationKey, Amount = amount.Amount, CurrencyCode = amount.Currency, Purpose = PaymentPurpose.StaffCollection, CreatedAtUtc = clock.GetUtcNow() };
        var attempt = new PaymentAttempt { IntentId = intent.Id, Provider = PaymentProvider.StaffSimulation, Reference = "simulation-" + intent.Id.ToString("N"), Status = PaymentAttemptStatus.VerifiedSuccess, CreatedAtUtc = clock.GetUtcNow() };
        var payment = new Payment { AttemptId = attempt.Id, BookingId = bookingId, Amount = amount.Amount, CurrencyCode = amount.Currency, Method = method, VerifiedAtUtc = clock.GetUtcNow() };
        repo.Add(intent); repo.Add(attempt); repo.Add(payment);
        repo.Add(Entry(branch, bookingId, "collection/" + payment.Id, "Simulated collection", [
            new() { Account = JournalAccount.CollectionClearing, Debit = amount.Amount },
            new() { Account = JournalAccount.CustomerCredit, Credit = amount.Amount }]));
        repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.RecordPayment, nameof(Payment), payment.Id.ToString(), operationKey,
            clock.GetUtcNow(), "Record simulated collection", new Dictionary<string, object?> { ["amount"] = amount.Amount, ["currency"] = amount.Currency, ["simulated"] = true }));
        if (method == PaymentMethod.SimulatedBankTransfer)
            repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.VerifyTransfer, nameof(Payment), payment.Id.ToString(), operationKey,
                clock.GetUtcNow(), "Verify simulated transfer"));
        await repo.SaveChangesAsync(ct); return payment.Id;
    }, ct);

    public Task<Guid> AllocateAsync(int branch, Guid paymentId, Guid obligationId, string operationKey, Money amount, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        var payment = await repo.Query<Payment>().SingleAsync(p => p.Id == paymentId, ct);
        await LockAndDemand(branch, payment.BookingId, FinancialPermission.RecordSimulatedPayment, ct);
        amount.RequirePositive();
        var old = await repo.Query<PaymentAllocation>().SingleOrDefaultAsync(a => a.PaymentId == paymentId && a.OperationKey == operationKey, ct);
        if (old is not null)
        {
            if (old.ObligationId != obligationId || old.Amount != amount.Amount || old.CurrencyCode != amount.Currency)
                throw new InvalidOperationException("Allocation identity is already bound to other details.");
            return old.Id;
        }
        var allocation = new PaymentAllocation { PaymentId = paymentId, ObligationId = obligationId, OperationKey = operationKey, Amount = amount.Amount, CurrencyCode = amount.Currency, CreatedAtUtc = clock.GetUtcNow() };
        repo.Add(allocation);
        repo.Add(Entry(branch, payment.BookingId, "allocation/" + allocation.Id, "Allocate verified simulated collection", [
            new() { Account = JournalAccount.CustomerCredit, Debit = amount.Amount }, new() { Account = JournalAccount.GuestReceivable, Credit = amount.Amount, ObligationId = obligationId }]));
        repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.RecordPayment, nameof(PaymentAllocation), allocation.Id.ToString(), operationKey, clock.GetUtcNow(), "Allocate simulated payment"));
        await repo.SaveChangesAsync(ct); return allocation.Id;
    }, ct);

    public Task<Guid> ReverseJournalAsync(int branch, Guid entryId, string operationKey, string reason, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        var original = await repo.Query<JournalEntry>().Include(e => e.Lines).SingleAsync(e => e.Id == entryId, ct);
        await LockAndDemand(branch, original.BookingId, FinancialPermission.Adjust, ct);
        if (original.HotelId != branch || original.ReversesEntryId.HasValue) throw new InvalidOperationException("Only an original branch journal can be reversed.");
        // Collections, allocations and refunds need typed corrective records in their later workflows.
        // A naked journal reversal must never contradict an authoritative collection/allocation.
        if (!original.Lines.Any(l => l.Account == JournalAccount.AuthorizedAdjustment))
            throw new InvalidOperationException("Collection and allocation corrections require their typed financial workflow.");
        var obligationIds = original.Lines.Where(l => l.ObligationId.HasValue).Select(l => l.ObligationId!.Value).ToArray();
        if (await repo.Query<PaymentAllocation>().AnyAsync(a => obligationIds.Contains(a.ObligationId), ct))
            throw new InvalidOperationException("An allocated obligation requires the later reviewed correction/refund workflow.");
        var old = await repo.Query<JournalEntry>().SingleOrDefaultAsync(e => e.ReversesEntryId == entryId, ct);
        if (old is not null) return old.SourceKey == operationKey ? old.Id : throw new InvalidOperationException("This journal already has a reversal.");
        var reversal = Entry(branch, original.BookingId, operationKey, FinancialAudit.Reason(reason),
            original.Lines.Select(l => new JournalLine { Account = l.Account, Debit = l.Credit, Credit = l.Debit, ObligationId = l.ObligationId }).ToList());
        reversal.ReversesEntryId = original.Id;
        repo.Add(reversal); repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.Reversal, nameof(JournalEntry), reversal.Id.ToString(), operationKey, clock.GetUtcNow(), reason));
        await repo.SaveChangesAsync(ct); return reversal.Id;
    }, ct);

    public Task<Guid> ReserveRefundCapacityAsync(int branch, Guid paymentAllocationId, string eventKey, Money amount,
        RefundKind kind, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        // A reservation of capacity is not approval or a provider refund.
        var allocation = await repo.Query<PaymentAllocation>().SingleAsync(a => a.Id == paymentAllocationId, ct);
        var obligation = await repo.Query<FinancialObligation>().SingleAsync(o => o.Id == allocation.ObligationId, ct);
        await LockAndDemand(branch, obligation.BookingId, FinancialPermission.ReviewRefund, ct);
        amount.RequirePositive();
        var old = await repo.Query<RefundRequest>().SingleOrDefaultAsync(r => r.BookingId == obligation.BookingId && r.EventKey == eventKey, ct);
        if (old is not null)
        {
            if (old.RequestedAmount != amount.Amount || old.Kind != kind || !await repo.Query<RefundAllocation>().AnyAsync(a => a.RequestId == old.Id && a.PaymentAllocationId == paymentAllocationId, ct))
                throw new InvalidOperationException("Refund identity is bound to different details.");
            return old.Id;
        }
        var eligible = allocation.Amount;
        if (kind == RefundKind.GuestCancellation)
        {
            var snapshot = await repo.Query<ReservationItemSnapshot>().SingleAsync(s => s.Id == obligation.ItemSnapshotId, ct);
            var hotel = await repo.Query<Hotel>().SingleAsync(h => h.Id == branch, ct);
            var local = snapshot.OriginalArrival.ToDateTime(ApprovedReservationPolicies.CheckInTime);
            var arrival = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.FindSystemTimeZoneById(hotel.TimeZoneId)));
            var policy = System.Text.Json.JsonSerializer.Deserialize<ReservationPolicyRules>(snapshot.RulesJson)!;
            eligible = PolicyCalculations.Refund(policy, new(allocation.Amount), clock.GetUtcNow(), arrival).Amount;
        }
        if (amount.Amount > eligible) throw new InvalidOperationException("The request exceeds its policy eligibility.");
        var request = new RefundRequest { BookingId = obligation.BookingId, ItemSnapshotId = obligation.ItemSnapshotId, Kind = kind, EventKey = eventKey,
            SubmittedAtUtc = clock.GetUtcNow(), RequestedAmount = amount.Amount, EligibleAmount = eligible, RequestedBy = actor.UserId,
            CalculationEvidence = FinancialAudit.Values(new Dictionary<string, object?> { ["amount"] = eligible, ["currency"] = amount.Currency }) };
        repo.Add(request); repo.Add(new RefundAllocation { RequestId = request.Id, PaymentAllocationId = paymentAllocationId, Amount = amount.Amount });
        repo.Add(FinancialAudit.Create(branch, actor.UserId, FinancialAuditAction.RefundDecision, nameof(RefundRequest), request.Id.ToString(), eventKey, clock.GetUtcNow(), "Reserve refundable capacity; pending independent review"));
        await repo.SaveChangesAsync(ct); return request.Id;
    }, ct);

    private async Task LockAndDemand(int branch, int booking, FinancialPermission permission, CancellationToken ct)
    {
        if (await repo.LockBranchAsync(branch, ct) is null || !await repo.Query<Booking>().AnyAsync(b => b.Id == booking && b.HotelId == branch, ct))
            throw new InvalidOperationException("The reservation does not belong to this branch.");
        await permissions.DemandAsync(branch, permission, ct);
        if (await repo.Query<Hotel>().Where(h => h.Id == branch).Select(h => h.CurrencyCode).SingleAsync(ct) != "NGN")
            throw new InvalidOperationException("Payments are supported only for NGN branches.");
    }
    private JournalEntry Entry(int branch, int booking, string source, string reason, List<JournalLine> lines) => new()
    { HotelId = branch, BookingId = booking, SourceKey = source, Reason = reason, ActorId = actor.UserId, PostedAtUtc = clock.GetUtcNow(), Lines = lines };
}
