using System.Data;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;

namespace NoName_Hotel.Infrastructure.Finance;

/// <summary>Leased at-least-once processing with fencing. No worker or external side effect is activated.</summary>
public sealed class DurableWorkStore(NoName_hotel_DbContext db, TimeProvider clock) : IDurableWorkStore
{
    public Guid Stage(DurableWorkItem item)
    {
        if (item.Status != WorkStatus.Pending || item.Attempts != 0 || item.LeaseId.HasValue || string.IsNullOrWhiteSpace(item.LogicalKey))
            throw new ArgumentException("Stage a new pending logical work item.");
        db.Add(item); return item.Id;
    }
    public Task<WorkLease?> ClaimAsync(TimeSpan lease, CancellationToken ct = default)
    {
        if (lease <= TimeSpan.Zero || lease > TimeSpan.FromMinutes(15)) throw new ArgumentOutOfRangeException(nameof(lease));
        if (!db.Database.IsSqlServer()) throw new NotSupportedException("Work leasing requires SQL Server; SQLite is not a concurrency substitute.");
        if (db.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Claim work in a fresh unit of work, separate from staged business/outbox changes.");
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // On retry, discard only this claim's failed tracking state; the caller was clean above.
            db.ChangeTracker.Clear();
            var now = clock.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var item = await db.Set<DurableWorkItem>().FromSqlInterpolated($"SELECT TOP (1) * FROM [DurableWorkItems] WITH (UPDLOCK, READPAST, ROWLOCK) WHERE [DueAtUtc] <= {now} AND ([Status] = 1 OR ([Status] = 2 AND [LeaseUntilUtc] <= {now})) ORDER BY [DueAtUtc], [Id]")
                .AsTracking().FirstOrDefaultAsync(ct);
            if (item is null) { await transaction.CommitAsync(ct); return null; }
            if (item.Attempts >= item.MaximumAttempts)
            {
                item.Status = WorkStatus.NeedsReview; item.Failure = WorkFailure.AttemptsExhausted; item.LeaseId = null; item.LeaseUntilUtc = null;
                await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return null;
            }
            item.Attempts++; item.Status = WorkStatus.Leased; item.LeaseId = Guid.NewGuid(); item.LeaseUntilUtc = now + lease;
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            return new WorkLease(item.Id, item.LeaseId.Value, item.Kind, item.LogicalKey, item.PayloadType, item.ProtectedPayload, item.LeaseUntilUtc.Value, item.Attempts);
        });
    }
    public async Task<bool> CompleteAsync(Guid id, Guid leaseId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        return await db.Set<DurableWorkItem>().Where(w => w.Id == id && w.Status == WorkStatus.Leased && w.LeaseId == leaseId && w.LeaseUntilUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, WorkStatus.Completed).SetProperty(w => w.CompletedAtUtc, now)
                .SetProperty(w => w.LeaseId, (Guid?)null).SetProperty(w => w.LeaseUntilUtc, (DateTimeOffset?)null), ct) == 1;
    }
    public async Task<bool> FailAsync(Guid id, Guid leaseId, WorkFailure failure, TimeSpan retryAfter, CancellationToken ct = default)
    {
        if (failure == WorkFailure.None || !Enum.IsDefined(failure) || retryAfter < TimeSpan.Zero || retryAfter > TimeSpan.FromDays(7)) throw new ArgumentException("Use a bounded retry and safe failure classification.");
        var now = clock.GetUtcNow();
        return await db.Set<DurableWorkItem>().Where(w => w.Id == id && w.Status == WorkStatus.Leased && w.LeaseId == leaseId && w.LeaseUntilUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, w => w.Attempts >= w.MaximumAttempts || failure == WorkFailure.InvalidPayload ? WorkStatus.NeedsReview : WorkStatus.Pending)
                .SetProperty(w => w.Failure, failure).SetProperty(w => w.DueAtUtc, now + retryAfter)
                .SetProperty(w => w.LeaseId, (Guid?)null).SetProperty(w => w.LeaseUntilUtc, (DateTimeOffset?)null), ct) == 1;
    }
}
