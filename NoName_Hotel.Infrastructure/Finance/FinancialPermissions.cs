using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Infrastructure.Finance;

public sealed class FinancialPermissions(IHotelRepository repo, IUserServices current, IHttpContextAccessor http, TimeProvider clock) : IFinancialPermissions
{
    private bool SystemAdministrator => http.HttpContext?.User.Identity?.IsAuthenticated == true && http.HttpContext.User.IsInRole(RoleNames.Administrator);
    public async Task<bool> AllowsAsync(int hotelId, FinancialPermission permission, CancellationToken ct = default) =>
        Enum.IsDefined(permission) && !string.IsNullOrWhiteSpace(current.UserId)
        && (SystemAdministrator || await repo.Query<HotelAdmin>().AnyAsync(a => a.HotelId == hotelId && a.UserId == current.UserId, ct))
        && await repo.Query<FinancialPermissionGrant>().AnyAsync(g => g.HotelId == hotelId && g.UserId == current.UserId && g.Permission == permission && g.RevokedAtUtc == null, ct);
    public Task GrantAsync(int hotelId, string userId, FinancialPermission permission, string reason, CancellationToken ct = default) =>
        repo.ExecuteSerializableAsync(async () =>
        {
            if (!SystemAdministrator || !Enum.IsDefined(permission)) throw new UnauthorizedAccessException("Only a system Administrator can grant financial permissions.");
            var safeReason = FinancialAudit.Reason(reason);
            if (await repo.LockBranchAsync(hotelId, ct) is null || !await repo.Query<ApplicationUser>().AnyAsync(u => u.Id == userId, ct))
                throw new InvalidOperationException("The branch and registered staff account must exist.");
            if (await repo.Query<FinancialPermissionGrant>().AnyAsync(g => g.HotelId == hotelId && g.UserId == userId && g.Permission == permission && g.RevokedAtUtc == null, ct)) return false;
            var grant = new FinancialPermissionGrant { HotelId = hotelId, UserId = userId, Permission = permission, GrantedBy = current.UserId, GrantedAtUtc = clock.GetUtcNow() };
            repo.Add(grant); repo.Add(FinancialAudit.Create(hotelId, current.UserId, FinancialAuditAction.PermissionGrant,
                nameof(FinancialPermissionGrant), grant.Id.ToString(), grant.Id.ToString(), clock.GetUtcNow(), safeReason,
                new Dictionary<string, object?> { ["permission"] = permission }));
            await repo.SaveChangesAsync(ct); return true;
        }, ct);
    public Task RevokeAsync(Guid grantId, string reason, CancellationToken ct = default) => repo.ExecuteSerializableAsync(async () =>
    {
        if (!SystemAdministrator) throw new UnauthorizedAccessException("Only a system Administrator can revoke financial permissions.");
        var found = await repo.Query<FinancialPermissionGrant>().SingleAsync(g => g.Id == grantId, ct);
        await repo.LockBranchAsync(found.HotelId, ct);
        var grant = await repo.Query<FinancialPermissionGrant>(true).SingleAsync(g => g.Id == grantId, ct);
        if (grant.RevokedAtUtc.HasValue) return false;
        grant.RevokedAtUtc = clock.GetUtcNow();
        repo.Add(FinancialAudit.Create(grant.HotelId, current.UserId, FinancialAuditAction.PermissionRevoke, nameof(FinancialPermissionGrant), grant.Id.ToString(), grant.Id.ToString(), clock.GetUtcNow(), reason));
        await repo.SaveChangesAsync(ct); return true;
    }, ct);
}
