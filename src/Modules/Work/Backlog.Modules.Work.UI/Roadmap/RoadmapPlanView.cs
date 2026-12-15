using System.Globalization;

using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.UI.Components.Roadmap;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>One repository the plan may be filed against, as the band sees it.</summary>
/// <param name="Alias">The normalized alias the plan stores.</param>
/// <param name="Title">What to write on the band — the repository's full name.</param>
/// <param name="Colour">Which of the sanctioned identity hues this repository wears,
/// 1 to 5, or null for a band drawn neutral.
/// <para>
/// Handed in rather than worked out here. The hue says which repository, and which
/// repository is which is a workspace fact this context deliberately does not know —
/// it holds aliases as opaque strings precisely so it stays independent of repository
/// management. It is also the answer three other surfaces are reading, and a roadmap
/// that decided its own would be a second answer to the same question. See
/// <c>.devbook/design/color-scheme.md#band-identity-tokens</c>.
/// </para></param>
/// <param name="Archived">The repository is archived (local ADR 0029): still configured,
/// so its work never falls under No repository and its pace is still read, but its band
/// is drawn greyed with only its finished work unless show archived is on.</param>
public sealed record PlannedRepository(string Alias, string Title, int? Colour = null, bool Archived = false);

/// <summary>
/// What a plan's work in flight is forecast against: the day it is, and the pace each
/// repository's work goes at.
/// </summary>
/// <param name="Today">The day the forecast starts from — the first day open work
/// can be drawn on.</param>
/// <param name="Paces">The pace in use, globally and per repository, that the work
/// left in an item is divided by — the same pace its window was placed at.</param>
public sealed record RoadmapForecast(DateOnly Today, PacesInUseDto Paces);

/// <summary>Everything <c>RoadmapTimeline</c> needs, in the four shapes it takes, and what
/// each item offers beside its bars.</summary>
/// <param name="ItemStates">Whether tasks carry each item and whether a person completed it,
/// by item id; empty when the plan was read without its gathered work, because then neither
/// can be answered.</param>
public sealed record RoadmapTimelineModel(
    IReadOnlyList<RoadmapGroup> Groups,
    IReadOnlyList<RoadmapBar> Bars,
    IReadOnlyList<RoadmapMilestone> Milestones,
    IReadOnlyList<RoadmapLink> Links,
    IReadOnlyDictionary<Guid, RoadmapItemState>? ItemStates = null)
{
    public static RoadmapTimelineModel Empty { get; } = new([], [], [], []);

    public bool HasAnythingToDraw => Groups.Count > 0;

    /// <summary>What the item behind a bar offers - any of its parts answers for the whole
    /// item - or <c>null</c> for a bar the view did not build, a milestone, or a plan read
    /// without its gathered work.</summary>
    public RoadmapItemState? StateOf(string? barId) =>
        RoadmapPlanView.NodeIdOf(barId) is { } id && ItemStates is not null && ItemStates.TryGetValue(id, out var state)
            ? state
            : null;

    /// <summary>The parts of an archived repository taken off the chart while show
    /// archived is off (local ADR 0029). Never drawn; kept so an item is still measured
    /// over all of its parts.</summary>
    public IReadOnlyList<RoadmapBar> HiddenBars { get; init; } = [];

    /// <summary>What an item's window is measured over when one of its bars is dragged
    /// (<see cref="RoadmapPlanView.ItemWindowFor"/>, <see cref="RoadmapPlanView.PinnedEndFor"/>):
    /// the drawn bars and the hidden ones, so whether show archived is on never changes
    /// what a drag stores.</summary>
    public IEnumerable<RoadmapBar> MeasuredBars => Bars.Concat(HiddenBars);

    /// <summary>The bars a selected bar picks out, by the selected bar's id: a goal's span
    /// picks out the bars of the plans it holds (<see cref="RoadmapGoalsBand"/>). Empty
    /// for every bar that picks out nothing.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PicksOut { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>What <paramref name="selectedId"/> picks out; none for null or for a bar
    /// that picks out nothing.</summary>
    public IReadOnlyList<string> PickedBy(string? selectedId) =>
        selectedId is not null && PicksOut.TryGetValue(selectedId, out var picked) ? picked : [];
}

/// <summary>What a person may do to a roadmap item from its bar.</summary>
public enum RoadmapItemAction
{
    /// <summary>Nothing: a task-less item already completed. Reopening it is left to the
    /// editor.</summary>
    None,

    /// <summary>Show the tasks that carry it, in Tasks.</summary>
    OpenInTasks,

    /// <summary>Complete it by hand: no task carries it, so nothing else will.</summary>
    Complete
}

/// <summary>
/// Whether tasks carry a roadmap item and whether a person completed it by hand - what decides
/// the actions it offers, on its bar and in its editor (<see cref="RoadmapItemCompletion"/>).
/// </summary>
/// <param name="HasTasks">It gathered at least one backlog entry. A devbook chapter is no
/// task.</param>
/// <param name="CompletedOn">The day a person completed it, read only while no task carries
/// it; <c>null</c> while it is open, and always once tasks carry it.</param>
public sealed record RoadmapItemState(bool HasTasks, DateOnly? CompletedOn)
{
    /// <summary>A person completed it and no task outranks that.</summary>
    public bool IsCompletedByHand => !HasTasks && CompletedOn is not null;

    /// <summary>The one action its bar offers: Open in Tasks while tasks carry it, Complete
    /// while nothing does and nobody completed it, and nothing once somebody has.</summary>
    public RoadmapItemAction BarAction =>
        HasTasks ? RoadmapItemAction.OpenInTasks
        : IsCompletedByHand ? RoadmapItemAction.None
        : RoadmapItemAction.Complete;
}

/// <summary>
/// Turns a stored plan into what the timeline draws: a band per configured
/// repository, the person's own lanes inside each, and the dependency arrows
/// between them. An item filed in several repositories is drawn once in each of
/// their bands, as that repository's part of it.
/// <para>
/// A pure function of the plan and the configured repositories, deliberately
/// separate from the component. Everything interesting about reading a plan — which
/// band something lands in, what happens to an alias nobody configured any more, how
/// priority becomes something you can see — is decided here, where it can be
/// asserted on without rendering anything.
/// </para>
/// </summary>
public static class RoadmapPlanView
{
    /// <summary>
    /// The band for work filed under no configured repository — a project not started
    /// yet, or one whose repository is no longer configured.
    /// <para>
    /// Not an error state and not a bin: it is the place to plan what has no repository
    /// yet, so it is drawn on every chart, last and colourless, with an empty lane to
    /// place new work in when nothing is filed there.
    /// </para>
    /// </summary>
    public const string NoRepositoryGroupId = "no-repository";

    public const string NoRepositoryGroupTitle = "No repository";

    /// <summary>
    /// The band every milestone sits on, at the top of the chart.
    /// <para>
    /// One shared band rather than a milestones row inside each repository's band. A
    /// release date is a fact about the plan, not about one project, and a row per band
    /// spent a line of a short chart repeating the same dates. At the top because that
    /// is where a reader looks for the dates everything else is measured against —
    /// beside the quarters, reading as part of the header rather than as one more lane.
    /// </para>
    /// <para>
    /// It takes no colour: a hue here means "which repository", and this band is not
    /// one.
    /// </para>
    /// </summary>
    public const string MilestoneGroupId = "milestones";

    public const string MilestoneGroupTitle = "Dates";

    /// <summary>The day the roadmap's weeks start on. One value for the timeline
    /// <c>RoadmapBand</c> draws and for the window this view measures an archived band's
    /// past against (<see cref="WithoutHiddenArchivedWork"/>), so the two cannot rule
    /// different weeks.</summary>
    public const DayOfWeek WeekStart = DayOfWeek.Monday;

    private const string MilestoneRowId = "milestones::all";

