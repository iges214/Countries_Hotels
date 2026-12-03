using System.Net;
using NoName_Hotel.Domain;

namespace NoName_Hotel.Application.Services.AuthServices;

public static class PasswordRecoveryTemplate
{
    public static (string Subject, string Text, string Html) Create(string code)
    {
        var brand = HotelBrand.Name;
        var text = $"{brand}\n\nYour password recovery code is: {code}\n\nEnter it on the recovery screen. It expires in 10 minutes and can be used once. Never share this code. A new code replaces your previous code.\n\nIf you did not request a password reset, ignore this email. Your password has not changed.";
        var html = $"""
            <!doctype html><html lang="en"><body style="margin:0;background:#f7f4ed;color:#163b31;font-family:Arial,sans-serif">
            <table role="presentation" width="100%"><tr><td style="padding:32px 16px"><table role="presentation" style="max-width:580px;margin:auto;background:#fff;width:100%">
            <tr><td style="padding:28px;background:#163b31;color:#fff;font-size:22px">{WebUtility.HtmlEncode(brand)}</td></tr>
            <tr><td style="padding:32px"><h1 style="font-size:28px">Let’s get you back in.</h1><p>Use this code to recover your IGES account:</p>
            <p style="font-size:34px;letter-spacing:8px;font-weight:bold;color:#946b32">{code}</p>
            <p>This code expires in <strong>10 minutes</strong> and can be used once. Enter it on the recovery screen. A new code replaces your previous code.</p>
            <p>Never share this code. IGES staff will not ask you for it.</p><hr style="border:0;border-top:1px solid #e5e1d8">
            <p style="font-size:13px">If you did not request a password reset, ignore this email. Your password has not changed.</p></td></tr></table></td></tr></table></body></html>
            """;
        return ($"Your password recovery code for {brand}", text, html);
    }
}
