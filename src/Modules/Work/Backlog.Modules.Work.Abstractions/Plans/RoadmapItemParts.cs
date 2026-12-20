using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Abstractions.Plans;

/// <summary>
/// One roadmap item laid out one part per repository, each at its own repository's pace;
/// worked out on every reading and never stored.
/// </summary>
/// <remarks>
/// Rule: .devbook/domain/work/domain.md#part (local ADR 0096 §6, local ADR 0096). One rule for every
/// place a part is formed, here rather than in the module for the reason
/// <see cref="EffortWindow"/> is: the view and the readers reach the plan through the abstractions.
/// </remarks>
public static class RoadmapItemParts
{
    /// <summary><paramref name="item"/>'s parts and the window they make.</summary>
    /// <param name="item">The item as stored.</param>
    /// <param name="rollup">What it gathered, or <c>null</c> when that was not read.</param>
    /// <param name="paces">The pace in use per repository, and the working week every part is counted through.</param>
    /// <param name="today">The day open work is placed from; <c>null</c> places nothing and draws the stored window.</param>
    /// <param name="bandOf">The band a stored repository name lands in, or <c>null</c> for none;
    /// <see cref="PacesInUseDto.AliasOf"/> when not given.</param>
    /// <param name="floor">The earliest day a part not begun may start; today when not given, never earlier.</param>
    /// <param name="startsOn">A start a person has just chosen, before which no open part opens; only the importer passes one.</param>
    public static RoadmapItemLayout Of(
        RoadmapItemDto item,
        RoadmapItemRollupDto? rollup,
        PacesInUseDto paces,
        DateOnly? today,
        Func<string, string?>? bandOf = null,
        DateOnly? floor = null,
        DateOnly? startsOn = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(paces);

        bandOf ??= paces.AliasOf;

        var bands = BandsOf(item, bandOf);
        var links = rollup is null ? [] : RoadmapRollup.InDependencyOrder(rollup.BacklogEntries);

        // The bands each task is filed in, by index; first appearance of a key wins.
        var bandsOfTask = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<RoadmapGatheredLink>();
        foreach (var link in links)
        {
            if (bandsOfTask.ContainsKey(link.Key)) continue;

            var filed = link.Repositories
                .Select(name => IndexOf(bands, bandOf(name)))
                .Where(index => index >= 0)
                .Distinct()
                .Order()
                .ToList();

            if (filed.Count == 0) filed.Add(0);

            bandsOfTask[link.Key] = filed;
            ordered.Add(link);
        }

        ShareOut(ordered, bandsOfTask);

        var placement = PlacementOf(item, ordered, today);

        // A pace nobody could divide by places nothing: the work is not counted at no pace.
        if (placement is PartsPlacement.ByEffort or PartsPlacement.FromWork && bands.Any(band => paces.PaceOf(band.Name) <= 0))
        {
            placement = PartsPlacement.Stored;
        }

        if (placement is PartsPlacement.Stored) return Stored(item, bands, ordered, bandsOfTask, paces);

        // Completed by hand: no task says where the work ran, so it is drawn where it was
        // planned, every part of it finished.
        if (placement is PartsPlacement.WhereItRan && ordered.Count == 0)
        {
            var kept = Stored(item, bands, ordered, bandsOfTask, paces);
            return kept with { Placement = PartsPlacement.WhereItRan, Parts = [.. kept.Parts.Select(part => part with { Ran = true })] };
        }

        var segments = Segments(ordered, bandsOfTask);
        var placed = new List<RoadmapItemPart>();

        foreach (var segment in segments)
        {
            var band = bands[segment.Band];
            var part = new RoadmapItemPart(
                band.Name,
                band.Aliases,
                segment.Phase,
                segment.Links,
                item.Start,
                item.End,
                paces.PaceOf(band.Name),
                segment.WaitsOn);

            placed.Add(placement is PartsPlacement.WhereItRan
                ? WhereItRan(part, item, today)
                : Placed(part, placed, today!.Value, floor, startsOn, paces.Week));
        }

        if (placement is PartsPlacement.FromWork && item.EndPinned) Pin(placed, item.End);

        var start = placed.Min(part => part.Start);
        var end = placed.Max(part => part.End);

        // A repository the item names that holds none of its tasks draws over the window
        // the others make, so the item still shows it is filed there.
        var held = segments.Select(segment => segment.Band).ToHashSet();
        for (var index = 0; index < bands.Count; index++)
        {
            if (held.Contains(index)) continue;
            placed.Add(new RoadmapItemPart(bands[index].Name, bands[index].Aliases, 0, [], start, end, paces.PaceOf(bands[index].Name), []));
        }

        return new RoadmapItemLayout(placement, placed, start, end);
    }

