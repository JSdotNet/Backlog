namespace Backlog.UI.Components.Roadmap;

/// <summary>
/// A span of work on the timeline: what it is, which row it sits on, and the two
/// dates that decide where it starts and how wide it is.
/// <para>
/// <paramref name="End"/> is the last day the work runs, not the day after it.
/// A plan that says "through the 31st" means the 31st, and an exclusive end
/// would draw a one-day item as a bar with no width at all.
/// </para>
/// </summary>
/// <param name="Id">Unique across the plan. Dependencies and every callback
/// name a bar by this.</param>
/// <param name="RowId">The row it belongs on. A bar naming a row that is not in
/// the plan is left out rather than drawn somewhere arbitrary.</param>
/// <param name="Title">The label written along the bar.</param>
/// <param name="Start">First day, inclusive.</param>
/// <param name="End">Last day, inclusive.</param>
/// <param name="Shade">How light the bar is drawn against its group's colour,
/// 0 through 3. The screenshot this component was drawn from varies the shade
/// bar by bar inside one band, and that is a real aid: it separates two bars
/// that abut without giving either a colour that means something else.
/// It is a caller's choice because only the caller knows which bars should read
/// as a set.</param>
/// <param name="Facets">What the bar can be filtered on. See
/// <see cref="RoadmapFacet"/> for why the names are the caller's.</param>
/// <param name="Detail">More for the tooltip and the accessible name — a status,
/// an owner, a note — one fact to a line. The tooltip lists the lines under the
/// title and dates; the accessible name runs them together with commas. Never drawn
/// on the bar itself, which has room for a title and nothing else.</param>
/// <param name="Locked">Whether the bar refuses to be moved or resized even when
/// the timeline allows it. A dependency that is somebody else's commitment is
/// the usual reason.</param>
/// <param name="Steps">The pieces of work the bar stands for, in the order they are
/// drawn. A bar with steps offers to expand into them, one row each, and carries a
/// progress fill of done effort over total effort while it is collapsed. Null or
/// empty is a bar with nothing inside it to show.</param>
/// <param name="EndResizable">Whether a <paramref name="Locked"/> bar still lets its
/// end be dragged, or resized from the keyboard — and only its end: moving it and
/// pulling its start stay refused. For a span whose start is a fact (work began) but
/// whose end is a prediction the reader may overrule. Ignored on a bar that is not
/// locked, which can be resized at both edges anyway.</param>
/// <param name="Tentative">Whether the bar is intent alone — nothing has been set up
/// to carry it out yet. Drawn as an outline rather than a filled span, so a plan's
/// guesses read apart from the work somebody has already picked up. Only the caller
/// knows what "carried out" means; say it in <paramref name="Detail"/> as well,
/// because the outline is not something a screen reader hears.</param>
/// <param name="Overdue">Whether the bar's window has passed while its work is still
/// open. An alert: drawn with an outline round the whole bar and a marker after the
/// title, both in the error tone, over whatever else the bar is — a tentative bar keeps
/// its hatching. Only the caller knows what "open"
/// and "today" mean, so the library holds no status of its own; and as with
/// <paramref name="Tentative"/>, say it in <paramref name="Detail"/> too, because the
/// marker is hidden from a screen reader — as its first line, which the tooltip puts
/// straight after the dates, ahead of the progress figures.</param>
/// <param name="Done">Whether the bar's work is over. Drawn in the done tone with a tick
/// after the title. As with the other states, say it in <paramref name="Detail"/> too:
/// the tick is hidden from a screen reader.</param>
/// <param name="Action">The one thing the bar offers to be done to it in place, or null
/// for none. Drawn only while the timeline listens for it
/// (<c>RoadmapTimeline.OnBarAction</c>).</param>
/// <param name="Waiting">Whether the bar's work is waiting on something the host asked
/// for and has not had yet — a session queued for it, say. Not an alert: drawn as a queue
/// glyph after the title, in the bar's own ink, beside an overdue marker or a tick when
/// the bar is that as well. Only the caller knows what is awaited, so as with the other
/// states say it in <paramref name="Detail"/> too, because the glyph is hidden from a
/// screen reader — straight after any overdue line, so the tooltip puts it ahead of the
/// progress figures with the warning.</param>
/// <param name="PartOf">What the bar is one part of, when the caller draws one thing as
/// several bars — one per band it is filed in, say. An opaque key the caller chooses:
/// bars sharing it are siblings, and the timeline marks a bar's siblings while it is
/// traced, so the other parts of one piece of work can be found in bands the reader has
/// not reached. Never read for anything else, so the library holds no grammar of the
/// caller's ids. Null for a bar that is the whole of its work.</param>
/// <param name="PartIndex">Which part this is, counting from 1, in the order the caller
/// numbers them. Read only while <paramref name="PartCount"/> is more than one.</param>
/// <param name="PartCount">How many parts the work is drawn as, the ones not drawn
/// included. More than one draws a small "N/M" chip after the title; the chip is hidden
/// from a screen reader, so as with the other states say it in
/// <paramref name="Detail"/> too.</param>
/// <param name="Mark">A short chip after the title that ties the bar to something drawn
/// elsewhere on the chart — a goal that holds the work, say — with the words its tooltip
/// gives; null for none. The chip is hidden from a screen reader, so as with the other
/// states say it in <paramref name="Detail"/> too.</param>
/// <param name="Warning">What wants attention on the bar, in words, or null for nothing:
/// drawn as a warning chip on the warning surface after the title, titled with these words,
/// and a heavier frame that leaves the fill and leading edge the group's. Not an alert in the error tone, as <paramref name="Overdue"/> is: the
/// work is held back or at risk, not late. Say it in <paramref name="Detail"/> too, since
/// the chip is hidden from a screen reader.</param>
/// <param name="WarningInWords">Whether the warning chip reads the <paramref name="Warning"/>
/// words themselves, on a rounded pill, rather than the ⚠ glyph on a square chip. For a
/// warning that is a standing — a goal At risk — so it never reads as the glyph a plan held
/// back by an impediment wears. Keep the words short: the chip is never clipped, the title
/// is. Ignored while <paramref name="Warning"/> is null.</param>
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
/// A point in time on a milestones row — a launch, a freeze, a board meeting.
/// <para>
/// Deliberately not a one-day <see cref="RoadmapBar"/>. A milestone has no
/// duration to drag the edge of, it is drawn as a glyph rather than a span, and
/// at a year's zoom a one-day bar is a sliver nobody can hit.
/// </para>
/// </summary>
/// <param name="Id">Unique across the plan; a dependency may name a milestone
/// exactly as it names a bar.</param>
/// <param name="RowId">The row it sits on.</param>
/// <param name="Title">The label beside the glyph.</param>
/// <param name="On">The day it falls on.</param>
/// <param name="Marker">Which glyph. Three shapes rather than three colours,
/// because colour alone must not be what tells two kinds of marker apart.</param>
/// <param name="Detail">More for the tooltip and accessible name, one fact to a line,
/// read as <see cref="RoadmapBar"/>'s detail is.</param>
/// <param name="Line">Whether a rule is drawn down the whole chart at this date,
/// through every row rather than only the one the marker sits on.
/// <para>
/// For the dates the whole plan is read against. A release or a freeze is not a fact
/// about one lane, and a reader checking what lands before it should not have to hold
/// a vertical position in their head while their eye travels down the chart. It is
/// the caller's choice because only the caller knows which dates are that kind of
/// date: a chart where every milestone drew a line would be a chart of lines.
/// </para></param>
/// <param name="Bands">The groups a rule is drawn down at this date, each from its
/// first row to its last — for a date that belongs to some bands rather than the whole
/// plan, such as one repository's target. A group that is not drawn rules nothing.
/// Ignored when <paramref name="Line"/> already rules the whole chart.</param>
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
/// A dependency: <paramref name="FromId"/> has to land before
/// <paramref name="ToId"/> can.
/// <para>
/// Either end may name a bar or a milestone. The timeline resolves both ends to
/// wherever they are drawn <em>right now</em> — including a bar the reader is
/// part-way through dragging — so an arrow is never a stale line to where
/// something used to be. A link whose end is missing or filtered out of view is
/// dropped, because an arrow to nothing is worse than no arrow.
/// </para>
/// </summary>
/// <param name="FromId">The thing that must happen first.</param>
/// <param name="ToId">The thing that waits for it.</param>
public sealed record RoadmapLink(string FromId, string ToId);

