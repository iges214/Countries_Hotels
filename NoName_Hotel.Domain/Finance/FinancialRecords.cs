using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Domain.Finance;

public interface ISimulatedRecord { bool IsSimulated { get; set; } }
public interface IAppendOnlyRecord { }
public interface IRetainedFinancialRecord { }
public enum PaymentProvider { PaystackTest = 1, StaffSimulation = 2 }
public enum PaymentPurpose { FullAccommodation = 1, AccommodationDeposit, AccommodationBalance, CardVerification, Modification, Service, CancellationPenalty, NoShowPenalty, StaffCollection }
public enum PaymentMethod { TestCard = 1, SimulatedCash, SimulatedPos, SimulatedBankTransfer, TestOnline }
public enum PaymentAttemptStatus { Created = 1, Submitted, Uncertain, RequiresCustomerAction, Failed, VerifiedSuccess }
public enum ObligationKind { Accommodation = 1, AdditionalRoom, StayExtension, Service, CancellationPenalty, NoShowPenalty, Adjustment }
public enum RefundKind { GuestCancellation = 1, HotelCancellation, DuplicatePayment, IncorrectPayment, Service, AuthorizedCorrection }
public enum RefundStatus { PendingReview = 1, Approved, Processing, Uncertain, Completed, Rejected, Released, Failed }
public enum AuthorizationStatus { Pending = 1, Verified, ReplacementRequired, Revoked }
[Flags] public enum ChargingPurposes { None = 0, AccommodationBalance = 1, LateCancellation = 2, NoShow = 4 }
public enum JournalAccount { CollectionClearing = 1, GuestReceivable, CustomerCredit, DeferredAccommodation, DeferredService, EarnedAccommodation, EarnedService, PenaltyRevenue, RefundPayable, AuthorizedAdjustment }
public enum FinancialPermission { WalkInReservation = 1, StaffReservationManagement, RecordSimulatedPayment, VerifyTransfer, ReviewRefund, ApproveCancellationPenalty, ApproveNoShowPenalty, ManagePlatinum, ManageServices, ViewReports, ExportReports, PublishPolicy, Reconcile, Adjust, ViewAudit }
public enum FinancialActorType { Account = 1, System = 2 }
public enum FinancialAuditAction { RecordPayment = 1, VerifyTransfer, RefundDecision, PenaltyDecision, Adjustment, Reversal, PermissionGrant, PermissionRevoke, PolicyPublication, Reconciliation, AutomatedAction }

public sealed class BookingContact : IAppendOnlyRecord
{
    public int BookingId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public DateTimeOffset EmailVerifiedAtUtc { get; set; }
    public string TermsVersion { get; set; } = "";
    public string DisclaimerVersion { get; set; } = "";
    public DateTimeOffset AcceptedAtUtc { get; set; }
}

public sealed class GuestEmailChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string Purpose { get; set; } = "GuestCheckout.Email.v1";
    public string ProtectedCodeVerifier { get; set; } = "";
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public int FailedAttempts { get; set; }
    public int MaximumAttempts { get; set; } = 5;
    public DateTimeOffset? VerifiedAtUtc { get; set; }
}

public sealed class GuestVerificationGrant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public string SecretHash { get; set; } = "";
    public string Purpose { get; set; } = "GuestCheckout.Create.v1";
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
}

public sealed class GuestCheckoutRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid VerificationGrantId { get; set; }
    public Guid ClientRequestId { get; set; }
    public string RequestHash { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class BalancePaymentCapability
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public string SecretHash { get; set; } = "";
    public string Purpose { get; set; } = "AccommodationBalance.Pay.v1";
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
}

public sealed class PaymentIntent : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public string OperationKey { get; set; } = "";
    public PaymentPurpose Purpose { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public byte[] ReservationVersion { get; set; } = [];
}

public sealed class PaymentAttempt : ISimulatedRecord, IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IntentId { get; set; }
    public PaymentProvider Provider { get; set; }
    public string Reference { get; set; } = "";
    public string? ProviderTransactionId { get; set; } // String safely covers unsigned 64-bit provider IDs.
    public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Created;
    public bool IsSimulated { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class Payment : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AttemptId { get; set; }
    public int BookingId { get; set; }
    public PaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
    public DateTimeOffset VerifiedAtUtc { get; set; }
}

public sealed class FinancialObligation : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public Guid? ItemSnapshotId { get; set; }
    public int? OfferingId { get; set; }
    public ObligationKind Kind { get; set; }
    public string SourceKey { get; set; } = "";
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class PaymentAllocation : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public Guid ObligationId { get; set; }
    public string OperationKey { get; set; } = "";
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class ChargingConsent : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public Guid PolicyVersionId { get; set; }
    public ChargingPurposes Purposes { get; set; }
    public string ConditionsVersion { get; set; } = "";
    public string TermsVersion { get; set; } = "";
    public string DisclaimerVersion { get; set; } = "";
    public DateTimeOffset AcceptedAtUtc { get; set; }
    public bool IsSimulated { get; set; } = true;
}

