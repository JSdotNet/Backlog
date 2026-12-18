namespace Backlog.UI.Components.Roadmap;

/// <summary>
/// A span of work on the timeline: what it is, which row it sits on, and the two
/// dates that decide where it starts and how wide it is. A state drawn only as a glyph,
/// chip or outline is hidden from a screen reader, so a caller says it in
/// <paramref name="Detail"/> too.
/// </summary>
/// <remarks>Rules: .devbook/design/interaction-guidelines.md#timelines-and-roadmaps</remarks>
/// <param name="Id">Unique across the plan; dependencies and every callback name a bar by this.</param>
/// <param name="RowId">The row it belongs on; a bar naming no row of the plan is left out.</param>
/// <param name="Title">The label written along the bar.</param>
/// <param name="Start">First day, inclusive.</param>
/// <param name="End">Last day, inclusive, so a one-day item still has width.</param>
/// <param name="Shade">How light the bar is drawn against its group's colour, 0 through 3:
/// the caller's choice, to separate abutting bars it wants read as a set.</param>
/// <param name="Facets">What the bar can be filtered on; see <see cref="RoadmapFacet"/>.</param>
/// <param name="Detail">More for the tooltip and the accessible name, one fact to a line,
/// listed under the title and dates; never drawn on the bar itself.</param>
/// <param name="Locked">Whether the bar refuses to be moved or resized even when the
/// timeline allows it.</param>
/// <param name="Steps">The pieces of work the bar stands for, in drawing order: it expands
/// into them and fills with done over total effort while collapsed. Null or empty is none
/// (.devbook/domain/work/requirements.plan.md#requirement-the-bar-fills-with-the-effort-done).</param>
/// <param name="EndResizable">Whether a <paramref name="Locked"/> bar still lets its end,
/// and only its end, be resized: a start that is a fact, an end a prediction. Ignored
/// on a bar that is not locked.</param>
/// <param name="Tentative">Whether the bar is intent alone, nothing set up to carry it out
/// yet; drawn as an outline.</param>
/// <param name="Overdue">Whether its window has passed with its work open: an alert in the
/// error tone, its line first in <paramref name="Detail"/>
/// (.devbook/domain/work/requirements.plan.md#requirement-a-bar-whose-window-ended-with-its-work-open-is-drawn-as-an-alert).</param>
/// <param name="Done">Whether the bar's work is over: the done tone and a tick.</param>
/// <param name="Action">The one thing the bar offers to be done to it in place, or null;
/// drawn only while the timeline listens (<c>RoadmapTimeline.OnBarAction</c>).</param>
/// <param name="Waiting">Whether its work waits on something the host asked for, such as a
/// queued session: a queue glyph in the bar's ink, its line after any overdue one.</param>
/// <param name="PartOf">An opaque key shared by the bars that draw one piece of work as
/// several, marked while one is traced; null for a bar that is the whole of its work
/// (.devbook/domain/work/requirements.plan.md#requirement-pointing-at-one-part-marks-its-siblings).</param>
/// <param name="PartIndex">Which part this is, from 1; read only while
/// <paramref name="PartCount"/> is more than one.</param>
/// <param name="PartCount">How many parts the work is drawn as, undrawn ones included; more
/// than one draws an "N/M" chip (.devbook/domain/work/requirements.plan.md#requirement-each-part-says-which-part-it-is).</param>
/// <param name="Mark">A short chip tying the bar to something drawn elsewhere, such as the
/// goal that holds it; null for none.</param>
/// <param name="Warning">What wants attention on the bar, in words, or null: a warning chip
/// and heavier frame, not the error tone — held back or at risk, not late
/// (.devbook/domain/work/requirements.plan.md#requirement-a-plan-an-open-impediment-holds-back-carries-its-warning).</param>
/// <param name="WarningInWords">Whether the chip reads the <paramref name="Warning"/> words
/// on a pill rather than the ⚠ glyph, for a standing such as a goal At risk
/// (.devbook/domain/work/requirements.plan.md#requirement-a-goal-at-risk-carries-a-chip-that-says-so-in-words).</param>
public sealed record RoadmapBar(
    string Id,
    string RowId,
    string Title,
    DateOnly Start,
    DateOnly End,
    int Shade = 0,
    IReadOnlyList<RoadmapFacet>? Facets = null,
    string? Detail = null,
    bool Locked = false,
    IReadOnlyList<RoadmapStep>? Steps = null,
    bool EndResizable = false,
    bool Tentative = false,
    bool Overdue = false,
    bool Done = false,
    RoadmapBarAction? Action = null,
    bool Waiting = false,
    string? PartOf = null,
    int PartIndex = 1,
    int PartCount = 1,
    RoadmapBarMark? Mark = null,
    string? Warning = null,
    bool WarningInWords = false)
{
    /// <summary>Whether the bar is one of several parts of one piece of work, so it
    /// carries the part chip.</summary>
    public bool IsPart => PartCount > 1;

    /// <summary>The chip's text, "N/M", with the index held inside the count so a
    /// caller's slip never draws "3/2".</summary>
    public string PartLabel => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{Math.Clamp(PartIndex, 1, Math.Max(1, PartCount))}/{PartCount}");

    public IReadOnlyList<RoadmapFacet> FacetList => Facets ?? [];

    public IReadOnlyList<RoadmapStep> StepList => Steps ?? [];

    public bool HasSteps => StepList.Count > 0;

    /// <summary>The effort every estimated step registered, summed.</summary>
    public int TotalEffort => StepList.Where(step => step.IsEstimated).Sum(step => step.Effort!.Value);

    /// <summary>The effort registered by the steps that are done. A finished step
    /// with no estimate adds nothing here; it is counted in
    /// <see cref="UnestimatedCount"/> instead, so the fill never reads as further
    /// along than the work is.</summary>
    public int DoneEffort => StepList.Where(step => step.IsDone && step.IsEstimated).Sum(step => step.Effort!.Value);

    /// <summary>How many steps registered no estimate — the figure the fill is not
    /// allowed to hide.</summary>
    public int UnestimatedCount => StepList.Count(step => !step.IsEstimated);

    /// <summary>How much of the bar the progress fill covers, 0 to 1. Zero when
    /// nothing is estimated: there is no total to be a share of.</summary>
    public double DoneShare => TotalEffort <= 0 ? 0 : Math.Clamp((double)DoneEffort / TotalEffort, 0, 1);

    /// <summary>How many days the bar covers, counting both ends. Never less
    /// than one: a bar whose end precedes its start is a caller's mistake, and
    /// collapsing it to a single day says so more usefully than drawing it
    /// backwards.</summary>
    public int Days => Math.Max(1, End.DayNumber - Start.DayNumber + 1);

    /// <summary>The shade clamped into the range the stylesheet actually
    /// defines, so an out-of-range value falls back to the base tint rather than
    /// producing a class nothing styles.</summary>
    public int ShadeStep => Math.Clamp(Shade, 0, 3);
}

