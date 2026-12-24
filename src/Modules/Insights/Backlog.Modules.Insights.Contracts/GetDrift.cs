namespace Backlog.Modules.Insights.Contracts;

/// <summary>Where a scope's devbooks and code drifted apart, and the issues open about it.</summary>
public static class GetDrift
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
