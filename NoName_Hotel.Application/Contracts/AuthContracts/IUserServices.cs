using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Common.Results;

namespace NoName_Hotel.Application.Contracts.AuthContracts
{
    public interface IUserServices
    {
        string UserId { get; }

        Task<Result<BrowserSessionTokens>> LoginUserAsync(LoginUserDto loginUserDto);
        Task<Result<RegisteredUserDto>> RegisterAsync(RegisterUserDto registeredUserDto, CancellationToken cancellationToken = default);
        Task<Result<AccountDto>> GetAccountAsync();
        Task<Result> UpdateAccountAsync(UpdateAccountDto dto);
        Task<Result> ChangePasswordAsync(ChangePasswordDto dto);
        Task<Result<RecoveryRequestResponse>> ForgotPasswordAsync(ForgotPasswordDto dto, CancellationToken cancellationToken = default);
        Task<Result> ResetPasswordAsync(ResetPasswordDto dto);
    }
}
