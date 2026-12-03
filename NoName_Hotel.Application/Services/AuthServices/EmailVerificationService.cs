using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class EmailVerificationService(UserManager<ApplicationUser> users, IEmailVerificationStore store,
    IHotelMailSender mail, IOptions<EmailVerificationOptions> configured, ILogger<EmailVerificationService> logger)
{
    public bool IsConfigured => mail.IsConfigured && configured.Value.FrontendOrigin() is not null;

    public async Task SendAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        if (user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email) || !IsConfigured) return;
        if (!await store.ReserveAccountEmailAsync(user.Id, "verification", cancellationToken)) return;
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        // Fragments are not sent in HTTP requests or Referer headers. Visiting a link
        // only displays a page; confirmation requires a deliberate POST submission.
        var url = new Uri(configured.Value.FrontendOrigin()!, "/verify-email").AbsoluteUri
            + "#userId=" + Uri.EscapeDataString(user.Id) + "&token=" + Uri.EscapeDataString(encoded);
        var content = EmailVerificationTemplate.Create(user.FirstName, url, configured.Value.TokenLifetimeHours);
        try
        {
            await mail.SendHtmlAsync(user.Email, content.Subject, content.Text, content.Html, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Verification email submission unavailable ({ErrorType})", ex.GetType().Name);
        }
    }

    public async Task<Result> ResendAsync(ResendVerificationDto dto, CancellationToken cancellationToken = default)
    {
        if (!(await store.StatusAsync(cancellationToken)).Active) return Result.Success();
        var user = await users.FindByEmailAsync(dto.Email.Trim());
        if (user is not null) await SendAsync(user, cancellationToken);
        return Result.Success(); // Same response for unknown, confirmed, throttled and failed submissions.
    }

    public async Task<Result> ConfirmAsync(ConfirmEmailDto dto)
    {
        var invalid = new Error(ErrorCodes.Validation, "This verification link is invalid or has expired. Request a fresh link to continue.");
        if (!(await store.StatusAsync()).Active) return Result.BadRequest(invalid);
        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(dto.Token)); }
        catch (FormatException) { return Result.BadRequest(invalid); }
        var user = await users.FindByIdAsync(dto.UserId);
        if (user is null || !await users.VerifyUserTokenAsync(user, users.Options.Tokens.EmailConfirmationTokenProvider,
                UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, token)) return Result.BadRequest(invalid);
        if (user.EmailConfirmed) return Result.Success(); // Idempotent; never issue credentials or rotate stamps.
        var result = await users.ConfirmEmailAsync(user, token);
        return result.Succeeded ? Result.Success() : Result.BadRequest(invalid);
    }
}
