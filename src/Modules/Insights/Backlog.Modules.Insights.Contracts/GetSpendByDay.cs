namespace Backlog.Modules.Insights.Contracts;

/// <summary>This month's AI spend day by day.</summary>
public static class GetSpendByDay
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    public sealed record Query;
}
