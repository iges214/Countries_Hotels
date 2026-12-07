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
            if (entry.Entity is IAppendOnlyRecord && entry.State != EntityState.Added)
                throw new InvalidOperationException("Payment and audit history cannot be rewritten.");
            if (entry.Entity is ISimulatedRecord simulated && !simulated.IsSimulated) throw new InvalidOperationException("Only simulated financial records are permitted.");
            if (entry.Entity is FinancialAuditEvent audit && entry.State == EntityState.Added)
            {
                audit.Reason = FinancialAudit.Reason(audit.Reason);
                audit.PreviousValues = FinancialAudit.RedactSerializedValues(audit.PreviousValues);
                audit.NewValues = FinancialAudit.RedactSerializedValues(audit.NewValues);
            }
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
            if (entry.Entity is BookingContact contact && entry.State == EntityState.Added
                && (string.IsNullOrWhiteSpace(contact.FirstName) || string.IsNullOrWhiteSpace(contact.LastName)
                    || !System.Net.Mail.MailAddress.TryCreate(contact.Email, out _) || string.IsNullOrWhiteSpace(contact.Phone)
                    || contact.EmailVerifiedAtUtc == default || contact.AcceptedAtUtc == default
                    || string.IsNullOrWhiteSpace(contact.TermsVersion) || string.IsNullOrWhiteSpace(contact.DisclaimerVersion)))
                throw new InvalidOperationException("A contact snapshot requires verified contact and explicit terms/disclaimer evidence.");
            if (entry.State == EntityState.Added && entry.Metadata.FindProperty("Amount") is not null && entry.Metadata.FindProperty("CurrencyCode") is not null)
                Money.RequireExactPositive((decimal)entry.Property("Amount").CurrentValue!, (string)entry.Property("CurrencyCode").CurrentValue!);
        }
        var added = changed.Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
        if (added.OfType<Payment>().Any())
        {
            if (db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
                throw new InvalidOperationException("Financial posting requires the serializable branch-locked unit of work.");
            var ids = added.OfType<Payment>().Select(p => p.BookingId).Distinct().ToArray();
            var branches = await db.Bookings.Where(b => ids.Contains(b.Id)).Select(b => b.HotelId).Distinct().Order().ToListAsync(ct);
            if (db.Database.IsSqlServer()) foreach (var branch in branches)
                await db.Hotels.FromSqlInterpolated($"SELECT * FROM [Hotels] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {branch}").AsNoTracking().FirstAsync(ct);
        }
        var collectedIntents = new HashSet<Guid>();
        foreach (var payment in added.OfType<Payment>())
        {
            var attempt = added.OfType<PaymentAttempt>().FirstOrDefault(a => a.Id == payment.AttemptId) ?? await db.Set<PaymentAttempt>().AsNoTracking().SingleAsync(a => a.Id == payment.AttemptId, ct);
            var intent = added.OfType<PaymentIntent>().FirstOrDefault(i => i.Id == attempt.IntentId) ?? await db.Set<PaymentIntent>().AsNoTracking().SingleAsync(i => i.Id == attempt.IntentId, ct);
            if (!collectedIntents.Add(intent.Id) || await (from p in db.Set<Payment>() join a in db.Set<PaymentAttempt>() on p.AttemptId equals a.Id where a.IntentId == intent.Id select p.Id).AnyAsync(ct))
                throw new InvalidOperationException("This payment intent has already been collected.");
            if (payment.VerifiedAtUtc == default || string.IsNullOrWhiteSpace(attempt.ProviderTransactionId) || attempt.Status != PaymentAttemptStatus.VerifiedSuccess || intent.BookingId != payment.BookingId || intent.CurrencyCode != payment.CurrencyCode || intent.Amount != payment.Amount)
                throw new InvalidOperationException("A collection requires verified matching intent/attempt evidence.");
        }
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
