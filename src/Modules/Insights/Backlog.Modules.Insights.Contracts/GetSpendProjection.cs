namespace Backlog.Modules.Insights.Contracts;

/// <summary>Where this month's AI spend is heading against the budget.</summary>
public static class GetSpendProjection
{
    /// <summary>The request a part of the Insights surface sends; it carries nothing.</summary>
    public sealed record Query;
}
