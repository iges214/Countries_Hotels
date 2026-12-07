using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Application.Services;

namespace NoName_Hotel.Infrastructure.Data;

internal static class FinancialPersistenceGuard
{
    public static async Task ValidateAsync(NoName_hotel_DbContext db, CancellationToken ct)
    {
        db.ChangeTracker.DetectChanges();
        var changed = db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        foreach (var entry in changed)
        {
            if (entry.Entity is IRetainedFinancialRecord && entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Financial operation history is retained; revoke or resolve it instead of deleting it.");
            if ((entry.Entity is IAppendOnlyRecord or ReservationPolicyVersion or ReservationItemSnapshot) && entry.State != EntityState.Added)
                throw new InvalidOperationException("Posted financial records and published policy/snapshots are append-only. Use a documented reversal or new version.");
            if (entry.Entity is ISimulatedRecord simulated && !simulated.IsSimulated) throw new InvalidOperationException("Only simulated financial records are permitted.");
            if (entry.Entity is FinancialAuditEvent audit && entry.State == EntityState.Added)
            {
                audit.Reason = FinancialAudit.Reason(audit.Reason);
                audit.PreviousValues = FinancialAudit.RedactSerializedValues(audit.PreviousValues);
                audit.NewValues = FinancialAudit.RedactSerializedValues(audit.NewValues);
            }
            if (entry.State == EntityState.Modified && entry.Entity is RefundRequest)
                foreach (var name in new[] { nameof(RefundRequest.SubmittedAtUtc), nameof(RefundRequest.RequestedAmount), nameof(RefundRequest.EligibleAmount), nameof(RefundRequest.Kind), nameof(RefundRequest.ItemSnapshotId), nameof(RefundRequest.BookingId), nameof(RefundRequest.EventKey) })
                    if (!Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue)) throw new InvalidOperationException("Refund submission and eligibility evidence are immutable.");
            if (entry.State == EntityState.Modified && entry.Entity is PaymentAttempt)
                foreach (var name in new[] { nameof(PaymentAttempt.IntentId), nameof(PaymentAttempt.Reference), nameof(PaymentAttempt.Provider), nameof(PaymentAttempt.ProviderTransactionId) })
                    if (entry.Property(name).OriginalValue is not null && !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue))
                        throw new InvalidOperationException("Payment operation identity is immutable; reconcile its original reference.");
            if (entry.Entity is Booking && entry.State == EntityState.Modified)
                ValidateBookingIdentity(entry);
            // Permission identities and their revocation evidence also remain historical facts.
            if (entry.State == EntityState.Modified && entry.Entity is FinancialPermissionGrant)
            {
                foreach (var name in new[] { nameof(FinancialPermissionGrant.HotelId), nameof(FinancialPermissionGrant.UserId), nameof(FinancialPermissionGrant.Permission), nameof(FinancialPermissionGrant.GrantedBy), nameof(FinancialPermissionGrant.GrantedAtUtc) })
                    if (!Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue))
                        throw new InvalidOperationException("Permission grant evidence is immutable; revoke and issue a new grant.");
                var revoked = entry.Property(nameof(FinancialPermissionGrant.RevokedAtUtc));
                if (revoked.OriginalValue is not null && !Equals(revoked.OriginalValue, revoked.CurrentValue))
                    throw new InvalidOperationException("A recorded permission revocation cannot be undone.");
            }
            if (entry.Entity is Booking b && entry.State is EntityState.Added or EntityState.Modified)
            {
                if (b.Workflow == ReservationWorkflow.PaymentEnabled) ReservationStanding.RequireLifecycle(b.Lifecycle);
                if (b.Workflow == ReservationWorkflow.Legacy && (b.UserId is null || b.GuestCheckoutId.HasValue || b.Lifecycle.HasValue || b.HoldStartedAtUtc.HasValue)
                    || b.Workflow == ReservationWorkflow.PaymentEnabled && (b.UserId is null) == (b.GuestCheckoutId is null))
                    throw new InvalidOperationException("A reservation must retain valid legacy or account-or-guest ownership.");
                if (b.HoldStartedAtUtc.HasValue && b.HoldExpiresAtUtc != b.HoldStartedAtUtc + ApprovedReservationPolicies.UnpaidHold)
                    throw new InvalidOperationException("The original unpaid hold must last exactly two hours.");
            }
            if (entry.Entity is BookingRoom room && entry.State is EntityState.Added or EntityState.Modified)
            {
                if (room.ItemId == Guid.Empty || room.Adults.HasValue != room.Children.HasValue || room.Adults < 0 || room.Children < 0
                    || room.Adults.HasValue && room.Adults + room.Children <= 0 || room.StayFrom.HasValue != room.StayUntil.HasValue || room.StayUntil <= room.StayFrom)
                    throw new InvalidOperationException("Item identity, known occupancy and optional dates must be valid.");
                if (entry.State == EntityState.Modified && !Equals(entry.Property(nameof(BookingRoom.ItemId)).OriginalValue, entry.Property(nameof(BookingRoom.ItemId)).CurrentValue))
                    throw new InvalidOperationException("Reservation item identity is stable.");
            }
            if (entry.Entity is JournalEntry journal && entry.State == EntityState.Added) journal.Validate();
            if (entry.Entity is BookingContact contact && entry.State == EntityState.Added
                && (string.IsNullOrWhiteSpace(contact.FirstName) || string.IsNullOrWhiteSpace(contact.LastName)
                    || !System.Net.Mail.MailAddress.TryCreate(contact.Email, out _) || string.IsNullOrWhiteSpace(contact.Phone)
                    || contact.EmailVerifiedAtUtc == default || contact.AcceptedAtUtc == default
                    || string.IsNullOrWhiteSpace(contact.TermsVersion) || string.IsNullOrWhiteSpace(contact.DisclaimerVersion)))
                throw new InvalidOperationException("A contact snapshot requires verified contact and explicit terms/disclaimer evidence.");
            if (entry.Entity is CardAuthorization && entry.State is EntityState.Added or EntityState.Modified)
            {
                var ciphertext = (string?)entry.Property("protectedToken").CurrentValue;
                if (ciphertext is null || !ciphertext.StartsWith("dp:v1:", StringComparison.Ordinal) || ciphertext.Length < 80)
                    throw new InvalidOperationException("Authorization material must be purpose-protected before persistence.");
            }
            if (entry.State == EntityState.Added && entry.Metadata.FindProperty("Amount") is not null && entry.Metadata.FindProperty("CurrencyCode") is not null)
                Money.RequireExactPositive((decimal)entry.Property("Amount").CurrentValue!, (string)entry.Property("CurrencyCode").CurrentValue!);
        }
        var added = changed.Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
        if (added.Any(e => e is Payment or PaymentAllocation or RefundAllocation or JournalEntry or FinancialObligation))
        {
            if (db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
                throw new InvalidOperationException("Financial posting requires the serializable branch-locked unit of work.");
            // Acquire sorted shared branch locks even for internal callers of DbContext, before cumulative checks.
            var ids = added.Select(e => e switch { Payment p => p.BookingId, JournalEntry j => j.BookingId, FinancialObligation o => o.BookingId, _ => 0 }).Where(i => i > 0).ToHashSet();
            foreach (var a in added.OfType<PaymentAllocation>())
                ids.Add((added.OfType<Payment>().FirstOrDefault(p => p.Id == a.PaymentId) ?? await db.Set<Payment>().AsNoTracking().SingleAsync(p => p.Id == a.PaymentId, ct)).BookingId);
            foreach (var a in added.OfType<RefundAllocation>())
                ids.Add((added.OfType<RefundRequest>().FirstOrDefault(r => r.Id == a.RequestId) ?? await db.Set<RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == a.RequestId, ct)).BookingId);
            var branches = await db.Bookings.Where(b => ids.Contains(b.Id)).Select(b => b.HotelId).Distinct().Order().ToListAsync(ct);
            if (db.Database.IsSqlServer()) foreach (var branch in branches)
                await db.Hotels.FromSqlInterpolated($"SELECT * FROM [Hotels] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {branch}").AsNoTracking().FirstAsync(ct);
        }
        foreach (var snapshot in added.OfType<ReservationItemSnapshot>())
        {
            var version = added.OfType<ReservationPolicyVersion>().FirstOrDefault(p => p.Id == snapshot.PolicyVersionId)
                ?? await db.Set<ReservationPolicyVersion>().AsNoTracking().SingleAsync(p => p.Id == snapshot.PolicyVersionId, ct);
            if (snapshot.RulesJson != version.RulesJson || snapshot.Category != version.Category || snapshot.AcceptedAtUtc < version.EffectiveFromUtc
                || string.IsNullOrWhiteSpace(snapshot.TermsVersion) || string.IsNullOrWhiteSpace(snapshot.DisclaimerVersion))
                throw new InvalidOperationException("An accepted item snapshot must preserve its effective published policy and terms.");
        }
        foreach (var journal in added.OfType<JournalEntry>())
            if (!await db.Bookings.AnyAsync(b => b.Id == journal.BookingId && b.HotelId == journal.HotelId, ct))
                throw new InvalidOperationException("Journal branch must match its reservation.");
        foreach (var obligation in added.OfType<FinancialObligation>())
        {
            if (obligation.ItemSnapshotId is Guid snapshotId)
            {
                var itemSnapshot = added.OfType<ReservationItemSnapshot>().FirstOrDefault(s => s.Id == snapshotId) ?? await db.Set<ReservationItemSnapshot>().AsNoTracking().SingleAsync(s => s.Id == snapshotId, ct);
                if (!await db.BookingRooms.AnyAsync(r => r.ItemId == itemSnapshot.ItemId && r.BookingId == obligation.BookingId, ct))
                    throw new InvalidOperationException("An obligation cannot reference another reservation's item.");
            }
            if (obligation.OfferingId.HasValue && !await (from o in db.BranchOfferings join b in db.Bookings on o.HotelId equals b.HotelId where o.Id == obligation.OfferingId && b.Id == obligation.BookingId select o.Id).AnyAsync(ct))
                throw new InvalidOperationException("A service obligation must belong to the reservation branch.");
        }
        foreach (var payment in added.OfType<Payment>())
        {
            var attempt = added.OfType<PaymentAttempt>().FirstOrDefault(a => a.Id == payment.AttemptId) ?? await db.Set<PaymentAttempt>().AsNoTracking().SingleAsync(a => a.Id == payment.AttemptId, ct);
            var intent = added.OfType<PaymentIntent>().FirstOrDefault(i => i.Id == attempt.IntentId) ?? await db.Set<PaymentIntent>().AsNoTracking().SingleAsync(i => i.Id == attempt.IntentId, ct);
            if (attempt.Status != PaymentAttemptStatus.VerifiedSuccess || intent.BookingId != payment.BookingId || intent.CurrencyCode != payment.CurrencyCode || intent.Amount != payment.Amount)
                throw new InvalidOperationException("A collection requires verified matching intent/attempt evidence.");
        }
        foreach (var allocationBatch in added.OfType<PaymentAllocation>().GroupBy(a => a.PaymentId))
        {
            var payment = added.OfType<Payment>().FirstOrDefault(p => p.Id == allocationBatch.Key) ?? await db.Set<Payment>().AsNoTracking().SingleAsync(p => p.Id == allocationBatch.Key, ct);
            var existing = await db.Set<PaymentAllocation>().Where(a => a.PaymentId == allocationBatch.Key).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
            if (existing + allocationBatch.Sum(a => a.Amount) > payment.Amount) throw new InvalidOperationException("Allocations exceed the available collection.");
            foreach (var allocation in allocationBatch)
            {
                var obligation = added.OfType<FinancialObligation>().FirstOrDefault(o => o.Id == allocation.ObligationId) ?? await db.Set<FinancialObligation>().AsNoTracking().SingleAsync(o => o.Id == allocation.ObligationId, ct);
                if (payment.BookingId != obligation.BookingId || allocation.CurrencyCode != payment.CurrencyCode || obligation.CurrencyCode != payment.CurrencyCode)
                    throw new InvalidOperationException("Allocations must remain within the same reservation and currency.");
            }
        }
        foreach (var allocationBatch in added.OfType<PaymentAllocation>().GroupBy(a => a.ObligationId))
        {
            if (await (from l in db.Set<JournalLine>() join e in db.Set<JournalEntry>() on l.EntryId equals e.Id
                join reversal in db.Set<JournalEntry>() on e.Id equals reversal.ReversesEntryId
                where l.ObligationId == allocationBatch.Key select reversal.Id).AnyAsync(ct))
                throw new InvalidOperationException("Allocations cannot settle a reversed obligation.");
            var obligation = added.OfType<FinancialObligation>().FirstOrDefault(o => o.Id == allocationBatch.Key) ?? await db.Set<FinancialObligation>().AsNoTracking().SingleAsync(o => o.Id == allocationBatch.Key, ct);
            var existing = await db.Set<PaymentAllocation>().Where(a => a.ObligationId == allocationBatch.Key).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;
            if (existing + allocationBatch.Sum(a => a.Amount) > obligation.Amount) throw new InvalidOperationException("Allocations exceed the obligation; retain excess as unallocated customer credit.");
        }
        foreach (var allocationBatch in added.OfType<RefundAllocation>().GroupBy(a => a.PaymentAllocationId))
        {
            var allocation = await db.Set<PaymentAllocation>().AsNoTracking().SingleAsync(a => a.Id == allocationBatch.Key, ct);
            var held = await (from a in db.Set<RefundAllocation>() join r in db.Set<RefundRequest>() on a.RequestId equals r.Id
                where a.PaymentAllocationId == allocationBatch.Key && r.Status != RefundStatus.Rejected && r.Status != RefundStatus.Released select (decimal?)a.Amount).SumAsync(ct) ?? 0;
            if (held + allocationBatch.Sum(a => a.Amount) > allocation.Amount) throw new InvalidOperationException("Refund capacity is already reserved or refunded.");
            foreach (var refund in allocationBatch)
            {
                var request = added.OfType<RefundRequest>().FirstOrDefault(r => r.Id == refund.RequestId) ?? await db.Set<RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == refund.RequestId, ct);
                var obligation = await db.Set<FinancialObligation>().AsNoTracking().SingleAsync(o => o.Id == allocation.ObligationId, ct);
                if (request.BookingId != obligation.BookingId || request.ItemSnapshotId != obligation.ItemSnapshotId || refund.CurrencyCode != allocation.CurrencyCode)
                    throw new InvalidOperationException("Refunds must reference the original item payment allocation.");
                if (request.Kind == RefundKind.GuestCancellation && held + allocationBatch.Sum(a => a.Amount) > request.EligibleAmount)
                    throw new InvalidOperationException("Cumulative refunds exceed the accepted policy eligibility.");
            }
        }
        foreach (var request in added.OfType<RefundRequest>())
        {
            Money.RequireExactPositive(request.RequestedAmount, request.CurrencyCode);
            Money.RequireExactPositive(request.EligibleAmount, request.CurrencyCode);
            if (request.Status != RefundStatus.PendingReview || request.SubmittedAtUtc == default || request.RequestedAmount <= 0 || request.RequestedAmount > request.EligibleAmount || request.CurrencyCode != "NGN"
                || added.OfType<RefundAllocation>().Where(a => a.RequestId == request.Id).Sum(a => a.Amount) != request.RequestedAmount)
                throw new InvalidOperationException("A refund request must reserve its exact eligible capacity.");
        }
        foreach (var line in added.OfType<JournalLine>())
            if (!added.OfType<JournalEntry>().Any(e => e.Id == line.EntryId || e.Lines.Contains(line)))
                throw new InvalidOperationException("Posted journals cannot acquire additional lines.");
    }
    private static void ValidateBookingIdentity(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        if (new[] { nameof(Booking.Workflow), nameof(Booking.UserId), nameof(Booking.GuestCheckoutId) }
            .Any(name => !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue)))
            throw new InvalidOperationException("Reservation workflow and ownership cannot be reinterpreted.");
        foreach (var name in new[] { nameof(Booking.HoldStartedAtUtc), nameof(Booking.HoldExpiresAtUtc) })
            if (entry.Property(name).OriginalValue is not null && !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue))
                throw new InvalidOperationException("Reservation holds cannot be extended or rewritten.");
    }
}
