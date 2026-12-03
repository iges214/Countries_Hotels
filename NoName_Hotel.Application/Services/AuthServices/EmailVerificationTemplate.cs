using System.Globalization;
using System.Net;
using NoName_Hotel.Domain;

namespace NoName_Hotel.Application.Services.AuthServices;

public static class EmailVerificationTemplate
{
    public static (string Subject, string Text, string Html) Create(string firstName, string url, int lifetimeHours)
    {
        var brand = HotelBrand.Name;
        var hours = lifetimeHours.ToString(CultureInfo.InvariantCulture);
        var text = $"Welcome to {brand}, {firstName}!\n\nYou received this email because an account was created using this address. Confirm your email to sign in and manage your stays.\n\n{url}\n\nThis link expires {hours} hours after it was requested. Open it, then select Verify email to confirm.\n\nIf you did not create this account, ignore this email. Your address will not be verified.";
        var html = $"""
            <!doctype html><html lang="en"><body style="margin:0;background:#f7f4ed;color:#163b31;font-family:Arial,sans-serif">
            <table role="presentation" width="100%"><tr><td style="padding:32px 16px"><table role="presentation" style="max-width:580px;margin:auto;background:#fff;width:100%">
            <tr><td style="padding:28px;background:#163b31;color:#fff;font-size:22px">{WebUtility.HtmlEncode(brand)}</td></tr>
            <tr><td style="padding:32px"><h1 style="font-size:28px">A warmer welcome starts here.</h1>
            <p>Welcome, {WebUtility.HtmlEncode(firstName)}.</p><p>An account was created using this email address. Please confirm it to sign in and manage your stays with {WebUtility.HtmlEncode(brand)}.</p>
            <p style="margin:30px 0"><a href="{WebUtility.HtmlEncode(url)}" style="display:inline-block;background:#ae8143;color:#061c16;padding:16px 24px;text-decoration:none;font-weight:bold">Verify your email</a></p>
            <p>This link expires {hours} hours after it was requested. After opening the link, select <strong>Verify email</strong> on our website.</p>
            <p>If the button does not work, copy this link into your browser:</p><p style="word-break:break-all"><a href="{WebUtility.HtmlEncode(url)}">{WebUtility.HtmlEncode(url)}</a></p>
            <hr style="border:0;border-top:1px solid #e5e1d8"><p style="font-size:13px">If you did not create this account, you can ignore this email. Your address will not be verified.</p>
            </td></tr></table></td></tr></table></body></html>
            """;
        return ($"Verify your email for {brand}", text, html);
    }
}
