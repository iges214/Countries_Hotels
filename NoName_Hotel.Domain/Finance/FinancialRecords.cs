using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Domain.Finance;

public interface ISimulatedRecord { bool IsSimulated { get; set; } }
public interface IAppendOnlyRecord { }
public interface IRetainedFinancialRecord { }
public enum PaymentProvider { PaystackTest = 1, StaffSimulation = 2 }
public enum PaymentPurpose { FullAccommodation = 1, AccommodationDeposit, AccommodationBalance, CardVerification, Modification, Service, CancellationPenalty, NoShowPenalty, StaffCollection }
public enum PaymentMethod { TestCard = 1, SimulatedCash, SimulatedPos, SimulatedBankTransfer, TestOnline }
public enum PaymentAttemptStatus { Created = 1, Submitted, Uncertain, RequiresCustomerAction, Failed, VerifiedSuccess }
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
