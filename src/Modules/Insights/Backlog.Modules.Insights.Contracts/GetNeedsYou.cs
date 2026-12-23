namespace Backlog.Modules.Insights.Contracts;

/// <summary>What needs the person in a scope, judged across drift, productivity, cost and the roadmap.</summary>
public static class GetNeedsYou
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