public sealed class CardAuthorization : ISimulatedRecord, IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConsentId { get; set; }
    public PaymentProvider Provider { get; set; } = PaymentProvider.PaystackTest;
    public string? ProviderCustomerId { get; set; }
    public string TransactionEmail { get; set; } = "";
    public string Brand { get; set; } = "";
    public string LastFour { get; set; } = "";
    public int ExpiryMonth { get; set; }
    public int ExpiryYear { get; set; }
    public bool Reusable { get; set; }
    public AuthorizationStatus Status { get; set; }
    public Guid? ReplacesAuthorizationId { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public bool IsSimulated { get; set; } = true;
    // EF field-only property: neither JSON serializer can expose it as a public property.
    private string protectedToken = "";
    public void StoreProtectedToken(string ciphertext)
    {
        if (!ciphertext.StartsWith("dp:v1:", StringComparison.Ordinal) || ciphertext.Length < 80)
            throw new ArgumentException("Only purpose-protected authorization material may be persisted.");
        protectedToken = ciphertext;
    }
    public override string ToString() => nameof(CardAuthorization) + (protectedToken.Length > 0 ? " (protected)" : " (empty)");
}

public sealed class RefundRequest : ISimulatedRecord, IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public Guid? ItemSnapshotId { get; set; }
    public RefundKind Kind { get; set; }
    public string EventKey { get; set; } = "";
    public DateTimeOffset SubmittedAtUtc { get; set; }
    public decimal RequestedAmount { get; set; }
    public decimal EligibleAmount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public RefundStatus Status { get; set; } = RefundStatus.PendingReview;
    public string RequestedBy { get; set; } = "";
    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string CalculationEvidence { get; set; } = "";
    public bool IsSimulated { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class RefundAllocation : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public Guid PaymentAllocationId { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
}

public sealed class RefundOperation : ISimulatedRecord, IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public PaymentProvider Provider { get; set; }
    public string Reference { get; set; } = "";
    public string? ProviderRefundId { get; set; }
    public RefundStatus Status { get; set; }
    public bool IsSimulated { get; set; } = true;
}

public sealed class PenaltyAssessment : ISimulatedRecord, IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public Guid ItemSnapshotId { get; set; }
    // Same event key across penalty kinds prevents charging both for one event/item.
    public string EventKey { get; set; } = "";
    public ObligationKind Kind { get; set; }
    public decimal AccommodationBasis { get; set; }
    public decimal PaidCredit { get; set; }
    public decimal AssessedAmount { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public DateTimeOffset SubmittedAtUtc { get; set; }
    public string RequestedBy { get; set; } = "";
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public Guid? ConsentId { get; set; }
    public bool IsSimulated { get; set; } = true;
}

public sealed class JournalEntry : ISimulatedRecord, IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int BookingId { get; set; }
    public int HotelId { get; set; }
    public string SourceKey { get; set; } = "";
    public Guid? ReversesEntryId { get; set; }
    public string Reason { get; set; } = "";
    public string ActorId { get; set; } = "";
    public DateTimeOffset PostedAtUtc { get; set; }
    public string CurrencyCode { get; set; } = "NGN";
    public bool IsSimulated { get; set; } = true;
    public List<JournalLine> Lines { get; set; } = [];
    public void Validate()
    {
        if (Lines.Count < 2 || Lines.Sum(l => l.Debit - l.Credit) != 0 || string.IsNullOrWhiteSpace(SourceKey))
            throw new InvalidOperationException("A posted journal must balance and have a unique source.");
        foreach (var line in Lines)
            if (line.Debit < 0 || line.Credit < 0 || (line.Debit > 0) == (line.Credit > 0)
                || new Money(line.Debit).Amount != line.Debit || new Money(line.Credit).Amount != line.Credit)
                throw new InvalidOperationException("Each journal line has one positive, exact debit or credit.");
    }
}
public sealed class JournalLine : IAppendOnlyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntryId { get; set; }
    public Guid? ObligationId { get; set; }
    public JournalAccount Account { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public sealed class FinancialPermissionGrant : IRetainedFinancialRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int HotelId { get; set; }
    public string UserId { get; set; } = "";
    public FinancialPermission Permission { get; set; }
    public string GrantedBy { get; set; } = "";
    public DateTimeOffset GrantedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class FinancialAuditEvent : IAppendOnlyRecord, ISimulatedRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int HotelId { get; set; }
    public string ActorId { get; set; } = "";
    public FinancialActorType ActorType { get; set; }
    public FinancialAuditAction Action { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string CorrelationId { get; set; } = "";
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string PreviousValues { get; set; } = "{}";
    public string NewValues { get; set; } = "{}";
    public string Reason { get; set; } = "";
    public string? ApprovedBy { get; set; }
    public bool IsAdministratorException { get; set; }
    public bool IsSimulated { get; set; } = true;
}
