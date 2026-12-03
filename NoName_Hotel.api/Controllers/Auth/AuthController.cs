using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using System.Security.Claims;
using NoName_Hotel.api.Authentication;
using System.Diagnostics;

namespace NoName_Hotel.api.Controllers.Auth
{
    [Route("api/v1/auth")]
    [ApiController]
    public class AuthController(IUserServices userServices, BrowserSessionService sessions, EmailVerificationService verification,
        PasswordRecoveryService recovery, GoogleAuthenticationService google, GoogleBrowserProtection googleBrowser) : BaseApiController
    {
        private const string RefreshCookie = "iges.refresh";

        [AllowAnonymous, EnableRateLimiting("auth")]
        [HttpPost("register")]
        public async Task<ActionResult<RegisteredUserDto>> Register(RegisterUserDto registerUserDto, CancellationToken cancellationToken)
        {
            var result = await userServices.RegisterAsync(registerUserDto, cancellationToken);
            return ToActionResult(result);
        }

        [AllowAnonymous, EnableRateLimiting("auth")]
        [HttpPost("login")]
        public async Task<ActionResult<string>> Login(LoginUserDto loginUserDto)
        {
            var result = await userServices.LoginUserAsync(loginUserDto);
            if (!result.IsSuccess) return MapErrorsToResponse(result.Errors);
            return SessionResponse(result.Value!);
        }

        [AllowAnonymous, EnableRateLimiting("auth")]
        [HttpPost("forgot-password")]
        public async Task<ActionResult<RecoveryRequestResponse>> ForgotPassword(ForgotPasswordDto dto, CancellationToken cancellationToken) =>
            ToActionResult(await userServices.ForgotPasswordAsync(dto, cancellationToken));

        [AllowAnonymous, EnableRateLimiting("recoveryCode")]
        [HttpPost("verify-recovery-code")]
        public async Task<ActionResult<RecoveryAuthorizationResponse>> VerifyRecoveryCode(VerifyRecoveryCodeDto dto, CancellationToken cancellationToken)
        {
            // Avoid a quick nonexistent-challenge response versus a real PBKDF2
            // comparison. This is a response floor, not a constant-time network claim.
            var started = Stopwatch.GetTimestamp();
            var result = await recovery.VerifyAsync(dto, cancellationToken);
            var remaining = TimeSpan.FromMilliseconds(150) - Stopwatch.GetElapsedTime(started);
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, cancellationToken);
            return ToActionResult(result);
        }

        [AllowAnonymous]
        [HttpGet("providers")]
        public IActionResult Providers() => Ok(new { google = new { enabled = google.Options.IsConfigured, clientId = google.Options.IsConfigured ? google.Options.ClientId : null } });

        [AllowAnonymous, EnableRateLimiting("google")]
        [HttpPost("google/challenge")]
        public async Task<ActionResult<GoogleChallengeResponse>> GoogleChallenge(GoogleChallengeRequest dto, CancellationToken cancellationToken)
        {
            if (!googleBrowser.Allows(Request)) return Forbid();
            return ToActionResult(await google.ChallengeAsync(dto.Purpose, googleBrowser.SetBinding(Request, Response), ct: cancellationToken));
        }

        [AllowAnonymous, EnableRateLimiting("google")]
        [HttpPost("google/sign-in")]
        public async Task<ActionResult<string>> GoogleSignIn(GoogleCredentialRequest dto, CancellationToken cancellationToken)
        {
            if (!googleBrowser.Allows(Request)) return Forbid();
            var result = await google.SignInAsync(dto, googleBrowser.Secret(Request), cancellationToken);
            if (!result.IsSuccess) return MapErrorsToResponse(result.Errors);
            return result.Value!.VerificationRequired ? Ok(new { verificationRequired = true }) : SessionResponse(result.Value.Session!);
        }

        [AllowAnonymous, EnableRateLimiting("verification")]
        [HttpPost("confirm-email")]
        public async Task<IActionResult> ConfirmEmail(ConfirmEmailDto dto) =>
            ToActionResult(await verification.ConfirmAsync(dto));

        [AllowAnonymous, EnableRateLimiting("verification")]
        [HttpPost("resend-verification")]
        public async Task<IActionResult> ResendVerification(ResendVerificationDto dto, CancellationToken cancellationToken) =>
            ToActionResult(await verification.ResendAsync(dto, cancellationToken));

        [AllowAnonymous, EnableRateLimiting("auth")]
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordDto dto) =>
            ToActionResult(await userServices.ResetPasswordAsync(dto));

        [AllowAnonymous]
        [HttpPost("session/{sessionId:guid}/refresh")]
        public async Task<ActionResult<string>> Refresh(Guid sessionId, RefreshRequest request)
        {
            if (!IsSessionRequest()) return StatusCode(StatusCodes.Status403Forbidden);

            var tokens = await sessions.RefreshAsync(sessionId, Request.Cookies[RefreshCookie], request.Activity);
            if (tokens is not null) return SessionResponse(tokens);
            Response.Cookies.Delete(RefreshCookie, CookieOptionsFor(sessionId));
            return Unauthorized();
        }

        [AllowAnonymous]
        [HttpPost("session/{sessionId:guid}/logout")]
        public async Task<IActionResult> Logout(Guid sessionId)
        {
            if (!IsSessionRequest()) return StatusCode(StatusCodes.Status403Forbidden);

            var owner = Guid.TryParse(User.FindFirstValue(BrowserSessionService.SessionIdClaim), out var claimedId)
                && claimedId == sessionId ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
            await sessions.RevokeAsync(sessionId, Request.Cookies[RefreshCookie], owner);
            Response.Cookies.Delete(RefreshCookie, CookieOptionsFor(sessionId));
            return NoContent();
        }

        private ActionResult<string> SessionResponse(BrowserSessionTokens tokens)
        {
            Response.Headers.CacheControl = "no-store";
            var cookie = CookieOptionsFor(tokens.SessionId);
            cookie.Expires = new DateTimeOffset(DateTime.SpecifyKind(tokens.ExpiresAt, DateTimeKind.Utc));
            Response.Cookies.Append(RefreshCookie, tokens.RefreshToken, cookie);
            return Ok(tokens.AccessToken);
        }

        private bool IsSessionRequest() => Request.Headers["X-IGES-Session"] == "1"
            && Request.Headers["Sec-Fetch-Site"].ToString() is "" or "same-origin";

        private static CookieOptions CookieOptionsFor(Guid sessionId) => new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = $"/api/v1/auth/session/{sessionId:D}"
        };

        public sealed record RefreshRequest(bool Activity);
    }
}
