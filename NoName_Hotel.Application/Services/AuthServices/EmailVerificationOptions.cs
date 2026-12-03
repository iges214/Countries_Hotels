using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoName_Hotel.Domain.Entities.Models;

namespace NoName_Hotel.Application.Services.AuthServices;

public sealed class EmailVerificationOptions
{
    public string FrontendUrl { get; set; } = "";
    public int TokenLifetimeHours { get; set; } = 24;
    public int ResendCooldownSeconds { get; set; } = 60;
    public int MaxEmailsPerHour { get; set; } = 5;

    public Uri? FrontendOrigin()
    {
        if (!Uri.TryCreate(FrontendUrl, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0) return null;
        // HTTP is restricted to loopback development; production links require HTTPS.
        return uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback) ? uri : null;
    }
}

public sealed class HotelMailLimits
{
    // Shared by verification, recovery, and administrator replies. Attempts, including
    // uncertain failures, consume budget. Other applications sharing the key are external.
    public int DailyLimit { get; set; } = 90;
    public int MonthlyLimit { get; set; } = 2500;
    public int MinimumIntervalSeconds { get; set; } = 1;
}

public sealed class EmailConfirmationTokenOptions : DataProtectionTokenProviderOptions
{
    public EmailConfirmationTokenOptions() => Name = "IGES.EmailConfirmation";
}

public sealed class EmailConfirmationTokenProvider(IDataProtectionProvider protection,
    IOptions<EmailConfirmationTokenOptions> options, ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger);
