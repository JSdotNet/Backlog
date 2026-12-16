namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// Where new work was asked for on the chart: the weeks, and the band and lane of the
/// row a double-click or a drag landed on, which the editor opens on instead of its defaults.
/// </summary>
/// <param name="Start">The first day of the week under the pointer.</param>
/// <param name="Repository">The band's repository alias, or null for a row no
/// repository's band holds — the milestones band.</param>
/// <param name="Lane">The row's lane, or null for the lane new work takes anyway.</param>
/// <param name="End">The last day a drag across the row covered, or null for a
/// double-click, which leaves the editor's own default length.</param>
public sealed record RoadmapItemPlacement(DateOnly Start, string? Repository, string? Lane, DateOnly? End = null);
