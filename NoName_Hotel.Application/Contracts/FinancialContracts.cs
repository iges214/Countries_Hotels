using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Application.Contracts;

// No provider implementation or public financial endpoints are registered in Phase 1.
public sealed record GatewayInitialization(string Reference, Money Amount, string Email, PaymentPurpose Purpose);
public sealed record GatewaySession(string Reference, Uri HostedUrl);
public sealed record GatewayVerification(string Reference, string TransactionId, Money Amount, bool Successful, bool IsTest);
public interface IPaymentGateway
{
    Task<GatewaySession> InitializeAsync(GatewayInitialization request, CancellationToken ct);
    Task<GatewayVerification> VerifyAsync(string reference, CancellationToken ct);
}

public interface IFinancialPermissions
{
    Task<bool> AllowsAsync(int hotelId, FinancialPermission permission, CancellationToken ct = default);
    Task DemandAsync(int hotelId, FinancialPermission permission, CancellationToken ct = default);
    Task GrantAsync(int hotelId, string userId, FinancialPermission permission, string reason, CancellationToken ct = default);
    Task RevokeAsync(Guid grantId, string reason, CancellationToken ct = default);
    Task DemandIndependentReviewAsync(int hotelId, FinancialPermission permission, string requesterId,
        bool administratorException, string reason, CancellationToken ct = default);
}

public interface IFinancialSecrets
{
    string ProtectAuthorization(string token);
    string UnprotectAuthorization(string ciphertext);
    string ProtectWorkPayload(string payload);
    string UnprotectWorkPayload(string ciphertext);
}

public sealed record WorkLease(Guid Id, Guid LeaseId, WorkKind Kind, string LogicalKey, string PayloadType,
    string ProtectedPayload, DateTimeOffset LeaseUntilUtc, int Attempt);
public interface IDurableWorkStore
{
    // Stages in the caller's DbContext: business change and outbox must be saved/committed together.
    Guid Stage(DurableWorkItem item);
    Task<WorkLease?> ClaimAsync(TimeSpan lease, CancellationToken ct = default);
    Task<bool> CompleteAsync(Guid id, Guid leaseId, CancellationToken ct = default);
    Task<bool> FailAsync(Guid id, Guid leaseId, WorkFailure failure, TimeSpan retryAfter, CancellationToken ct = default);
}
