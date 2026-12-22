namespace Backlog.Modules.Insights.Contracts;

/// <summary>The assistant sessions of a scope, what they produced and when they overlapped.</summary>
public static class GetAssistantSessions
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
