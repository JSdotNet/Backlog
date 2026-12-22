namespace Backlog.Modules.Insights.Contracts;

/// <summary>The plans of a scope and how far each has come.</summary>
public static class GetPlanOutlook
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
