namespace Backlog.Modules.Insights.Contracts;

/// <summary>The productivity headline for a scope: pull requests merged, their size and the trend beside the last period.</summary>
public static class GetProductivityHeadline
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