    /// <summary>
    /// How the item's parts are placed: finished when no task carries it and a person
    /// completed it (<see cref="RoadmapItemCompletion"/>), over the stored window when
    /// nothing else was gathered or there is no today to place from; where the work ran once
    /// it is all done; from the work once some of it has begun; by effort while the import
    /// still sizes the window; otherwise — a due date or a person placed it — over the
    /// stored window.
    /// </summary>
    private static PartsPlacement PlacementOf(RoadmapItemDto item, List<RoadmapGatheredLink> ordered, DateOnly? today)
    {
        if (ordered.Count == 0) return item.CompletedOn is null ? PartsPlacement.Stored : PartsPlacement.WhereItRan;
        if (ordered.All(link => link.IsDone)) return PartsPlacement.WhereItRan;
        if (today is null) return PartsPlacement.Stored;
        if (ordered.Any(IsBegun)) return PartsPlacement.FromWork;

        return EffortWindow.IsDerived(item) ? PartsPlacement.ByEffort : PartsPlacement.Stored;
    }

    /// <summary>
    /// A part of work not yet finished, placed after the parts before it in the list it waits
    /// on; a <paramref name="chosen"/> start raises the floor of every open part to it.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.plan.md#placing-a-plan-in-time</remarks>
    private static RoadmapItemPart Placed(
        RoadmapItemPart part,
        List<RoadmapItemPart> before,
        DateOnly today,
        DateOnly? floor,
        DateOnly? chosen,
        WorkingHours week)
    {
        var earliest = Max(today, floor ?? today);
        if (chosen is { } held) earliest = Max(earliest, held);
        foreach (var waited in part.WaitsOn) earliest = Max(earliest, before[waited].End.AddDays(1));

        var planned = EffortWindow.FirstWorkedDay(earliest, week);

        if (part.Links.All(link => link.IsDone))
        {
            var ran = Ran(part.Links);
            var start = ran.Start ?? planned;
            return part with { Start = start, End = Max(start, ran.End ?? today), Ran = true };
        }

        if (!part.Links.Any(IsBegun))
        {
            var effort = part.Links.Sum(link => Math.Max(0, link.Effort ?? 0));
            return part with { Start = planned, End = EffortWindow.EndFrom(planned, effort, part.Pace, week) };
        }

        var began = part.Links.Where(IsBegun).Select(link => link.StartedOn ?? link.CreatedOn).Where(day => day is not null).Min();
        var from = began is { } day && day < planned ? day : planned;

        // A start a person chose after the work began wins: the part opens there, or on
        // the first worked day after it.
        if (chosen is { } opens && from < opens) from = Min(planned, EffortWindow.FirstWorkedDay(opens, week));
        var openFrom = EffortWindow.FirstWorkedDay(Max(today, from), week);
        var open = part.Links.Where(link => !link.IsDone).Sum(link => Math.Max(0, link.Effort ?? 1));
        var forecast = EffortWindow.ForecastEnd(openFrom, open, part.Pace, week);

        return part with { Start = from, End = forecast, Begun = true, OpenFrom = openFrom, Forecast = forecast };
    }