    /// <param name="plan">The stored plan.</param>
    /// <param name="repositories">The configured repositories, in Settings order.</param>
    /// <param name="rollups">What each item gathered, keyed by item id, as
    /// <c>IRoadmapItemRollup.GatherPlanAsync</c> answers it. An item missing from it
    /// — or no rollups at all — draws with no steps, which is what an item nothing
    /// points at looks like anyway.</param>
    /// <param name="forecast">Today and the paces in use, to lay the plan out the way the
    /// keep-up projection does (<see cref="Layouts"/>): work sized by its effort part by
    /// part from today, work in flight from the work itself. Left unset, only finished
    /// items are drawn from their work and everything else where it was planned.</param>
    /// <param name="showArchived">Show archived is on, on this device: an archived
    /// repository's band is drawn whole, open work included. Off, it holds only its
    /// finished work in the drawn window (<see cref="WithoutHiddenArchivedWork"/>).</param>
    /// <param name="hideFinished">Leave out every item whose work is all done — the
    /// roadmap's Completed switch turned off. Hidden before anything is stacked, so the
    /// lanes close up, and an arrow to a hidden item goes with it.</param>
    public static RoadmapTimelineModel From(
        RoadmapPlanDto? plan,
        IReadOnlyList<PlannedRepository>? repositories,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? rollups = null,
        RoadmapForecast? forecast = null,
        bool showArchived = false,
        bool hideFinished = false)
    {
        if (plan is null || plan.IsEmpty) return RoadmapTimelineModel.Empty;

        var configured = Configured(repositories);
        var contradicting = plan.Contradictions.Select(contradiction => contradiction.NodeId).ToHashSet();

        // Each item is read under the configured aliases its repositories resolve to
        // first, so the band it is drawn in and the pace it is placed at are asked of
        // the same repositories — a full name finds its repository's pace, and a name
        // matching none files the work under no repository, at the default pace.
        List<RoadmapItemDto> filed =
        [
            .. plan.Items.Select(item => item with { RepositoryAliases = FiledUnder(item.RepositoryAliases, configured) })
        ];

        var layouts = Layouts(filed, plan.Milestones, configured, rollups, forecast);

        // Ordered before anything is grouped, so lanes appear in the order the work
        // actually starts rather than in whatever order the file happened to list
        // it. Two runs over the same plan must draw the same picture.
        var items = filed
            .Select(item => (Item: item, Layout: layouts[item.Id]))
            .Where(entry => !hideFinished || entry.Layout.Placement is not PartsPlacement.WhereItRan)
            .OrderBy(entry => entry.Layout.Start)
            .ThenBy(entry => entry.Item.Title, StringComparer.CurrentCulture)
            .SelectMany(entry => PartsOf(entry.Item, entry.Layout, rollups?.GetValueOrDefault(entry.Item.Id)))
            // Again by start once split, so a part late in its item's window is
            // stacked after work that begins before it — first-fit needs the order.
            .OrderBy(part => part.Start)
            .ThenBy(part => part.Item.Title, StringComparer.CurrentCulture)
            .ToList();

        // Milestones are not grouped by repository: they all share one band at the top.
        var milestones = plan.Milestones
            .OrderBy(milestone => milestone.On)
            .ThenBy(milestone => milestone.Title, StringComparer.CurrentCulture)
            .ToList();

        // Before anything is stacked, so a hidden part takes no row and leaves no bar or
        // arrow behind it.
        // The hidden parts are still measured: a drag on an item's visible part moves the
        // item over all of its parts (MeasuredBars), and the visible parts say how many
        // of the item's parts are not drawn.
        List<ItemPart> hidden = [];
        if (!showArchived)
        {
            var kept = WithoutHiddenArchivedWork(items, configured, milestones, forecast);
            var keptIds = kept.Select(part => part.BarId).ToHashSet(StringComparer.Ordinal);
            hidden = [.. items.Where(part => !keptIds.Contains(part.BarId))];

            var hiddenOf = hidden.GroupBy(part => part.Item.Id).ToDictionary(group => group.Key, group => group.Count());
            items = [.. kept.Select(part => hiddenOf.TryGetValue(part.Item.Id, out var count) ? part with { HiddenParts = count } : part)];
        }

        var stacked = Stack(items);
        var groups = BuildGroups(items, stacked.Rows, milestones.Count > 0, configured);
        var drawn = groups.SelectMany(group => group.RowList).Select(row => row.Id).ToHashSet();

        // The bands an item's other drawn parts sit in, so each part can say where the
        // rest of it is. Read from what is drawn: a part taken off the chart is counted
        // in the hidden-archived note instead, never named as somewhere to look.
        var drawnBandsOf = items
            .Where(part => part.PartCount > 1 && drawn.Contains(stacked.RowOf[part.BarId]))
            .GroupBy(part => part.Item.Id)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(part => part.PartIndex).Select(part => part.GroupId).ToList());

        var bars = items
            .Select(part => Bar(
                part,
                AlsoIn(part, drawnBandsOf),
                stacked.RowOf[part.BarId],
                contradicting,
                configured,
                // A task-less item a person completed is done, not intent: it is not drawn
                // as untouched work.
                HasNoTask(part.Item, rollups) && part.DrawnFrom?.CompletedOn is null,
                IsOverdue(part, forecast)))
            .Where(bar => drawn.Contains(bar.RowId))
            .ToList();

        var markers = milestones
            .Select(milestone => Marker(milestone, MilestoneRowId, contradicting, configured))
            .Where(marker => drawn.Contains(marker.RowId))
            .ToList();

        // What actually reached the chart, and in which band, so an arrow is only
        // drawn when both of its ends are on screen — and between two parts in one
        // repository's band where both ends have a part there.
        var bandOfBar = items.ToDictionary(part => part.BarId, part => part.GroupId, StringComparer.Ordinal);
        var segmented = items.Where(part => part.IsSegment).Select(part => part.Item.Id).ToHashSet();
        var placed = bars
            .Select(bar => (bar.Id, GroupId: bandOfBar[bar.Id], bar.Start, bar.End))
            .Concat(markers.Select(marker => (marker.Id, GroupId: MilestoneGroupId, Start: marker.On, End: marker.On)))
            .Where(placedBar => NodeIdOf(placedBar.Id) is not null)
            .GroupBy(placedBar => NodeIdOf(placedBar.Id)!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());

        var handOvers = items
            .Where(part => drawn.Contains(stacked.RowOf[part.BarId]))
            .SelectMany(part => (part.WaitsForParts ?? []).Select(before => new RoadmapLink(before, part.BarId)))
            .Where(link => bars.Any(bar => bar.Id == link.FromId));