/// <summary>
/// An empty place on the chart the reader asked to put something: a row, the week
/// under the pointer, and — when they dragged across the row rather than
/// double-clicked it — how far they dragged.
/// <para>
/// Proposed, not created — like <see cref="RoadmapChange"/>, what goes there and
/// whether it may is the host's. Both ends snap to whole weeks, as a move does;
/// only a resized edge on a graduated axis snaps finer, to the columns.
/// </para>
/// </summary>
/// <param name="RowId">The row it is on. A band's padding reports the lane drawn
/// nearest it, which is where a bar dragged into the padding would land too.</param>
/// <param name="On">The first day of the first week covered.</param>
/// <param name="Kind">Whether the row takes bars or milestones, so a host can tell
/// "plan work here" from "add a date here" without parsing the row id.</param>
/// <param name="Until">The last day of the last week a drag covered, inclusive as a
/// bar's end is. Null for a double-click, which says where and leaves how long to
/// the host, and always null on a milestones row, where a date has no length.</param>
public sealed record RoadmapSlot(string RowId, DateOnly On, RoadmapRowKind Kind, DateOnly? Until = null);

/// <summary>
/// Where a span being dragged across an empty row would be drawn, in rem from the
/// track's left edge, and what it covers in words. The script outlines it under the
/// pointer; nothing is added until the drag is released and the host says so.
/// </summary>
public sealed record RoadmapSlotDraft(double LeftRem, double WidthRem, string Label);