    /// <summary>A part of a finished item, drawn where its work ran. When nothing says when
    /// it began, the item's start stands; when nothing says when it ended, the item's end —
    /// never after today, because finished work cannot end in the future.</summary>
    private static RoadmapItemPart WhereItRan(RoadmapItemPart part, RoadmapItemDto item, DateOnly? today)
    {
        var ran = Ran(part.Links);
        var start = ran.Start ?? item.Start;
        var end = ran.End ?? (today is { } day && day < item.End ? day : item.End);

        return part with { Start = start, End = Max(start, end), Ran = true };
    }

    /// <summary>
    /// A person's pinned end, drawn on the open part that ends latest — on every one, when
    /// several tie — and never before the first day its open work can be drawn on. Every
    /// other part keeps its own forecast, and the moved part keeps its own beside the pin
    /// (Q2 of the 2026-10-07 amendment).
    /// </summary>
    private static void Pin(List<RoadmapItemPart> parts, DateOnly pinned)
    {
        var open = parts.Where(part => !part.Ran).ToList();
        if (open.Count == 0) return;

        var latest = open.Max(part => part.End);
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            if (part.Ran || part.End != latest) continue;

            parts[index] = part with { End = Max(pinned, part.OpenFrom ?? part.Start), Forecast = part.End };
        }
    }

    /// <summary>When a part's work ran: the earliest start its tasks say — a task's own
    /// started day, else the day it was created — to the latest completion.</summary>
    private static (DateOnly? Start, DateOnly? End) Ran(IReadOnlyList<RoadmapGatheredLink> links) =>
    (
        links.Select(link => link.StartedOn ?? link.CreatedOn).Where(day => day is not null).Min(),
        links.Select(link => link.CompletedOn).Where(day => day is not null).Max()
    );

    private static bool IsBegun(RoadmapGatheredLink link) =>
        link.Progress is RoadmapProgress.InProgress or RoadmapProgress.Done;

    /// <summary>One part per band, each over the item's stored window, holding every task
    /// filed in that band — a stored window is one window, so the work is not cut into
    /// the phases of a hand-over.</summary>
    private static RoadmapItemLayout Stored(
        RoadmapItemDto item,
        List<(string? Name, IReadOnlyList<string> Aliases)> bands,
        List<RoadmapGatheredLink> ordered,
        Dictionary<string, List<int>> bandsOfTask,
        PacesInUseDto paces)
    {
        List<RoadmapItemPart> parts =
        [
            .. bands.Select((band, index) => new RoadmapItemPart(
                band.Name,
                band.Aliases,
                0,
                [.. ordered.Where(link => bandsOfTask[link.Key].Contains(index))],
                item.Start,
                item.End,
                paces.PaceOf(band.Name),
                []))
        ];

        return new RoadmapItemLayout(PartsPlacement.Stored, parts, item.Start, item.End);
    }

    /// <summary>The bands the item's own repository names land in, in the order it names
    /// them and once each, or the one no-repository band when they land in none.</summary>
    private static List<(string? Name, IReadOnlyList<string> Aliases)> BandsOf(RoadmapItemDto item, Func<string, string?> bandOf)
    {
        var bands = item.RepositoryAliases
            .Select(name => (Name: name, Band: bandOf(name)))
            .Where(entry => entry.Band is not null)
            .GroupBy(entry => entry.Band!, StringComparer.OrdinalIgnoreCase)
            .Select(group => ((string?)group.Key, (IReadOnlyList<string>)[.. group.Select(entry => entry.Name)]))
            .ToList();

        if (bands.Count == 0) bands.Add((null, [.. item.RepositoryAliases]));

        return bands;
    }

    private static int IndexOf(List<(string? Name, IReadOnlyList<string> Aliases)> bands, string? band) =>
        band is null ? -1 : bands.FindIndex(entry => string.Equals(entry.Name, band, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The tasks grouped into one segment per band and phase, every segment after the
    /// segments it waits on. A wait the ordering released to break a circle, or one on work
    /// not gathered, counts as nothing, so the segments never wait in a circle.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#part</remarks>
    private static List<Segment> Segments(List<RoadmapGatheredLink> ordered, Dictionary<string, List<int>> bandsOfTask)
    {
        var phaseOf = new Dictionary<(string Key, int Band), int>(new TaskInBand());

        foreach (var link in ordered)
        {
            foreach (var band in bandsOfTask[link.Key])
            {
                var phase = 0;

                foreach (var wait in link.Waits)
                {
                    if (string.IsNullOrEmpty(wait) || !bandsOfTask.TryGetValue(wait, out var waitBands)) continue;

                    foreach (var waitBand in waitBands)
                    {
                        if (!phaseOf.TryGetValue((wait, waitBand), out var before)) continue;

                        phase = Math.Max(phase, before + (waitBand == band ? 0 : 1));
                    }
                }

                phaseOf[(link.Key, band)] = phase;
            }
        }

        var segments = ordered
            .SelectMany(link => bandsOfTask[link.Key].Select(band => (Band: band, Phase: phaseOf[(link.Key, band)], Link: link)))
            .GroupBy(entry => (entry.Phase, entry.Band))
            .OrderBy(group => group.Key.Phase)
            .ThenBy(group => group.Key.Band)
            .Select(group => (group.Key.Phase, group.Key.Band, Links: group.Select(entry => entry.Link).ToList()))
            .ToList();

        var indexOf = new Dictionary<(int Phase, int Band), int>();
        for (var index = 0; index < segments.Count; index++) indexOf[(segments[index].Phase, segments[index].Band)] = index;

        return
        [
            .. segments.Select(segment => new Segment(
                segment.Phase,
                segment.Band,
                segment.Links,
                [.. segment.Links
                    .SelectMany(link => link.Waits)
                    .Where(wait => !string.IsNullOrEmpty(wait) && bandsOfTask.ContainsKey(wait))
                    .SelectMany(wait => bandsOfTask[wait]
                        .Where(band => phaseOf.ContainsKey((wait, band)))
                        .Select(band => (Phase: phaseOf[(wait, band)], Band: band)))
                    .Where(target => target.Phase < segment.Phase)
                    .Select(target => indexOf[target])
                    .Distinct()
                    .Order()]))
        ];
    }

    /// <summary>
    /// Narrows each shared task to the bands that carry it: of the bands it is filed in,
    /// those still holding open own tasks; else those whose own work ended last; else, when
    /// none of them had own tasks, all of them. An own task is one filed in one band only.
    /// So a band whose own work is done is drawn finished while the shared work goes on
    /// elsewhere, and shared work left alone stays with the band that worked last.
    /// </summary>
    private static void ShareOut(List<RoadmapGatheredLink> ordered, Dictionary<string, List<int>> bandsOfTask)
    {
        var own = ordered.Where(link => bandsOfTask[link.Key].Count == 1).ToList();
        if (own.Count == ordered.Count) return;

        var openOwn = own.Where(link => !link.IsDone).Select(link => bandsOfTask[link.Key][0]).ToHashSet();
        var ownEnded = own
            .Where(link => link.IsDone)
            .GroupBy(link => bandsOfTask[link.Key][0])
            .ToDictionary(group => group.Key, group => group.Max(link => link.CompletedOn));

        foreach (var link in ordered)
        {
            var filed = bandsOfTask[link.Key];
            if (filed.Count < 2) continue;

            var open = filed.Where(openOwn.Contains).ToList();
            if (open.Count > 0)
            {
                bandsOfTask[link.Key] = open;
                continue;
            }

            var ended = filed.Where(ownEnded.ContainsKey).ToList();
            if (ended.Count == 0) continue;

            var last = ended.Max(band => ownEnded[band]);
            bandsOfTask[link.Key] = [.. ended.Where(band => ownEnded[band] == last)];
        }
    }

    private static DateOnly Max(DateOnly first, DateOnly second) => first > second ? first : second;

    private static DateOnly Min(DateOnly first, DateOnly second) => first < second ? first : second;

    private sealed record Segment(int Phase, int Band, IReadOnlyList<RoadmapGatheredLink> Links, IReadOnlyList<int> WaitsOn);

    /// <summary>A task's key — compared without regard to case, as the gathering compares
    /// it — in one band.</summary>
    private sealed class TaskInBand : IEqualityComparer<(string Key, int Band)>
    {
        public bool Equals((string Key, int Band) x, (string Key, int Band) y) =>
            x.Band == y.Band && string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Key, int Band) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key), obj.Band);
    }
}

