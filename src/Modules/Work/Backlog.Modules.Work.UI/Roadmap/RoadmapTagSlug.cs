using Backlog.Modules.Work.Abstractions.Plans;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// Derives a tag slug from a title, for the editor to pre-fill the Tag field with.
/// </summary>
/// <remarks>
/// <see cref="RoadmapShelf.SlugOf"/> restates the module's <c>PlanningTag.From</c>, which the UI
/// cannot reach; the save re-normalizes, so keep the two identical.
/// Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-tag-is-lowercase-kebab-case
/// </remarks>
internal static class RoadmapTagSlug
{
    public static string From(string? title) => RoadmapShelf.SlugOf(title);
}
