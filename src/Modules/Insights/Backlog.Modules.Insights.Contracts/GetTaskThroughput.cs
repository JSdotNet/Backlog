namespace Backlog.Modules.Insights.Contracts;

/// <summary>The tasks a scope finished and the points they carried.</summary>
public static class GetTaskThroughput
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