/// <summary>How an item's parts were placed.</summary>
public enum PartsPlacement
{
    /// <summary>Every part over the item's stored window: a due date or a person placed
    /// it, nothing was gathered, or nothing was placed from today.</summary>
    Stored,

    /// <summary>Each part placed by its effort at its own pace, after what it waits on —
    /// an item the import still sizes by its effort, whose work has not begun.</summary>
    ByEffort,

    /// <summary>Work in flight: each begun part from the day its work began to a forecast
    /// of its open points, each part not begun placed by its effort, each done part where
    /// it ran.</summary>
    FromWork,

    /// <summary>Finished: each part where its work ran — or, for an item no task carries
    /// that a person completed, each part over the window it was planned in.</summary>
    WhereItRan
}

/// <summary>One repository's part of a roadmap item, or one phase of it when the work hands
/// over between repositories and back (.devbook/domain/work/domain.md#part).</summary>
/// <param name="Band">The configured alias it is drawn under; <c>null</c> for the no-repository band.</param>
/// <param name="Aliases">The item's own repository names that land in this band.</param>
/// <param name="Phase">From 0: the hand-overs between repositories on the longest chain of waits to its tasks.</param>
/// <param name="Links">Its tasks, in dependency order.</param>
/// <param name="Start">The first day it is drawn on.</param>
/// <param name="End">The last day it is drawn on.</param>
/// <param name="Pace">Its repository's pace in use, in story points a working week.</param>
/// <param name="WaitsOn">The positions in <see cref="RoadmapItemLayout.Parts"/> of the parts it waits on, each earlier.</param>
public sealed record RoadmapItemPart(
    string? Band,
    IReadOnlyList<string> Aliases,
    int Phase,
    IReadOnlyList<RoadmapGatheredLink> Links,
    DateOnly Start,
    DateOnly End,
    decimal Pace,
    IReadOnlyList<int> WaitsOn)
{
    /// <summary>Its tasks are all done, and it is drawn where that work ran.</summary>
    public bool Ran { get; init; }

    /// <summary>Some of its tasks are in progress or done, and some still open.</summary>
    public bool Begun { get; init; }

    /// <summary>The first day its open work is counted from, for a begun part.</summary>
    public DateOnly? OpenFrom { get; init; }

    /// <summary>Where its open work is forecast to be done, for a begun part — kept when a
    /// pinned end draws the part elsewhere, so the pin does not hide what the pace says.</summary>
    public DateOnly? Forecast { get; init; }

    /// <summary>A repository the item names that holds none of its tasks; drawn over the
    /// item's window.</summary>
    public bool Empty => Links.Count == 0;
}

/// <summary>An item's parts, and the window they make: the earliest part start to the
/// latest part end.</summary>
/// <param name="Placement">How the parts were placed.</param>
/// <param name="Parts">The parts, every part after the parts it waits on: by phase, then
/// in the order the item names its repositories.</param>
/// <param name="Start">The earliest part start.</param>
/// <param name="End">The latest part end.</param>
public sealed record RoadmapItemLayout(
    PartsPlacement Placement,
    IReadOnlyList<RoadmapItemPart> Parts,
    DateOnly Start,
    DateOnly End)
{
    /// <summary>Whether the work hands over from one repository to another.</summary>
    public bool HandsOver => Parts.Any(part => part.Phase > 0);
}
