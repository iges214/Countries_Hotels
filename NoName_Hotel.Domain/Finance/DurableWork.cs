namespace NoName_Hotel.Domain.Finance;

public enum WorkKind { WebhookInbox = 1, TransactionalOutbox, ScheduledJob }
public enum WorkStatus { Pending = 1, Leased, Completed, NeedsReview }
public enum WorkFailure { None = 0, Transient, ProviderUncertain, InvalidPayload, AttemptsExhausted }

/// <summary>Shared durable envelope; payloads containing personal/provider data must be protected.</summary>
public sealed class DurableWorkItem : ISimulatedRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int? HotelId { get; set; }
    public WorkKind Kind { get; set; }
    public string LogicalKey { get; set; } = "";
    public string PayloadType { get; set; } = "";
    public string ProtectedPayload { get; set; } = "";
    public WorkStatus Status { get; set; } = WorkStatus.Pending;
    public DateTimeOffset DueAtUtc { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public int Attempts { get; set; }
    public int MaximumAttempts { get; set; } = 5;
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public WorkFailure Failure { get; set; }
    public bool IsSimulated { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}
