namespace NoName_Hotel.Domain.Entities.Models;

// A singleton, seeded by migration. ActivatedAt is an irreversible policy boundary,
// not a timestamp used to guess which users are legacy accounts.
public sealed class EmailVerificationState
{
    public int Id { get; set; } = 1;
    public DateTime? ActivatedAt { get; set; }
    public int LegacyAccountsConfirmed { get; set; }
    public DateTime DayStart { get; set; }
    public int DailyAttempts { get; set; }
    public DateTime MonthStart { get; set; }
    public int MonthlyAttempts { get; set; }
    public DateTime NextSendAt { get; set; }
}

public sealed class AccountEmailThrottle
{
    public string UserId { get; set; } = "";
    public string Purpose { get; set; } = "";
    public DateTime NextAllowedAt { get; set; }
    public DateTime WindowStart { get; set; }
    public int Attempts { get; set; }
}
