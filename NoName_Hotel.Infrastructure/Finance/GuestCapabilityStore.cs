using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Domain.Finance;
using NoName_Hotel.Infrastructure.Data;

namespace NoName_Hotel.Infrastructure.Finance;

/// <summary>Purpose-bound consumption primitives only; no OTP generation, mail, Identity changes or public routes.</summary>
public sealed class GuestCapabilityStore(NoName_hotel_DbContext db, IHotelRepository repo, TimeProvider clock)
{
    public Task<Guid?> ConsumeCheckoutGrantAsync(Guid id, string secret, Guid requestId, string requestHash, CancellationToken ct = default) => repo.ExecuteSerializableAsync<Guid?>(async () =>
    {
        if (requestId == Guid.Empty || requestHash.Length != 64 || !requestHash.All(Uri.IsHexDigit)) throw new ArgumentException("A bound checkout identity/hash is required.");
        var query = db.Database.IsSqlServer()
            ? db.Set<GuestVerificationGrant>().FromSqlInterpolated($"SELECT * FROM [GuestVerificationGrants] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}")
            : db.Set<GuestVerificationGrant>().Where(g => g.Id == id);
        var grant = await query.AsTracking().SingleOrDefaultAsync(ct);
        if (grant is null || grant.Purpose != "GuestCheckout.Create.v1" || !AuthenticationSecrets.EqualHash(grant.SecretHash, secret)) return null;
        var previous = await db.Set<GuestCheckoutRequest>().SingleOrDefaultAsync(r => r.VerificationGrantId == id, ct);
        if (previous is not null) return previous.ClientRequestId == requestId && previous.RequestHash == requestHash ? previous.Id : throw new InvalidOperationException("This guest grant is already bound to another checkout.");
        if (grant.ConsumedAtUtc.HasValue || grant.ExpiresAtUtc <= clock.GetUtcNow()
            || !await db.Set<GuestEmailChallenge>().AnyAsync(c => c.Id == grant.ChallengeId && c.VerifiedAtUtc != null && c.Purpose == "GuestCheckout.Email.v1", ct)) return null;
        grant.ConsumedAtUtc = clock.GetUtcNow();
        var checkout = new GuestCheckoutRequest { VerificationGrantId = grant.Id, ClientRequestId = requestId, RequestHash = requestHash, CreatedAtUtc = clock.GetUtcNow() };
        db.Add(checkout); await db.SaveChangesAsync(ct); return checkout.Id;
    }, ct);
    public async Task<bool> ConsumeBalanceCapabilityAsync(Guid id, string secret, CancellationToken ct = default)
    {
        var hash = AuthenticationSecrets.Hash(secret); var now = clock.GetUtcNow();
        return await db.Set<BalancePaymentCapability>().Where(c => c.Id == id && c.SecretHash == hash && c.Purpose == "AccommodationBalance.Pay.v1"
            && c.ExpiresAtUtc > now && c.ConsumedAtUtc == null && c.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), ct) == 1;
    }
}
