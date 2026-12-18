namespace Backlog.UI.Components.Roadmap;

/// <summary>
/// A band of rows down the left of <see cref="RoadmapTimeline"/>, and the one place a
/// colour is chosen for everything in it. What a group <em>is</em> stays the caller's:
/// the timeline holds groups in the order handed and draws the rows under each.
/// </summary>
/// <param name="Id">Unique within the plan.</param>
/// <param name="Title">The label on the band.</param>
/// <param name="Rows">The rows inside it, in drawing order; a group with no rows is left out.</param>
/// <param name="Color">Any CSS colour everything in the group is tinted from, or null for a
/// neutral band. The caller's, so the library grows no second palette
/// (.devbook/design/color-scheme.md#chart-roles).</param>
/// <param name="ContentRows">How many rows the band needs for its name and the timeline's
/// <c>GroupContent</c>, or 0 for none; its first named row starts no higher. Rows, not a
/// height, so sidebar and track stay level row for row.</param>
/// <param name="Unnamed">The band shows no label of its own; <paramref name="Title"/> still
/// names it to assistive technology.</param>
/// <param name="Archived">The band is history: drawn greyed whatever
/// <paramref name="Color"/> says, tagged Archived in words, and every row says so to
/// assistive technology.</param>
public sealed record RoadmapGroup(
    string Id,
    string Title,
    IReadOnlyList<RoadmapRow> Rows,
    string? Color = null,
    int ContentRows = 0,
    bool Unnamed = false,
    bool Archived = false)
{
    public IReadOnlyList<RoadmapRow> RowList => Rows ?? [];
}

/// <summary>One line of the timeline: a name on the left, and a track to its
/// right that things are placed on by date.</summary>
/// <param name="Id">Unique across the whole plan, not just within the group —
/// a bar names the row it sits on and nothing else disambiguates it.</param>
/// <param name="Title">The label on the left.</param>
/// <param name="Kind">Whether the row carries bars or point markers. The
/// distinction is not cosmetic: a bar can be dragged onto a row of bars and must
/// not be dragged onto a row of milestones, because a milestone row has no
/// duration to give it.</param>
public sealed record RoadmapRow(
    string Id,
    string Title,
    RoadmapRowKind Kind = RoadmapRowKind.Bars);

/// <summary>What a row holds.</summary>
public enum RoadmapRowKind
{
    /// <summary>Spans with a start and an end.</summary>
    Bars,

    /// <summary>Points in time.</summary>
    Milestones
}

/// <summary>
/// One filterable fact about a bar, as a name and a value. The filter bar is built from
/// the facet names the bars carry, so the timeline never learns a caller's words. A bar
/// may carry a name more than once, and matches when any of its values does.
/// </summary>
/// <param name="Name">What kind of fact it is, exactly as it will be labelled.</param>
/// <param name="Value">The value, exactly as it will be offered as a choice.</param>
public sealed record RoadmapFacet(string Name, string Value);
