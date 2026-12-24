namespace Backlog.Modules.Insights.Contracts;

/// <summary>This month's AI spend by model.</summary>
public static class GetSpendByModel
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    public sealed record Query;
}
