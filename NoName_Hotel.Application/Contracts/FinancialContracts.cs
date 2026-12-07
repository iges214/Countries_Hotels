using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Application.Contracts;

public interface IFinancialPermissions
{
    Task<bool> AllowsAsync(int hotelId, FinancialPermission permission, CancellationToken ct = default);
    Task GrantAsync(int hotelId, string userId, FinancialPermission permission, string reason, CancellationToken ct = default);
    Task RevokeAsync(Guid grantId, string reason, CancellationToken ct = default);
}
