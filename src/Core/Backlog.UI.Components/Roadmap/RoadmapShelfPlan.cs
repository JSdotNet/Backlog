namespace Backlog.UI.Components.Roadmap;

/// <summary>
/// One plan offered on <see cref="RoadmapPlanShelf"/>: work that exists and has no place
/// on the timeline yet. Numbers, not a caller's sentence, so every host and the
/// storybook say the same; the shelf writes the words.
/// </summary>
/// <param name="Tag">The plan's tag, bare; drawn with the plan sigil, and a row's key.</param>
/// <param name="Repositories">Where its work is filed, by the repository names a reader knows.</param>
/// <param name="TaskCount">How many pieces of work it holds.</param>
/// <param name="TotalEffort">The effort they registered, summed.</param>
/// <param name="UnestimatedCount">How many registered none, said apart so the total never
/// reads as the whole plan's size.</param>
/// <param name="Parts">The same figures per repository, one line each, for a plan filed in
/// more than one.</param>
public sealed record RoadmapShelfPlan(
    string Tag,
    IReadOnlyList<string> Repositories,
    int TaskCount,
    int TotalEffort,
    int UnestimatedCount,
    IReadOnlyList<RoadmapShelfPart>? Parts = null)
{
    public IReadOnlyList<RoadmapShelfPart> PartList => Parts ?? [];

    /// <summary>How much work, and how big — without where.</summary>
    public string Totals => RoadmapShelfPart.Figures(TaskCount, TotalEffort, UnestimatedCount);

    /// <summary>The line under the tag: how much work, how big, and where.</summary>
    public string Summary =>
        Repositories.Count > 0 ? $"{Totals} · {string.Join(", ", Repositories)}" : Totals;
}

/// <summary>One repository's share of a <see cref="RoadmapShelfPlan"/>.</summary>
public sealed record RoadmapShelfPart(
    string Repository,
    int TaskCount,
    int TotalEffort,
    int UnestimatedCount)
{
    public string Totals => Figures(TaskCount, TotalEffort, UnestimatedCount);

    internal static string Figures(int tasks, int effort, int unestimated)
    {
        var parts = new List<string>
        {
            tasks == 1 ? "1 task" : $"{tasks} tasks",
            effort == 1 ? "1 point" : $"{effort} points"
        };

        if (unestimated > 0) parts.Add($"{unestimated} unestimated");

        return string.Join(" · ", parts);
    }
}
