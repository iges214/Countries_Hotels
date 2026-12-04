namespace NoName_Hotel.Domain.Finance;

/// <summary>NGN only. Persistence uses decimal(18,2); provider amounts use integer kobo.</summary>
public readonly record struct Money
{
    public const decimal Maximum = 9999999999999999.99m;
    public decimal Amount { get; }
    public string Currency { get; }
    public long MinorUnits => checked((long)(Amount * 100m));
    public Money(decimal amount, string currency = "NGN")
    {
        if (currency != "NGN") throw new ArgumentException("Only NGN financial accounting is currently supported.", nameof(currency));
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(amount) > Maximum) throw new ArgumentOutOfRangeException(nameof(amount));
        Amount = amount; Currency = currency;
    }
    public static Money FromMinorUnits(long kobo) => new(kobo / 100m);
    public Money RequirePositive() => Amount > 0 ? this : throw new ArgumentOutOfRangeException(nameof(Amount), "A positive amount is required.");
    public static void RequireExactPositive(decimal amount, string currency)
    {
        var money = new Money(amount, currency).RequirePositive();
        if (money.Amount != amount) throw new ArgumentException("Persisted money must have at most two decimal places.");
    }

    /// <summary>Largest remainder, with stable item-ID ordering to resolve ties. No excess disappears.</summary>
    public IReadOnlyDictionary<Guid, Money> Distribute(IReadOnlyDictionary<Guid, decimal> weights)
    {
        RequirePositive();
        if (weights.Count == 0 || weights.Keys.Any(k => k == Guid.Empty) || weights.Values.Any(w => w < 0) || weights.Values.Sum() <= 0)
            throw new ArgumentException("Supply distinct item identities and nonnegative weights with a positive sum.");
        var sum = weights.Values.Sum();
        var units = MinorUnits;
        var parts = weights.Select(p => (p.Key, Exact: units * (p.Value / sum)))
            .Select(p => (p.Key, Units: (long)decimal.Floor(p.Exact), Remainder: p.Exact - decimal.Floor(p.Exact)))
            .OrderByDescending(p => p.Remainder).ThenBy(p => p.Key).ToArray();
        var residual = MinorUnits - parts.Sum(p => p.Units);
        return parts.Select((p, i) => (p.Key, Value: FromMinorUnits(p.Units + (i < residual ? 1 : 0))))
            .ToDictionary(p => p.Key, p => p.Value);
    }
}

public readonly record struct Percentage
{
    public int BasisPoints { get; }
    public Percentage(int basisPoints)
    {
        if (basisPoints is < 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(basisPoints));
        BasisPoints = basisPoints;
    }
    public Money Of(Money value) => new(value.Amount * BasisPoints / 10000m, value.Currency);
}
