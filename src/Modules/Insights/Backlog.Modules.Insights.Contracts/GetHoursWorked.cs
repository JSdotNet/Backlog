namespace Backlog.Modules.Insights.Contracts;

/// <summary>The hours a scope's agents worked, by day and hour.</summary>
public static class GetHoursWorked
{
    /// <summary>The request a part of the Insights surface sends.</summary>
    /// <param name="Scope">The repository, window and machine the part shows.</param>
    public sealed record Query(InsightsScope Scope);
}
