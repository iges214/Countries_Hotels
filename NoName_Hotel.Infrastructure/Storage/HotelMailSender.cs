using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;

namespace NoName_Hotel.Infrastructure.Storage;

public sealed class HotelMailSender(IConfiguration configuration, ResendMailClient resend, IEmailVerificationStore verification) : IHotelMailSender
{
    private bool UsesResend => string.Equals(configuration["HotelMail:Provider"], "Resend", StringComparison.OrdinalIgnoreCase);
    public bool IsConfigured => UsesResend ? resend.IsConfigured :
        (string.IsNullOrWhiteSpace(configuration["HotelMail:Provider"]) || string.Equals(configuration["HotelMail:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        && !string.IsNullOrWhiteSpace(configuration["HotelMail:Host"]) && !string.IsNullOrWhiteSpace(configuration["HotelMail:From"]);

    public Task SendHtmlAsync(string recipient, string subject, string text, string html, CancellationToken cancellationToken) =>
        SendMessageAsync(recipient, subject, text, null, cancellationToken, html);

    public async Task SendReplyAsync(string recipient, string subject, string body, string? replyTo, CancellationToken cancellationToken)
        => await SendMessageAsync(recipient, "Re: " + subject, body, replyTo, cancellationToken);

    public Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken) =>
        SendMessageAsync(recipient, subject, body, null, cancellationToken);

    private async Task SendMessageAsync(string recipient, string subject, string body, string? replyTo, CancellationToken cancellationToken, string? html = null)
    {
        if (!IsConfigured) throw new InvalidOperationException("Hotel email delivery is not configured.");
        if (!await verification.ReserveGlobalEmailAsync(cancellationToken))
            throw new InvalidOperationException("Hotel email sending budget is temporarily exhausted.");
        if (UsesResend)
        {
            await resend.SendAsync(recipient, subject, body, html, replyTo, cancellationToken);
            return;
        }
        using var client = new SmtpClient(configuration["HotelMail:Host"], configuration.GetValue("HotelMail:Port", 587))
        {
            EnableSsl = configuration.GetValue("HotelMail:EnableSsl", true),
            Timeout = 20000
        };
        if (!string.IsNullOrWhiteSpace(configuration["HotelMail:Username"]))
            client.Credentials = new NetworkCredential(configuration["HotelMail:Username"], configuration["HotelMail:Password"]);
        using var message = new MailMessage(configuration["HotelMail:From"]!, recipient) { Subject = subject.Replace('\r', ' ').Replace('\n', ' '), Body = body };
        if (html is not null)
        {
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(body, null, "text/plain"));
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, null, "text/html"));
        }
        if (!string.IsNullOrWhiteSpace(replyTo)) message.ReplyToList.Add(replyTo);
        await client.SendMailAsync(message, cancellationToken);
    }
}
