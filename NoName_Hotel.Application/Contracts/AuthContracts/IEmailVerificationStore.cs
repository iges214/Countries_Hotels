using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Common.Results;

namespace NoName_Hotel.Application.Contracts.AuthContracts;

public record EmailVerificationStatus(bool Active, DateTime? ActivatedAt, int LegacyAccountsConfirmed);

public interface IEmailVerificationStore
{
    Task<EmailVerificationStatus> StatusAsync(CancellationToken cancellationToken = default);
    Task<Result<RegisteredUserDto>> RegisterAsync(Func<bool, Task<Result<RegisteredUserDto>>> create,
        CancellationToken cancellationToken = default);
    Task<EmailVerificationStatus> ActivateAsync(CancellationToken cancellationToken = default);
    Task<bool> ReserveAccountEmailAsync(string userId, string purpose, CancellationToken cancellationToken = default);
    Task<bool> ReserveGlobalEmailAsync(CancellationToken cancellationToken = default);
}
