namespace Backlog.Modules.Insights.Contracts;

/// <summary>The productivity score for a scope, part by part.</summary>
public static class GetProductivityScore
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
