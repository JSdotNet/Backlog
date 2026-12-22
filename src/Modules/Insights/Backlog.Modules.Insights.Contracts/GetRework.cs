namespace Backlog.Modules.Insights.Contracts;

/// <summary>How much of a scope's merged work was reworked.</summary>
public static class GetRework
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
