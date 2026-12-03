using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NoName_Hotel.Infrastructure.Storage;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class ResendMailClientTests
{
    [Fact]
    public async Task Sends_one_bounded_authenticated_request_with_both_bodies_and_reports_only_acceptance()
    {
        var handler = new Handler(HttpStatusCode.OK, "{\"id\":\"18a66483-9d3e-4d96-a1f3-92ad367a1da2\"}");
        var logs = new Logs();
        using var http = new HttpClient(handler);
        var client = new ResendMailClient(http, Config(), logs);
        Assert.True(client.IsConfigured);
        await client.SendAsync("guest@example.test", "Subject\r\nheader", "plain secret link", "<p>html</p>", "reply@example.test", default);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("https://api.resend.com/emails", handler.Url);
        Assert.Equal("Bearer test-only-fake-key", handler.Authorization);
        Assert.True(Guid.TryParse(handler.Idempotency, out _));
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("Subject  header", body.RootElement.GetProperty("subject").GetString());
        Assert.Equal("plain secret link", body.RootElement.GetProperty("text").GetString());
        Assert.Equal("<p>html</p>", body.RootElement.GetProperty("html").GetString());
        Assert.Equal("reply@example.test", body.RootElement.GetProperty("reply_to").GetString());
        Assert.Contains(logs.Messages, text => text.Contains("accepted") && text.Contains("not confirmed"));
        Assert.DoesNotContain(logs.Messages, text => text.Contains("secret") || text.Contains("guest@example.test") || text.Contains("fake-key"));
    }

    [Theory]
    [InlineData(429, "token-and-recipient-must-not-leak")]
    [InlineData(500, "token-and-recipient-must-not-leak")]
    [InlineData(200, "not-json")]
    [InlineData(200, "{\"id\":\"not-a-receipt\"}")]
    [InlineData(302, "redirect")]
    public async Task Failures_are_sanitized_and_never_automatically_retried(int status, string content)
    {
        var handler = new Handler((HttpStatusCode)status, content);
        var logs = new Logs();
        using var http = new HttpClient(handler);
        var client = new ResendMailClient(http, Config(), logs);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendAsync("guest@example.test", "Subject", "secret-link", null, null, default));
        Assert.DoesNotContain(content, error.Message);
        Assert.DoesNotContain(logs.Messages, text => text.Contains("secret") || text.Contains("guest@example.test"));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Caller_cancellation_is_preserved_but_provider_timeout_is_sanitized()
    {
        var handler = new Handler(HttpStatusCode.OK, "") { Cancel = true };
        using var http = new HttpClient(handler);
        var client = new ResendMailClient(http, Config(), new Logs());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendAsync("a@example.test", "S", "B", null, null, default));
        Assert.Contains("timed out", error.Message);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync("a@example.test", "S", "B", null, null, cancellation.Token));
    }

    [Theory]
    [InlineData("no-reply@igeshotel.com", false)]
    [InlineData("IGES <no-reply@igeshotel.online>", true)]
    [InlineData("invalid", false)]
    public void Sending_domain_is_explicit_and_dot_com_is_not_silently_accepted(string from, bool expected)
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.OK, ""));
        Assert.Equal(expected, new ResendMailClient(http, Config(from), new Logs()).IsConfigured);
    }

    private static IConfiguration Config(string from = "IGES <no-reply@igeshotel.online>") => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Resend:ApiKey"] = "test-only-fake-key", ["Resend:From"] = from, ["Resend:SendingDomain"] = "igeshotel.online" }).Build();

    private sealed class Handler(HttpStatusCode status, string content) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool Cancel { get; init; }
        public string? Body, Url, Authorization, Idempotency;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (Cancel) throw new TaskCanceledException();
            Url = request.RequestUri!.AbsoluteUri; Authorization = request.Headers.Authorization!.ToString();
            Idempotency = request.Headers.GetValues("Idempotency-Key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new(status) { Content = new StringContent(content) };
        }
    }

    private sealed class Logs : ILogger<ResendMailClient>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