        return new RoadmapTimelineModel(groups, bars, markers, [.. Links(plan, placed, segmented), .. handOvers], States(plan, rollups))
        {
            HiddenBars = [.. hidden.Select(part => new RoadmapBar(part.BarId, string.Empty, part.Item.Title, part.Start, part.End))]
        };
    }

    /// <summary>
    /// What <paramref name="item"/> offers, given what it gathered: whether tasks carry it,
    /// and the day a person completed it while none does (<see cref="RoadmapItemCompletion"/>).
    /// For the editor, which reads one item and its rollup rather than the whole plan.
    /// </summary>
    public static RoadmapItemState StateOf(RoadmapItemDto item, RoadmapItemRollupDto? rollup)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new RoadmapItemState(
            RoadmapItemCompletion.HasTasks(rollup),
            RoadmapItemCompletion.IsCompletedByHand(item, rollup) ? item.CompletedOn : null);
    }

    /// <summary>
    /// <paramref name="view"/> with each item's action on its bar (<see cref="RoadmapItemState.BarAction"/>):
    /// Open in Tasks while tasks carry it and the host can show them, Complete while nothing
    /// carries it and nobody completed it, and nothing otherwise.
    /// <para>
    /// On one bar per item, the one that ends last — the action sits at the bar's end, and
    /// the end of the item's work is where finishing it is read. Two parts ending together
    /// give it to the later in the chart. Every other part is left without, so an item
    /// split over three bands is not three buttons for one act.
    /// </para>
    /// </summary>
    /// <param name="canOpenTasks">Whether the host can show an item's plan in the task list.
    /// Without it, an item tasks carry offers nothing on its bar.</param>
    public static RoadmapTimelineModel WithActions(RoadmapTimelineModel view, bool canOpenTasks)
    {
        ArgumentNullException.ThrowIfNull(view);

        var carriers = Carriers(view);

        List<RoadmapBar> bars =
        [
            .. view.Bars.Select(bar =>
            {
                if (NodeIdOf(bar.Id) is not { } node || carriers[node] != bar.Id) return bar;

                var action = view.StateOf(bar.Id)?.BarAction switch
                {
                    RoadmapItemAction.OpenInTasks when canOpenTasks =>
                        new RoadmapBarAction(RoadmapBarActionKind.Open, $"Open {bar.Title} in Tasks"),
                    RoadmapItemAction.Complete =>
                        new RoadmapBarAction(RoadmapBarActionKind.Complete, $"Complete {bar.Title}"),
                    _ => null
                };

                return action is null ? bar : bar with { Action = action };
            })
        ];

        return view with { Bars = bars };
    }

    /// <summary>
    /// <paramref name="view"/> with the waiting mark on each item whose plan has a session
    /// request open (local ADR 0038 §2): <see cref="RoadmapBar.Waiting"/>, and the line
    /// <see cref="SessionWait"/> words for its state in the bar's detail — after the
    /// overdue line on a late bar, first otherwise, so the tooltip leads with it.
    /// <para>
    /// On the bar <see cref="WithActions"/> gives the item's action, the one that ends
    /// last, so an item split over three bands carries one mark. An item is matched to its
    /// request by its tag; an item with none waits on nothing.
    /// </para>
    /// </summary>
    /// <param name="items">The plan's items, for their tags.</param>
    /// <param name="openFor">The request the plan tagged with the given tag is waiting on,
    /// or null — null for every tag while the queue is not offered.</param>
    public static RoadmapTimelineModel WithSessionWaits(
        RoadmapTimelineModel view,
        IEnumerable<RoadmapItemDto> items,
        Func<string?, PlanSessionRequest?> openFor)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(openFor);

        var waits = items
            .Where(item => !string.IsNullOrWhiteSpace(item.Tag))
            .Select(item => (item.Id, Request: openFor(item.Tag)))
            .Where(entry => entry.Request is not null)
            .GroupBy(entry => entry.Id)
            .ToDictionary(group => group.Key, group => group.First().Request!);

        if (waits.Count == 0) return view;

        var carriers = Carriers(view);

        List<RoadmapBar> bars =
        [
            .. view.Bars.Select(bar =>
                NodeIdOf(bar.Id) is { } node && carriers[node] == bar.Id && waits.TryGetValue(node, out var request)
                    ? bar with { Waiting = true, Detail = WithWaitLine(bar, SessionWait(request)) }
                    : bar)
        ];

        return view with { Bars = bars };
    }

    /// <summary>
    /// What an open plan session request is waiting on, in a sentence: the line the bar's
    /// detail carries and the item dialog's waiting chip says.
    /// </summary>
    public static string SessionWait(PlanSessionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.State switch
        {
            PlanSessionRequestState.Claimed => $"Waiting for a session in {request.Repository} — a dispatcher is starting it",
            PlanSessionRequestState.Started => $"Waiting for a session in {request.Repository} — started, not yet linked to the plan",
            _ => $"Waiting for a session in {request.Repository} — no dispatcher has picked the request up yet"
        };
    }

    /// <summary>The bar's detail with <paramref name="line"/> put where a waiting bar's
    /// line goes: straight after the overdue line on a late bar, first otherwise.</summary>
    private static string WithWaitLine(RoadmapBar bar, string line)
    {
        var lines = (bar.Detail ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        lines.Insert(bar.Overdue && lines.Count > 0 ? 1 : 0, line);
        return string.Join('\n', lines);
    }

    /// <summary>Each item's carrier bar, by item id: the one that ends last, the later in
    /// the chart when two end together.</summary>
    private static Dictionary<Guid, string> Carriers(RoadmapTimelineModel view) =>
        view.Bars
            .Select((bar, index) => (Bar: bar, Index: index, Node: NodeIdOf(bar.Id)))
            .Where(entry => entry.Node is not null)
            .GroupBy(entry => entry.Node!.Value)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(entry => entry.Bar.End).ThenBy(entry => entry.Index).Last().Bar.Id);

    /// <summary>Every item's state, by id - none when the plan was read without its gathered
    /// work, because whether tasks carry an item is then unknown and claiming either answer
    /// would offer the wrong action.</summary>
    private static Dictionary<Guid, RoadmapItemState> States(
        RoadmapPlanDto plan,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? rollups)
    {
        var states = new Dictionary<Guid, RoadmapItemState>();
        if (rollups is null) return states;

        foreach (var item in plan.Items) states.TryAdd(item.Id, StateOf(item, rollups.GetValueOrDefault(item.Id)));

        return states;
    }

    /// <summary>What separates an item's id from its band in the id of one of its
    /// parts: <c>&lt;item id&gt;@&lt;band&gt;</c>. An item drawn in one band keeps
    /// its bare id.</summary>
    public const char PartSeparator = '@';

    /// <summary>The plan's own id behind a bar or a marker the timeline reported
    /// on. A bar that is one repository's part of an item names the item, so moving
    /// or opening any part moves or opens the item itself.</summary>
    public static Guid? NodeIdOf(string? barId)
    {
        if (barId is null) return null;

        var separator = barId.IndexOf(PartSeparator);
        var node = separator < 0 ? barId : barId[..separator];

        return Guid.TryParse(node, out var id) ? id : null;
    }

    /// <summary>
    /// The configured repositories behind the bar <paramref name="barId"/> of
    /// <paramref name="item"/>, in order: for one repository's part — <c>item@band</c>,
    /// with or without its <c>#phase</c> — that band's repository alone; for a bar that
    /// is the whole item, every configured repository the item names, by alias or by full
    /// name. None for the no-repository band, or for an item naming no configured
    /// repository.
    /// </summary>
    public static IReadOnlyList<string> RepositoriesBehind(
        string? barId,
        RoadmapItemDto item,
        IReadOnlyList<PlannedRepository>? repositories)
    {
        ArgumentNullException.ThrowIfNull(item);

        var configured = Configured(repositories);

        var separator = barId?.IndexOf(PartSeparator) ?? -1;
        if (separator < 0) return FiledUnder(item.RepositoryAliases, configured);

        var band = barId![(separator + 1)..];
        var segment = band.IndexOf(SegmentSeparator);
        if (segment >= 0) band = band[..segment];

        if (band == NoRepositoryGroupId) return [];

        return BandOfRepository(band, configured) is { } alias ? [alias] : [];
    }

    /// <summary>
    /// Every item's parts, as the plan is laid out on <see cref="RoadmapForecast.Today"/>
    /// (ADR 0013, rulings 4 and 5 as amended on 2026-10-07).
    /// <para>
    /// With a forecast, through the keep-up projection (<see cref="RoadmapProjection.Lay"/>),
    /// the one rule the keep-up writer stores by: an item the import sized by its effort is
    /// laid out part by part from today — or from the day after what it waits on ends — each
    /// part at its own repository's pace; work in flight is drawn from the work; a finished
    /// item where it ran; a window a due date or a person placed over that window. So a pace
    /// change, which stores nothing, redraws the bars the way the next opening will store
    /// them.
    /// </para>
    /// <para>
    /// Without one, nothing is placed from a day: a finished item is drawn where it ran and
    /// every other part over its item's stored window (<see cref="RoadmapItemParts.Of"/>).
    /// </para>
    /// <para>
    /// The bands are the view's own: a stored repository name lands in the configured
    /// repository it names by alias or by full name, so a task filed by <c>owner/name</c> is
    /// drawn and paced in the band its repository has.
    /// </para>
    /// </summary>
    private static Dictionary<Guid, RoadmapItemLayout> Layouts(
        IReadOnlyList<RoadmapItemDto> items,
        IReadOnlyList<RoadmapMilestoneDto> milestones,
        List<PlannedRepository> configured,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? rollups,
        RoadmapForecast? forecast)
    {
        string? BandOf(string repository) => BandOfRepository(repository, configured);

        var gathered = rollups ?? new Dictionary<Guid, RoadmapItemRollupDto>();

        if (forecast is not null)
        {
            var laid = RoadmapProjection.Lay(items, gathered, forecast.Paces, forecast.Today, milestones, BandOf);
            return new Dictionary<Guid, RoadmapItemLayout>(laid.Layouts);
        }

        var layouts = new Dictionary<Guid, RoadmapItemLayout>();
        foreach (var item in items)
        {
            layouts.TryAdd(item.Id, RoadmapItemParts.Of(item, gathered.GetValueOrDefault(item.Id), NoPace, today: null, BandOf));
        }

        return layouts;
    }

    /// <summary>
    /// The parts with an archived repository's hidden work taken out, while show archived
    /// is off (local ADR 0029): its open work, and its finished work outside the window
    /// the timeline draws. Taken out, never re-homed — an archived repository is still
    /// configured, so none of its work was ever filed under No repository, and a part of
    /// an item filed in an active repository as well stays in that repository's band.
    /// <para>
    /// "In view" is the timeline's whole drawn window, as the rest of the plan makes it:
    /// the window <see cref="RoadmapWindow.Graduated"/> rules around today over every
    /// other part and the milestones, which is what <c>RoadmapBand</c> has the timeline
    /// draw. The archived band's own past is left out of it, or it would stretch the
    /// window back to itself and always be in view. Without a forecast there is no today,
    /// so the window is the quarters the rest of the plan covers; with nothing else on the
    /// plan, nothing bounds it and every finished part stays.
    /// </para>
    /// <para>
    /// Finished is the item's finished work drawn where it ran, or a part whose own tasks
    /// have all run in an item still in flight — both history of that repository.
    /// </para>
    /// </summary>
    private static List<ItemPart> WithoutHiddenArchivedWork(
        List<ItemPart> parts,
        List<PlannedRepository> configured,
        IReadOnlyList<RoadmapMilestoneDto> milestones,
        RoadmapForecast? forecast)
    {
        var archived = configured
            .Where(repository => repository.Archived)
            .Select(repository => repository.Alias)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (archived.Count == 0) return parts;

        bool Archived(ItemPart part) => archived.Contains(part.GroupId);

        List<DateOnly> drawnElsewhere =
        [
            .. parts.Where(part => !Archived(part)).SelectMany(part => new[] { part.Start, part.End }),
            .. milestones.Select(milestone => milestone.On)
        ];

        // The rule RoadmapTimeline draws its window by when it is Graduated and handed no
        // Window, as RoadmapBand draws it, over the week RoadmapBand hands it (WeekStart).
        var window = forecast is not null
            ? RoadmapWindow.Graduated(drawnElsewhere, forecast.Today, WeekStart)
            : drawnElsewhere.Count > 0 ? RoadmapWindow.Covering(drawnElsewhere, drawnElsewhere[0]) : null;

        return
        [
            .. parts.Where(part =>
                !Archived(part)
                || (part.DrawnFrom is { Finished: true } or { Ran: true }
                    && (window is null || (part.Start <= window.End && part.End >= window.Start))))
        ];
    }

    /// <summary>The paces handed to a layout placed from no day, which never divides by
    /// one.</summary>
    private static readonly PacesInUseDto NoPace = new(0m, new Dictionary<string, decimal>());

    /// <summary>
    /// One item, as the bars it is drawn as: one per part its layout holds — one per band
    /// its repositories land in, or one in the no-repository band when they land in none,
    /// and one per phase when its work hands over between repositories.
    /// <para>
    /// A repository lands in a band when it names a configured repository, by alias or
    /// by full name — an imported plan may carry either. Work naming no configured
    /// repository is drawn under <see cref="NoRepositoryGroupTitle"/>. Nothing is
    /// discarded — the stored item keeps every name it carries, so configuring that
    /// repository again puts the work back in its band.
    /// </para>
    /// <para>
    /// A plan filed in two repositories is two pieces of work to the people doing it —
    /// each repository holds its own share of the tasks — so each band draws only its
    /// part, with a progress fill read from the tasks filed there and the dates its own
    /// pace gives it. It is still one stored item: moving any part moves all of them.
    /// </para>
    /// <para>
    /// The bar ids keep their grammar: an item drawn as one bar keeps its bare id, one
    /// repository's part is <c>item@band</c>, and one phase of work that hands over is
    /// <c>item@band#phase</c>. A hand-over draws an arrow from each part to the parts in
    /// other repositories it waits on; a wait inside one repository is that part's own
    /// business, drawn in its steps.
    /// </para>
    /// </summary>
    private static IEnumerable<ItemPart> PartsOf(RoadmapItemDto item, RoadmapItemLayout layout, RoadmapItemRollupDto? rollup)
    {
        var parts = layout.Parts;
        var finished = layout.Placement is PartsPlacement.WhereItRan;

        // Finished by a person's hand rather than by tasks: drawn where it was planned.
        var completedByHand = finished && RoadmapItemCompletion.IsCompletedByHand(item, rollup) ? item.CompletedOn : null;
        var inFlight = layout.Placement is PartsPlacement.FromWork;

        string GroupOf(RoadmapItemPart part) => part.Band ?? NoRepositoryGroupId;

        string BarIdOf(RoadmapItemPart part) =>
            parts.Count == 1
                ? item.Id.ToString()
                : layout.HandsOver && !part.Empty
                    ? $"{item.Id}{PartSeparator}{GroupOf(part)}{SegmentSeparator}{part.Phase + 1}"
                    : $"{item.Id}{PartSeparator}{GroupOf(part)}";

        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            var waitsFor = part.WaitsOn
                .Select(index => parts[index])
                .Where(before => !string.Equals(GroupOf(before), GroupOf(part), StringComparison.OrdinalIgnoreCase))
                .Select(BarIdOf)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            yield return new ItemPart(
                item,
                BarIdOf(part),
                GroupOf(part),
                part.Aliases,
                Steps(part.Links),
                index + 1,
                parts.Count,
                part.Start,
                part.End,
                layout.HandsOver,
                waitsFor,
                finished
                    ? new DrawnFrom(Finished: true, CompletedOn: completedByHand)
                    : inFlight
                        ? new DrawnFrom(Finished: false, Ran: part.Ran, Pinned: Pinned(item, part), part.Forecast, part.Pace, Begun: part.Begun, Empty: part.Empty)
                        : null);
        }
    }

    /// <summary>Whether a person's pinned end is what draws this part's end: the item's end
    /// is pinned and the pin moved this part off its own forecast — or, for a part whose
    /// work has not begun, gave it one to keep (<see cref="RoadmapItemParts"/>).</summary>
    private static bool Pinned(RoadmapItemDto item, RoadmapItemPart part) =>
        item.EndPinned && part.Forecast is { } forecast && (!part.Begun || forecast != part.End);

    /// <summary>The item's window after one of its bars was moved or resized to
    /// <paramref name="change"/>: each edge of the window the item is drawn over — the
    /// earliest start and the latest end among its bars — moves as far as that edge of the
    /// bar did. For a bar that is the whole item that is the change itself; for one part it
    /// moves the whole item with it. Taken from what is drawn rather than what is stored,
    /// because a window laid out again from today is drawn before it is stored, and a drag
    /// measured from the stored one would change the item's length.</summary>
    public static (DateOnly Start, DateOnly End) ItemWindowFor(IEnumerable<RoadmapBar> bars, RoadmapBar bar, RoadmapChange change)
    {
        ArgumentNullException.ThrowIfNull(bars);
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(change);

        var node = NodeIdOf(bar.Id);
        var drawn = bars.Where(candidate => NodeIdOf(candidate.Id) == node).Append(bar).ToList();

        return
        (
            drawn.Min(candidate => candidate.Start).AddDays(change.Start.DayNumber - bar.Start.DayNumber),
            drawn.Max(candidate => candidate.End).AddDays(change.End.DayNumber - bar.End.DayNumber)
        );
    }

    /// <summary>
    /// The end to pin for started work after the end of one of its bars was dragged to
    /// <paramref name="change"/>: the item's drawn end — the latest end of any of its bars
    /// — moved as far as that bar's end did. For the bar that reaches the item's end that
    /// is the dropped date itself. For an earlier part it is not where that part lands: the
    /// pin draws the part that ends latest to it, and every other part keeps its forecast
    /// (Q2 of the 2026-10-07 amendment).
    /// </summary>
    public static DateOnly PinnedEndFor(IEnumerable<RoadmapBar> bars, RoadmapBar bar, RoadmapChange change)
    {
        var node = NodeIdOf(bar.Id);
        var drawnEnd = bars
            .Where(candidate => NodeIdOf(candidate.Id) == node)
            .Select(candidate => candidate.End)
            .Append(bar.End)
            .Max();

        return drawnEnd.AddDays(change.End.DayNumber - bar.End.DayNumber);
    }

    /// <summary>What separates a part's band from its place in the sequence, in the id
    /// of one segment of an item whose tasks hand over between repositories:
    /// <c>&lt;item id&gt;@&lt;band&gt;#&lt;phase&gt;</c>.</summary>
    public const char SegmentSeparator = '#';

    /// <summary>The band a stored repository name lands in — an item's or a task's: the
    /// configured repository it names by alias or by full name, else none.</summary>
    private static string? BandOfRepository(string repositoryId, List<PlannedRepository> configured) =>
        Matching(repositoryId, configured)?.Alias;

    /// <summary>The configured aliases a node's stored repository names resolve to, in
    /// order and once each; a name matching no configured repository is left out.</summary>
    private static List<string> FiledUnder(IReadOnlyList<string> repositoryIds, List<PlannedRepository> configured) =>
        [.. repositoryIds
            .Select(id => BandOfRepository(id, configured))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    private static PlannedRepository? Matching(string repositoryId, List<PlannedRepository> configured) =>
        configured.FirstOrDefault(repository =>
            string.Equals(repository.Alias, repositoryId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(repository.Title, repositoryId, StringComparison.OrdinalIgnoreCase));

    /// <summary>One bar's worth of an item: the whole of it, one repository's part, or one
    /// phase of the sequence its tasks hand over in, with the dates its layout gave it and
    /// the parts in other repositories it waits on.</summary>
    /// <param name="IsSegment">The item's work hands over between repositories, so this is
    /// one phase of it.</param>
    /// <param name="DrawnFrom">How the work drew it, or <c>null</c> for a part drawn where it
    /// was planned.</param>
    private sealed record ItemPart(
        RoadmapItemDto Item,
        string BarId,
        string GroupId,
        IReadOnlyList<string> Aliases,
        IReadOnlyList<RoadmapStep> Steps,
        int PartIndex,
        int PartCount,
        DateOnly Start,
        DateOnly End,
        bool IsSegment,
        IReadOnlyList<string> WaitsForParts,
        DrawnFrom? DrawnFrom)
    {
        /// <summary>How many of the item's parts are in an archived repository and not
        /// drawn (<see cref="WithoutHiddenArchivedWork"/>).</summary>
        public int HiddenParts { get; init; }
    }

    private static List<PlannedRepository> Configured(IReadOnlyList<PlannedRepository>? repositories) =>
        [.. (repositories ?? [])
            .Where(repository => !string.IsNullOrWhiteSpace(repository.Alias))
            .GroupBy(repository => repository.Alias, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())];

    /// <summary>
    /// The lane a row belongs to, read back out of its id — for a drop onto a row, which
    /// the timeline reports by id alone. Null for an id the view did not build.
    /// <para>
    /// A stacked row names its lane the same way the lane's first row does, so work
    /// dropped onto the second row of "platform" is still filed under "platform".
    /// </para>
    /// </summary>
    public static string? LaneOf(string rowId)
    {
        var separator = rowId.IndexOf("::", StringComparison.Ordinal);
        if (separator < 0) return null;

        var lane = rowId[(separator + 2)..];

        var stack = lane.LastIndexOf("::", StringComparison.Ordinal);
        if (stack >= 0 && int.TryParse(lane[(stack + 2)..], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            lane = lane[..stack];
        }

        return lane.Length == 0 ? null : lane;
    }

    /// <summary>
    /// The first row of a lane is <c>group::lane</c>, as it always was; the rows stacked
    /// under it add their position, <c>group::lane::2</c> and on.
    /// </summary>
    private static string LaneRowId(string groupId, string lane, int stack) =>
        stack == 0 ? $"{groupId}::{lane}" : $"{groupId}::{lane}::{stack + 1}";

    /// <summary>
    /// Which row of its lane each item is drawn on, and how many rows each lane needs.
    /// <para>
    /// A row is one line of bars, so two items of one lane whose windows overlap cannot
    /// share one: the later bar is drawn over the earlier and the reader sees one piece
    /// of work where there are two. Each item takes the first row of its lane whose last
    /// bar has ended before it starts, and a new row when none has. Work that follows
    /// on in sequence still reads as one line; only real overlap costs a row.
    /// </para>
    /// <para>
    /// The items arrive ordered by start, which is what makes first-fit a good packing
    /// and keeps the picture the same from one read of the plan to the next.
    /// </para>
    /// </summary>
    private static (Dictionary<string, string> RowOf, Dictionary<(string GroupId, string Lane), int> Rows) Stack(
        List<ItemPart> items)
    {
        var rowOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var ends = new Dictionary<(string GroupId, string Lane), List<DateOnly>>();

        foreach (var part in items)
        {
            var key = (part.GroupId, Lane(part.Item.Lane));
            if (!ends.TryGetValue(key, out var rows)) ends[key] = rows = [];

            var stack = rows.FindIndex(end => end < part.Start);
            if (stack < 0)
            {
                stack = rows.Count;
                rows.Add(part.End);
            }
            else
            {
                rows[stack] = part.End;
            }

            rowOf[part.BarId] = LaneRowId(part.GroupId, key.Item2, stack);
        }

        return (rowOf, ends.ToDictionary(entry => entry.Key, entry => entry.Value.Count));
    }

    /// <summary>The lane work sits in when it names none. Its rows carry no title of
    /// their own: they are the repository's lane, and the band already says which.</summary>
    private const string DefaultLane = "Planned";

    private static string Lane(string? lane) => string.IsNullOrWhiteSpace(lane) ? DefaultLane : lane.Trim();

    /// <summary>
    /// How many rows a band carrying a pace keeps for its name and the pace under it,
    /// before its first named lane. The pace starts under the name, about 2.1rem down,
    /// and the rows are the chart's 2.75rem. Up to three measured stretches, each with
    /// its figure, wrap onto at most two lines within the sidebar's 11rem — about
    /// 2.7rem; with none measured, the one line saying the reader's own pace is used
    /// is about 1rem. Either way two rows. The typed pace itself is in the heading.
    /// </summary>
    public const int PaceRows = 2;

    private static List<RoadmapGroup> BuildGroups(
        List<ItemPart> items,
        Dictionary<(string GroupId, string Lane), int> stackedRows,
        bool hasMilestones,
        List<PlannedRepository> configured)
    {
        // Configured order, so the bands read the way Settings lists them, then the
        // no-repository band last — it holds what is not any repository's yet.
        //
        // The band is labelled with the repository's alias rather than its full name,
        // and that is a layout decision as much as a naming one. The label is written
        // down the side of the band, so its length is a floor on how short the band
        // can be: "JSdotNet/Backlog" needs 138px of height whatever its rows need,
        // which was enough on its own to put a scrollbar in a band that had room for
        // every row. "backlog" needs 63px. The alias is also the name the person
        // chose and the one the plan stores; the full name is still what the
        // Repository filter offers, where there is room for it.
        var order = configured
            .Select(repository => (Id: repository.Alias, Title: repository.Alias, repository.Colour, repository.Archived))
            .Append((Id: NoRepositoryGroupId, Title: NoRepositoryGroupTitle, Colour: (int?)null, Archived: false));

        var bands = new List<RoadmapGroup>();

        // The dates band first, and colourless. It is where a reader looks for what
        // everything else is measured against, and it is not a repository.
        if (hasMilestones)
        {
            bands.Add(new RoadmapGroup(
                MilestoneGroupId,
                MilestoneGroupTitle,
                [new RoadmapRow(MilestoneRowId, "Milestones", RoadmapRowKind.Milestones)]));
        }

        foreach (var (id, title, hue, archived) in order)
        {
            var lanes = items
                .Where(entry => entry.GroupId == id)
                .Select(entry => Lane(entry.Item.Lane))
                .Distinct(StringComparer.CurrentCulture)
                .ToList();

            if (lanes.Count == 0)
            {
                if (id != NoRepositoryGroupId) continue;

                // The no-repository band stands even when empty: its one lane is where
                // the next project is planned before it has a repository.
                lanes.Add(DefaultLane);
                stackedRows[(id, DefaultLane)] = 1;
            }

            // Every row of a stacked lane carries the lane's name, not a blank: the name is
            // how a bar on it describes where it sits to anyone who cannot see the chart.
            // The default lane is the exception — it is the repository's own lane, so its
            // rows are titled by the band alone rather than repeating "Planned" under it.
            List<RoadmapRow> rows =
            [
                .. lanes.SelectMany(lane => Enumerable.Range(0, stackedRows[(id, lane)])
                    .Select(stack => new RoadmapRow(LaneRowId(id, lane, stack), lane == DefaultLane ? string.Empty : lane)))
            ];

            // The hue the repository wears, as Settings resolved it; the no-repository
            // band has none and stays neutral. Every band here makes room under its name
            // for the pace its plans are placed at — its repository's own, or, under no
            // repository, the default pace.
            // The no-repository band is told apart by being last and colourless, so it
            // shows no name; its title still names it to a screen reader.
            // An archived repository's band is marked, so the timeline draws it greyed and
            // tagged; it reached here only with work left to draw in it.
            bands.Add(new RoadmapGroup(id, title, rows, BandColour(hue), PaceRows, Unnamed: id == NoRepositoryGroupId, Archived: archived));
        }

        return bands;
    }

    /// <summary>
    /// The band's hue, as the token the stylesheet knows it by.
    /// <para>
    /// A number in, a token name out, and nothing in between — which of the sanctioned
    /// hues a repository wears was settled in Settings, because it is a fact about the
    /// repository rather than about this plan and because three other surfaces are
    /// reading the same answer. See
    /// <c>.devbook/design/color-scheme.md#band-identity-tokens</c>.
    /// </para>
    /// <para>
    /// It says which repository and nothing else — no status, no severity, no priority
    /// — and it is never the only thing saying it: the band is labelled with its alias
    /// down its own side and every bar names its band in its accessible name. Null is
    /// a neutral band, which is what the milestone and no-repository bands get: a hue
    /// here means "which repository", and neither of those is one.
    /// </para>
    /// </summary>
    private static string? BandColour(int? hue) =>
        hue is null ? null : $"var(--color-band-{hue})";

    /// <summary>
    /// A group is handed no colour, deliberately.
    /// <para>
    /// `.devbook/design/color-scheme.md` allows the product exactly one saturated hue and
    /// forbids a second semantic palette, so six separable band colours are not
    /// available to spend here. A colourless group draws neutral, which the library
    /// documents as "nobody said" rather than as another category — and priority is
    /// carried by the shade ramp below, which is an ordinal ramp of the one hue and
    /// is what that file does allow.
    /// </para>
    /// </summary>
    private static RoadmapBar Bar(
        ItemPart part,
        IReadOnlyList<string> alsoIn,
        string rowId,
        HashSet<Guid> contradicting,
        List<PlannedRepository> configured,
        bool noTask,
        bool overdue) =>
        new(
            part.BarId,
            rowId,
            part.Item.Title,
            part.Start,
            part.End,
            Shade(part.Item.Priority),
            Facets(part.Item, part.Aliases, configured),
            Detail(part.Item, contradicting, part.PartCount, part.IsSegment, part.DrawnFrom, noTask, overdue ? part.End : null, part.HiddenParts, part.PartIndex, alsoIn),
            Locked: part.DrawnFrom is not null,
            Steps: part.Steps,
            // Work in flight has a start that is a fact and an end that is a forecast, so
            // the end alone may be dragged to pin it. Every part still open offers it — an
            // earlier part too, whose end moves the item's by as much (PinnedEndFor). A part
            // drawn where its work ran is history, and stays put.
            EndResizable: part.DrawnFrom is { Finished: false, Ran: false },
            Tentative: noTask,
            Overdue: overdue,
            // A part whose counted tasks are all done, in a finished item or beside a part
            // still in flight (requirements.plan.md#requirement-a-finished-part-is-drawn-as-done).
            Done: part.DrawnFrom is { Finished: true } or { Ran: true },
            // The item's id is the key its parts share: the timeline compares it and
            // never parses it, so the bar-id grammar stays this view's.
            PartOf: part.PartCount > 1 ? part.Item.Id.ToString() : null,
            PartIndex: part.PartIndex,
            PartCount: part.PartCount);

    /// <summary>The bands, other than its own, that <paramref name="part"/>'s item has
    /// other drawn parts in, in part order and once each, by the name the band is
    /// headed with.</summary>
    private static List<string> AlsoIn(ItemPart part, Dictionary<Guid, List<string>> drawnBandsOf) =>
        drawnBandsOf.TryGetValue(part.Item.Id, out var bands)
            ? [.. bands
                .Where(band => !string.Equals(band, part.GroupId, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(band => band == NoRepositoryGroupId ? NoRepositoryGroupTitle : band)]
            : [];

    /// <summary>
    /// Whether a part's drawn window has passed with its work still open: it ended before
    /// today, its item is not finished, and its own tasks have not all run. The idea is the
    /// Insights view's Overdue (<c>insights/features.md#whether-each-plan-will-land-in-its-window</c>),
    /// but the window it is judged against is not: Insights reads the item's stored
    /// window, and this reads the window the bar is drawn in.
    /// <para>
    /// The two part ways for work in flight. A part drawn from work in flight runs to a
    /// forecast that ends on or after today, so it is never flagged here — even where its
    /// item's stored window has already ended and Insights calls it Behind. Work laid
    /// out from today by effort ends on or after today too, so in practice it is the
    /// hand-placed and due-dated windows that qualify.
    /// </para>
    /// <para>
    /// The plain rule, even for work with no task or no estimate yet: Insights calls
    /// that "Not sized", but on a timeline the bar that ends left of the today line is late
    /// whatever its size. Without a forecast there is no today to read against, and nothing
    /// is claimed.
    /// </para>
    /// </summary>
    private static bool IsOverdue(ItemPart part, RoadmapForecast? forecast) =>
        forecast is not null
        && part.End < forecast.Today
        && part.DrawnFrom is not ({ Finished: true } or { Ran: true });

    /// <summary>
    /// Whether nothing in the backlog carries an item out yet: no task linked to it
    /// that still exists, and none gathered by its tag. The whole item's answer, not a
    /// part's — work filed in one repository makes every band's part of the item real.
    /// <para>
    /// Unanswerable without the gathered work, and then it is not claimed: a plan read
    /// with no rollups at all would otherwise draw every bar as untouched intent.
    /// </para>
    /// </summary>
    private static bool HasNoTask(RoadmapItemDto item, IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? rollups) =>
        rollups is not null
        && (rollups.GetValueOrDefault(item.Id)?.BacklogEntries.Count ?? 0) == 0;

    /// <summary>
    /// How a part drawn from its work was drawn, where the layout drew it there
    /// (<see cref="RoadmapItemParts"/>, <see cref="Layouts"/>).
    /// <para>
    /// A finished item is drawn where its work ran: each part from the day its first task
    /// was started to the day its last was ticked off. A finished plan is history, and a
    /// planned window is only what somebody hoped: drawing it where it really ran is what
    /// lets a reader scroll back and see how long the work took.
    /// </para>
    /// <para>
    /// An item in flight — something started or done, something still open — is drawn part
    /// by part: a begun part from the day its work began to a forecast of its open points
    /// at its own repository's pace, a done part where it ran, a part not begun after what
    /// it waits on. A pinned end draws the part that ends latest to the pin and keeps that
    /// part's forecast for its detail.
    /// </para>
    /// <para>
    /// Either way the bar is locked: its dates are read off the work, so dragging them
    /// would change nothing the next draw keeps. A part nobody has started that the import
    /// sized by its effort is not drawn from work: it is not locked, and moving it places
    /// the whole item by hand.
    /// </para>
    /// </summary>
    /// <param name="Finished">Every task of the item is done.</param>
    /// <param name="Ran">This part's tasks are all done, in an item still in flight.</param>
    /// <param name="Pinned">A person's pinned end draws this part's end.</param>
    /// <param name="Forecast">Where this part's open work is forecast to be done.</param>
    /// <param name="Pace">The pace this part's work goes at.</param>
    /// <param name="Begun">Some of this part's own tasks are in progress or done. Said per
    /// part, not per item: in an item in flight, a part nobody has started is placed after
    /// what it waits on, and is not drawn from work that began in another part.</param>
    /// <param name="Empty">A repository the item names that holds none of its tasks, drawn
    /// over the window the other parts make.</param>
    /// <param name="CompletedOn">The day a person completed an item no task carries: finished,
    /// and drawn where it was planned, because no task says where the work ran.</param>
    private sealed record DrawnFrom(
        bool Finished,
        bool Ran = false,
        bool Pinned = false,
        DateOnly? Forecast = null,
        decimal? Pace = null,
        bool Begun = false,
        bool Empty = false,
        DateOnly? CompletedOn = null);

    /// <summary>
    /// The item's gathered tasks as the steps drawn inside its bar (ADR 0013,
    /// ruling 6).
    /// <para>
    /// Tasks only. A devbook chapter is gathered too, but it is a reference, not a
    /// step of the work: it has no status to colour and no place in an order of
    /// <c>after:</c> edges. So the bar's fill and its "n unestimated" count are the
    /// tasks' figures, and a chapter the item references changes neither.
    /// </para>
    /// <para>
    /// Ordered by the tasks' own dependencies through
    /// <see cref="RoadmapRollup.InDependencyOrder"/>, which considers only edges
    /// between tasks this item gathered. Nothing is stored: order, status and
    /// progress are all read off the rollup each time the plan is drawn.
    /// </para>
    /// </summary>
    private static IReadOnlyList<RoadmapStep> Steps(IReadOnlyList<RoadmapGatheredLink> ordered)
    {
        // TryAdd rather than ToDictionary: the rollup has normally de-duplicated the
        // keys already, and a drawing is not the place to throw if it had not.
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in ordered) titles.TryAdd(link.Key, link.Title);

        return
        [
            .. ordered.Select(link => new RoadmapStep(
                link.Key,
                link.Title,
                link.Effort,
                Tone(link.Progress),
                Word(link.Progress),
                WaitsFor(link, titles)))
        ];
    }

    /// <summary>The plan's progress onto the status badge's colours. The four words
    /// are the four the backlog's status badge already paints, so a step and the
    /// entry it stands for are the same colour.</summary>
    public static RoadmapStepTone Tone(RoadmapProgress? progress) => progress switch
    {
        RoadmapProgress.Planned => RoadmapStepTone.Draft,
        RoadmapProgress.Ready => RoadmapStepTone.Ready,
        RoadmapProgress.InProgress => RoadmapStepTone.InProgress,
        RoadmapProgress.Done => RoadmapStepTone.Done,
        _ => RoadmapStepTone.Unknown
    };

    private static string Word(RoadmapProgress? progress) => progress switch
    {
        RoadmapProgress.Planned => "Planned",
        RoadmapProgress.Ready => "Ready",
        RoadmapProgress.InProgress => "In progress",
        RoadmapProgress.Done => "Done",
        _ => "No status"
    };

    private static string? WaitsFor(RoadmapGatheredLink link, Dictionary<string, string> titles)
    {
        var names = link.Waits
            .Select(key => titles.TryGetValue(key, out var title) ? title : null)
            .OfType<string>()
            .ToList();

        return names.Count == 0 ? null : "After " + string.Join(", ", names);
    }

    /// <summary>
    /// Planning priority as a lightness step: critical strongest, low lightest.
    /// <para>
    /// An ordinal ramp of one hue, which is the one multi-value encoding the colour
    /// scheme permits. Shade is never the only carrier: the priority is written into
    /// the bar's accessible name and offered as a filter, so nothing here depends on
    /// telling four tints apart.
    /// </para>
    /// </summary>
    private static int Shade(PlanningPriority priority) => priority switch
    {
        PlanningPriority.Critical => 0,
        PlanningPriority.High => 1,
        PlanningPriority.Medium => 2,
        _ => 3
    };

    private static List<RoadmapFacet> Facets(RoadmapItemDto item, IReadOnlyList<string> aliases, List<PlannedRepository> configured)
    {
        var facets = new List<RoadmapFacet>();

        // The aliases this bar stands for. An item drawn once carries every one, so
        // filtering by a repository finds work that only mentions it second; one
        // repository's part of an item carries its own, so the filter shows that
        // repository's part and not its neighbour's.
        facets.AddRange(aliases.Select(alias => new RoadmapFacet("Repository", TitleFor(alias, configured))));
        facets.Add(new RoadmapFacet("Priority", Word(item.Priority)));
        facets.Add(new RoadmapFacet("Lane", Lane(item.Lane)));

        // The tag the item carries, so the timeline can filter by it — and so work
        // grouped under one tag is found together. Only when there is one to show.
        if (!string.IsNullOrEmpty(item.Tag)) facets.Add(new RoadmapFacet("Tag", item.Tag));

        return facets;
    }

    private static string Detail(
        RoadmapItemDto item,
        HashSet<Guid> contradicting,
        int partCount,
        bool segment = false,
        DrawnFrom? drawnFrom = null,
        bool noTask = false,
        DateOnly? overdueSince = null,
        int hiddenParts = 0,
        int partIndex = 1,
        IReadOnlyList<string>? alsoIn = null)
    {
        var parts = new List<string>();

        // First, because it is the one line that asks the reader to act — and said in
        // words, because the warning drawn on the bar is hidden from a screen reader.
        if (overdueSince is { } ended)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Overdue: ended {ended:d MMM yyyy}"));
        }

        parts.Add($"{Word(item.Priority)} priority");

        // Said, because the outline a task-less bar is drawn with is not heard.
        if (noTask) parts.Add("no task yet");

        // Said, because a locked bar otherwise only says it cannot be moved, not why.
        if (drawnFrom is not null)
        {
            // A part of work in flight whose own tasks are all done is history too. Whether
            // the work began is the part's own answer: another part's begun work does not
            // make this one in progress (features.md#forecasting-work-in-flight).
            parts.Add(drawnFrom switch
            {
                { CompletedOn: { } completed } => string.Create(
                    CultureInfo.InvariantCulture,
                    $"Completed {completed:d MMM yyyy}, drawn where it was planned"),
                { Finished: true } or { Ran: true } => "finished, drawn where the work ran",
                { Begun: true, Pinned: true } => "in progress, drawn from when the work began to the end you pinned",
                { Begun: true } => "in progress, drawn from when the work began to when what is left should be done",
                { Empty: true } => "no task in this repository yet, drawn over the window the other parts make",
                { Pinned: true } => "not started yet, placed after what it waits on to the end you pinned",
                _ => "not started yet, placed after what it waits on"
            });

            if (drawnFrom is { Pinned: true, Forecast: { } forecastEnd, Pace: { } pace })
            {
                parts.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Forecast: {forecastEnd:d MMM yyyy} at {Math.Round(pace, MidpointRounding.AwayFromZero):0} pt/wk"));
            }
        }

        if (!string.IsNullOrEmpty(item.Tag)) parts.Add($"tagged {item.Tag}");

        // Said in words, because the other parts sit in bands a reader may not reach.
        if (partCount > 1)
        {
            // Which part, and where the others are — the chip on the bar says the first
            // half to the eye alone. A part in an archived repository is taken off the
            // chart while show archived is off, so it is counted rather than named: nothing
            // else says where it went, and naming it would send the reader to a band that
            // is not drawn.
            parts.Add(string.Join(" · ", new[]
            {
                string.Create(CultureInfo.InvariantCulture, $"Part {partIndex} of {partCount}"),
                segment ? "handed over between repositories" : null,
                alsoIn is { Count: > 0 } ? $"also in {string.Join(", ", alsoIn)}" : null,
                hiddenParts > 0 ? $"{hiddenParts} in an archived repository and not drawn" : null
            }.OfType<string>()));
        }

        if (item.DependsOn.Count > 0)
        {
            parts.Add(item.DependsOn.Count == 1 ? "waits for 1 thing" : $"waits for {item.DependsOn.Count} things");
        }

        // Said in words as well as drawn as a doubling-back arrow, because the arrow
        // is the one thing on this chart a reader cannot get to with a keyboard.
        if (contradicting.Contains(item.Id)) parts.Add("starts before what it waits for has finished");

        if (item.TaskId is not null) parts.Add("linked to a backlog entry");

        // A count rather than the references themselves: the detail is a summary,
        // and a chapter path is too long to belong on it.
        if (item.Knowledge.Count > 0)
        {
            parts.Add(item.Knowledge.Count == 1
                ? "references 1 devbook chapter"
                : $"references {item.Knowledge.Count} devbook chapters");
        }

        // One fact to a line: the timeline lists them in the tooltip and reads them
        // out as one sentence.
        return string.Join('\n', parts);
    }

    private static RoadmapMilestone Marker(
        RoadmapMilestoneDto milestone,
        string rowId,
        HashSet<Guid> contradicting,
        List<PlannedRepository> configured) =>
        new(
            milestone.Id.ToString(),
            rowId,
            milestone.Title,
            milestone.On,
            Marker(milestone.Kind),
            Detail(milestone, contradicting),
            milestone.IsPlanWide,
            // The marker stays in the dates band; the bands of the repositories it is
            // filed under are ruled at its date, so their work reads against it there.
            FiledUnder(milestone.RepositoryAliases, configured));

    private static string Detail(RoadmapMilestoneDto milestone, HashSet<Guid> contradicting)
    {
        var parts = new List<string> { Word(milestone.Kind) };

        // Said in words, because the line itself is drawn in an aria-hidden layer: a
        // reader who cannot see it still needs to know this date is read against
        // everything rather than against one band.
        if (milestone.IsPlanWide) parts.Add("read against the whole plan");

        if (contradicting.Contains(milestone.Id)) parts.Add("falls before what it waits for has finished");

        return string.Join('\n', parts);
    }

    /// <summary>Four kinds over three glyphs, with the kind always written into the
    /// accessible name. A shape is a hint here, not the fact.</summary>
    private static RoadmapMarker Marker(MilestoneKind kind) => kind switch
    {
        MilestoneKind.Release => RoadmapMarker.Star,
        MilestoneKind.Freeze => RoadmapMarker.Square,
        _ => RoadmapMarker.Diamond
    };

    /// <summary>
    /// Arrows run from the thing that has to land first to the thing waiting, which
    /// is the direction the library draws. An edge whose end is not on screen is left
    /// out rather than pointing at nothing.
    /// <para>
    /// Every drawn part of the waiting node gets an arrow: from the part of what it
    /// waits for in the same band when there is one, else from that node's first
    /// part — so work split across repositories reads as waiting within each.
    /// </para>
    /// </summary>
    private static List<RoadmapLink> Links(
        RoadmapPlanDto plan,
        Dictionary<Guid, List<(string Id, string GroupId, DateOnly Start, DateOnly End)>> placed,
        HashSet<Guid> segmented) =>
    [
        .. from node in plan.Items
               .Select(item => (item.Id, item.DependsOn))
               .Concat(plan.Milestones.Select(milestone => (milestone.Id, milestone.DependsOn)))
           where placed.ContainsKey(node.Id)
           from dependsOnId in node.DependsOn
           where placed.ContainsKey(dependsOnId)
           from link in Between(placed[dependsOnId], placed[node.Id], segmented.Contains(dependsOnId) || segmented.Contains(node.Id))
           select link
    ];

    /// <summary>
    /// The arrows for one dependency. Between parts that run side by side, one per
    /// band, as <see cref="Links"/> describes. Once either end is a sequence of segments that would be an arrow
    /// into the middle of a hand-over, so it is one arrow instead: from where the work
    /// waited for finishes last to where the waiting work starts first.
    /// </summary>
    private static IEnumerable<RoadmapLink> Between(
        List<(string Id, string GroupId, DateOnly Start, DateOnly End)> before,
        List<(string Id, string GroupId, DateOnly Start, DateOnly End)> waiting,
        bool sequenced)
    {
        if (sequenced)
        {
            var last = before.OrderByDescending(part => part.End).First();
            var first = waiting.OrderBy(part => part.Start).First();
            yield return new RoadmapLink(last.Id, first.Id);
            yield break;
        }

        foreach (var part in waiting)
        {
            var source = before.FirstOrDefault(candidate => candidate.GroupId == part.GroupId).Id ?? before[0].Id;
            yield return new RoadmapLink(source, part.Id);
        }
    }

    private static string TitleFor(string alias, List<PlannedRepository> configured) =>
        Matching(alias, configured)?.Title ?? alias;

    private static string Word(PlanningPriority priority) => priority switch
    {
        PlanningPriority.Low => "Low",
        PlanningPriority.Medium => "Medium",
        PlanningPriority.High => "High",
        _ => "Critical"
    };

    private static string Word(MilestoneKind kind) => kind switch
    {
        MilestoneKind.Release => "Release",
        MilestoneKind.Freeze => "Freeze",
        MilestoneKind.Review => "Review",
        _ => "Commitment"
    };
}
