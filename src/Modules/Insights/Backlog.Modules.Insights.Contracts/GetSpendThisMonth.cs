namespace Backlog.Modules.Insights.Contracts;

/// <summary>What the AI providers have cost this month.</summary>
public static class GetSpendThisMonth
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    public sealed record Query;
}
