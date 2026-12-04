using System.Text.Json;
using System.Text.RegularExpressions;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Application.Services;

public static partial class FinancialAudit
{
    // Only typed financial metadata is accepted, never arbitrary provider responses or request bodies.
    private static readonly HashSet<string> Keys = ["amount", "currency", "status", "permission", "version", "simulated", "operationId", "requestId"];
    public static string Values(IReadOnlyDictionary<string, object?> values) => JsonSerializer.Serialize(values
        .ToDictionary(p => p.Key, p => Keys.Contains(p.Key) && IsSafe(p.Key, p.Value) ? p.Value : "[redacted]"));
    private static bool IsSafe(string key, object? value) => value is null or bool or int or long or decimal or Guid or Enum
        || key == "currency" && value is string currency && currency == "NGN";
    public static string RedactSerializedValues(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        if (parsed.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Audit values must be a typed object.");
        return Values(parsed.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind switch
        {
            JsonValueKind.Number => (object?)p.Value.GetDecimal(),
            JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null,
            JsonValueKind.String when Guid.TryParse(p.Value.GetString(), out var id) => id,
            JsonValueKind.String => p.Value.GetString(), _ => "[redacted]"
        }));
    }
    public static string Reason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000) throw new ArgumentException("A documented reason of at most 1000 characters is required.");
        return SensitiveText().Replace(reason, "[redacted]");
    }
    [GeneratedRegex(@"https?://\S+|\b(?:AUTH_|sk_|pk_|whsec_)[A-Za-z0-9_-]+|\b\d(?:[ -]?\d){12,18}\b|\b(?:password|token|secret|otp|cvv|pin)\s*[:=]\s*\S+", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveText();

    public static FinancialAuditEvent Create(int branch, string actor, FinancialAuditAction action, string entityType,
        string entityId, string correlation, DateTimeOffset at, string reason, IReadOnlyDictionary<string, object?>? values = null) =>
        new() { HotelId = branch, ActorId = actor, ActorType = FinancialActorType.Account, Action = action,
            EntityType = entityType, EntityId = entityId, CorrelationId = correlation, OccurredAtUtc = at,
            Reason = Reason(reason), NewValues = Values(values ?? new Dictionary<string, object?>()) };
}
