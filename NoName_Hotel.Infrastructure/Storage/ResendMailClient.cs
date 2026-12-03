using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace NoName_Hotel.Infrastructure.Storage;

public sealed class ResendMailClient(HttpClient client, IConfiguration configuration, ILogger<ResendMailClient> logger)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Resend:ApiKey"])
        && MailAddress.TryCreate(configuration["Resend:From"], out var sender)
        && sender.Host.Equals(configuration["Resend:SendingDomain"] ?? "igeshotel.online", StringComparison.OrdinalIgnoreCase);

    public async Task SendAsync(string recipient, string subject, string text, string? html, string? replyTo,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new InvalidOperationException("Resend sender configuration is missing or its domain does not match.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuration["Resend:ApiKey"]);
        // No automatic retry: timeout may mean the provider accepted the original message.
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var body = new Dictionary<string, object?>
        {
            ["from"] = configuration["Resend:From"], ["to"] = new[] { recipient },
            ["subject"] = subject.Replace('\r', ' ').Replace('\n', ' '), ["text"] = text
        };
        if (html is not null) body["html"] = html;
        if (!string.IsNullOrWhiteSpace(replyTo)) body["reply_to"] = replyTo;
        request.Content = JsonContent.Create(body);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                // Provider error bodies can echo recipients/content. Never log or propagate them.
                logger.LogWarning("Resend submission rejected with HTTP {Status}", (int)response.StatusCode);
                throw new InvalidOperationException("The email provider did not accept the submission.");
            }
            // Bound the response without buffering an arbitrary provider response into memory.
            var bytes = new byte[4097];
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var length = 0;
            while (length < bytes.Length)
            {
                var read = await stream.ReadAsync(bytes.AsMemory(length), timeout.Token);
                if (read == 0) break;
                length += read;
            }
            if (length > 4096) throw new JsonException();
            using var receipt = JsonDocument.Parse(bytes.AsMemory(0, length));
            if (!receipt.RootElement.TryGetProperty("id", out var id) || !Guid.TryParse(id.GetString(), out var messageId))
                throw new JsonException();
            logger.LogInformation("Resend accepted email submission {MessageId}; recipient delivery is not confirmed", messageId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The email submission timed out; acceptance is uncertain.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            throw new InvalidOperationException("Email submission acceptance could not be confirmed.");
        }
    }
}
