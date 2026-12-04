using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Infrastructure.Finance;

public sealed class ReservationPolicyStore(IHotelRepository repo, IFinancialPermissions permissions, IUserServices actor, IHttpContextAccessor http, TimeProvider clock)
{
    public Task<ReservationPolicyVersion?> ResolveAsync(RoomCategory category, DateTimeOffset at, CancellationToken ct = default)
    {
        _ = ApprovedReservationPolicies.Resolve(category);
        return repo.Query<ReservationPolicyVersion>().Where(p => p.Category == category && p.EffectiveFromUtc <= at)
            .OrderByDescending(p => p.EffectiveFromUtc).ThenByDescending(p => p.Version).FirstOrDefaultAsync(ct);
    }
    public Task<Guid> PublishAsync(int auditBranch, RoomCategory category, int version, ReservationPolicyRules rules,
        DateTimeOffset effectiveFrom, string reason, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        if (http.HttpContext?.User.IsInRole(RoleNames.Administrator) != true)
            throw new UnauthorizedAccessException("Global policy publication requires a system Administrator.");
        await repo.LockBranchAsync(auditBranch, ct);
        await permissions.DemandAsync(auditBranch, FinancialPermission.PublishPolicy, ct);
        var previous = await repo.Query<ReservationPolicyVersion>().Where(p => p.Category == category).OrderByDescending(p => p.Version).FirstOrDefaultAsync(ct);
        if (version != (previous?.Version ?? 0) + 1 || previous is not null && effectiveFrom <= previous.EffectiveFromUtc)
            throw new InvalidOperationException("Publish the next version with a later effective date.");
        var policy = ReservationPolicyVersion.Publish(category, version, rules, effectiveFrom, clock.GetUtcNow(), actor.UserId);
        repo.Add(policy); repo.Add(FinancialAudit.Create(auditBranch, actor.UserId, FinancialAuditAction.PolicyPublication, nameof(ReservationPolicyVersion), policy.Id.ToString(), policy.Id.ToString(), clock.GetUtcNow(), reason,
            new Dictionary<string, object?> { ["version"] = version }));
        await repo.SaveChangesAsync(ct); return policy.Id;
    }, ct);
}