/// <summary>A bar's mark: the chip's text, and the words its tooltip gives.</summary>
/// <param name="Text">What the chip shows — a glyph and a number, kept short.</param>
/// <param name="Title">What it stands for, as the chip's tooltip.</param>
public sealed record RoadmapBarMark(string Text, string Title);

/// <summary>
/// A point in time on a milestones row — a launch, a freeze, a board meeting. Not a
/// one-day <see cref="RoadmapBar"/>: it has no duration to drag and is drawn as a glyph.
/// </summary>
/// <param name="Id">Unique across the plan; a dependency may name a milestone as it names a bar.</param>
/// <param name="RowId">The row it sits on.</param>
/// <param name="Title">The label beside the glyph.</param>
/// <param name="On">The day it falls on.</param>
/// <param name="Marker">Which glyph: kinds differ by shape, not colour alone.</param>
/// <param name="Detail">More for the tooltip and accessible name, read as
/// <see cref="RoadmapBar"/>'s detail is.</param>
/// <param name="Line">Whether a rule is drawn down the whole chart at this date, for a
/// date the whole plan is read against.</param>
/// <param name="Bands">The groups a rule is drawn down at this date, each first row to last;
/// a group not drawn rules nothing. Ignored when <paramref name="Line"/> is set.</param>
public sealed record RoadmapMilestone(
    string Id,
    string RowId,
    string Title,
    DateOnly On,
    RoadmapMarker Marker = RoadmapMarker.Diamond,
    string? Detail = null,
    bool Line = false,
    IReadOnlyList<string>? Bands = null);

/// <summary>Which glyph a milestone is drawn as.</summary>
public enum RoadmapMarker
{
    Diamond,
    Star,
    Square
}

/// <summary>
/// A dependency: <paramref name="FromId"/> has to land before <paramref name="ToId"/>
/// can. Either end may name a bar or a milestone; a link whose end is missing or
/// filtered out of view is dropped.
/// </summary>
/// <remarks>Rule: .devbook/design/interaction-guidelines.md#timelines-and-roadmaps (Dependencies)</remarks>
/// <param name="FromId">The thing that must happen first.</param>
/// <param name="ToId">The thing that waits for it.</param>
public sealed record RoadmapLink(string FromId, string ToId);

/// <summary>
/// An empty place on the chart the reader asked to put something: a row, the week under
/// the pointer, and how far they dragged, if they did. Proposed, not created: what goes
/// there is the host's. Both ends snap to whole weeks.
/// </summary>
/// <param name="RowId">The row it is on; a band's padding reports the lane drawn nearest it.</param>
/// <param name="On">The first day of the first week covered.</param>
/// <param name="Kind">Whether the row takes bars or milestones, without parsing the row id.</param>
/// <param name="Until">The last day of the last week a drag covered, inclusive; null for a
/// double-click and always on a milestones row.</param>
public sealed record RoadmapSlot(string RowId, DateOnly On, RoadmapRowKind Kind, DateOnly? Until = null);

/// <summary>
/// Where a span being dragged across an empty row would be drawn, in rem from the
/// track's left edge, and what it covers in words. The script outlines it under the
/// pointer; nothing is added until the drag is released and the host says so.
/// </summary>
public sealed record RoadmapSlotDraft(double LeftRem, double WidthRem, string Label);
