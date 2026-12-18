namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>
/// Whether a source can answer at all, and — when it cannot — why, in words fit
/// to put on screen.
/// Unavailable is not an error: a provider is asked this before data, and the reason lets
/// a part explain itself rather than show a zero.
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-a-missing-figure-is-not-drawn-as-zero</remarks>
public sealed record InsightAvailability(bool IsAvailable, string Reason)
{
    public static InsightAvailability Available { get; } = new(true, string.Empty);

    public static InsightAvailability Unavailable(string reason) => new(false, reason);
}

/// <summary>
/// An amount exactly as the provider reported it, with the currency it named.
/// Never converted and never rescaled. Apart from the metrics library's type of the same
/// shape, so this contract does not drag a UI library into its consumers.
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-each-providers-spend-stands-alone</remarks>
public sealed record InsightsMoney(decimal Amount, string Currency)
{
    public static InsightsMoney Zero(string currency) => new(0m, currency);

    /// <summary>
    /// Adds two amounts of the same currency. Throws on a mismatch rather than
    /// picking one, because there is no exchange rate in this product and a
    /// silently wrong total is the failure mode worth being loud about.
    /// </summary>
    public static InsightsMoney operator +(InsightsMoney left, InsightsMoney right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (!string.Equals(left.Currency, right.Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Cannot add {left.Currency} to {right.Currency}: Backlog holds no exchange rate, so mixed "
                + "currencies are reported side by side rather than summed.");
        }

        return new InsightsMoney(left.Amount + right.Amount, left.Currency);
    }

    /// <summary>This amount as the Insights view writes one; see the static overload.</summary>
    public string Format() => Format(Amount, Currency);

    /// <summary>
    /// An amount as every Insights surface writes one - the headline, the cards, the
    /// brief and Needs you alike: the currency's sign before it where it has a common one
    /// (€, $, £), its code after it otherwise; whole from a hundred up or when there are
    /// no cents, to the cent below that. One format, because a tab that said "€23.28" in
    /// its headline and "23.28 EUR" on the card under it read as two figures.
    /// </summary>
    public static string Format(decimal amount, string currency)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var figure = amount >= 100m || amount == decimal.Truncate(amount)
            ? Math.Round(amount, MidpointRounding.AwayFromZero).ToString("N0", culture)
            : amount.ToString("N2", culture);

        return (currency ?? string.Empty).ToUpperInvariant() switch
        {
            "EUR" => "€" + figure,
            "USD" => "$" + figure,
            "GBP" => "£" + figure,
            "" => figure,
            _ => $"{figure} {currency}"
        };
    }
}

/// <summary>One bucket of a series — a week, a day, or a month — and its value.</summary>
public sealed record InsightPoint(string Label, decimal Value);

/// <summary>One row of a breakdown — a model, a provider — with whatever
/// measures the source reported. A null is "not reported", which is a different
/// fact from zero and is displayed differently.</summary>
public sealed record InsightRow(string Name, long? Tokens = null, InsightsMoney? Cost = null, string? Detail = null)
{
    /// <summary>Input tokens, or null when the source does not split tokens by
    /// direction.</summary>
    public long? InputTokens { get; init; }

    /// <summary>Output tokens, or null when the source does not split tokens by
    /// direction.</summary>
    public long? OutputTokens { get; init; }
}
