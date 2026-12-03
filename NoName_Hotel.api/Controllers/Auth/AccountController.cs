using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.DTO.BookingsDto;
using NoName_Hotel.Common.QuerableXtensions.Paging;
using Microsoft.AspNetCore.Identity;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.api.Authentication;
using System.Diagnostics;

namespace NoName_Hotel.api.Controllers.Auth;

[ApiController, Authorize, Route("api/v1/account")]
public sealed class AccountController(IUserServices users, IBookingService bookings, UserManager<ApplicationUser> manager,
    GoogleAuthenticationService google, GoogleBrowserProtection googleBrowser, PasswordRecoveryService recovery) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<AccountDto>> GetAccount()
    {
        Response.Headers.CacheControl = "no-store";
        return ToActionResult(await users.GetAccountAsync());
    }

    [HttpPut]
    public async Task<IActionResult> UpdateAccount(UpdateAccountDto dto) =>
        ToActionResult(await users.UpdateAccountAsync(dto));

    [HttpPost("password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto) =>
        ToActionResult(await users.ChangePasswordAsync(dto));

    [HttpPost("password/recovery/request"), EnableRateLimiting("auth")]
    public async Task<ActionResult<RecoveryRequestResponse>> RequestRecovery(CancellationToken ct) =>
        ToActionResult(await recovery.RequestAccountAsync(users.UserId, SessionId, ct));

    [HttpPost("password/recovery/verify"), EnableRateLimiting("recoveryCode")]
    public async Task<ActionResult<RecoveryAuthorizationResponse>> VerifyRecovery(VerifyRecoveryCodeDto dto, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await recovery.VerifyAccountAsync(users.UserId, SessionId, dto, ct);
        var remaining = TimeSpan.FromMilliseconds(150) - Stopwatch.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero) await Task.Delay(remaining, ct);
        return ToActionResult(result);
    }

    [HttpPost("password/recovery/reset"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetRecoveredPassword(ResetPasswordDto dto) =>
        ToActionResult(await recovery.ResetAccountAsync(users.UserId, SessionId, dto));

    [HttpGet("security")]
    public async Task<ActionResult<AccountSecurityDto>> Security()
    {
        var user = await manager.FindByIdAsync(users.UserId);
        if (user is null) return Unauthorized();
        return Ok(new AccountSecurityDto(await manager.HasPasswordAsync(user), (await manager.GetLoginsAsync(user)).Any(l => l.LoginProvider == "Google")));
    }

    [HttpPost("google/challenge"), EnableRateLimiting("auth")]
    public async Task<ActionResult<GoogleChallengeResponse>> GoogleLinkChallenge(GoogleLinkChallengeRequest dto, CancellationToken ct)
    {
        if (!googleBrowser.Allows(Request)) return Forbid();
        return ToActionResult(await google.ChallengeAsync("link", googleBrowser.SetBinding(Request, Response), users.UserId, SessionId, dto.CurrentPassword, ct));
    }

    [HttpPost("google/link"), EnableRateLimiting("google")]
    public async Task<IActionResult> GoogleLink(GoogleCredentialRequest dto, CancellationToken ct)
    {
        if (!googleBrowser.Allows(Request)) return Forbid();
        return ToActionResult(await google.LinkAsync(users.UserId, SessionId, dto, googleBrowser.Secret(Request), ct));
    }

    [HttpPost("password/setup-challenge"), EnableRateLimiting("google")]
    public async Task<ActionResult<GoogleChallengeResponse>> PasswordSetupChallenge(CancellationToken ct)
    {
        if (!googleBrowser.Allows(Request)) return Forbid();
        return ToActionResult(await google.ChallengeAsync("password", googleBrowser.SetBinding(Request, Response), users.UserId, SessionId, ct: ct));
    }

    [HttpPost("password/setup"), EnableRateLimiting("google")]
    public async Task<IActionResult> PasswordSetup(GooglePasswordSetupRequest dto, CancellationToken ct)
    {
        if (!googleBrowser.Allows(Request)) return Forbid();
        return ToActionResult(await google.SetPasswordAsync(users.UserId, SessionId, dto, googleBrowser.Secret(Request), ct));
    }

    private string SessionId => User.FindFirst(BrowserSessionService.SessionIdClaim)?.Value ?? "";

    [HttpGet("bookings"), EnableRateLimiting("perUser")]
    public async Task<ActionResult<PageResult<GetBookingDto>>> GetBookings([FromQuery] PaginationParameters page, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return ToActionResult(await bookings.GetUserBookingsAsync(page, cancellationToken));
    }
}
