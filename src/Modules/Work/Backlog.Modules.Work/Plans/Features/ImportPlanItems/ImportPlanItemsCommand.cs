using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.ImportPlanItems;

/// <summary>
/// Lays the plan-level entries of an imported document out on the roadmap: one
/// Roadmap Item per entry, found again by its tag (ADR 0013, rulings 2, 4 and 5).
/// <para>
/// A person pressing Import is a person changing the plan, so this is a command like
/// every other edit — not a reaction to anything the task side published. The caller has
/// already parsed the document and already written its tasks; it hands over the
/// entries and the tags those tasks were written under, and nothing of the parser's
/// crosses. The work itself is read back through the plan side's own gathering
/// (<see cref="IRoadmapItemRollup"/>) — the one the roadmap draws from, with each task's
/// repositories and waits — so the import lays an item out part by part exactly as
/// the roadmap reads it (ADR 0013, ruling 3).
/// </para>
/// </summary>
/// <param name="Entries">The document's plan-level entries, in document order.</param>
/// <param name="GatheredEffort">The plan tags the import wrote tasks under. A tag here
/// that no entry names still lays out again the item carrying it while that item is
/// still effort-placed — a task-level re-import under an existing item (ADR 0013,
/// ruling 5). The effort each carries is not what places the window: the gathered work
/// is.</param>
/// <param name="CreateIfMissing">Entries to lay out only when no item carries their
/// tag yet — the Import dialog's "Lay out on the roadmap" for a document that wrote
/// no <c>plan</c> entry (ruling 3). An item already there is left to the
/// re-lengthening above: an entry the importer made up does not get to rewrite a
/// title a person may have chosen.</param>
public sealed record ImportPlanItemsCommand(
    IReadOnlyList<PlanImportEntryDto> Entries,
    IReadOnlyList<PlanTagEffortDto>? GatheredEffort = null,
    IReadOnlyList<PlanImportEntryDto>? CreateIfMissing = null);

/// <summary>
/// Upserts by tag, wires dependencies in two passes, and places every window that is
/// still the importer's.
/// <para>
/// All or nothing. The plan is loaded whole, edited in memory, and saved whole only
/// when every edit was allowed; a refusal returns before the save, so a document with
/// one circular <c>after:</c> leaves the stored plan exactly as it was rather than
/// half imported.
/// </para>
/// <para>
/// Nothing is ever deleted. A plan the document stopped describing stays planned:
/// the roadmap is one source of items among several, and taking work off it is a
/// person's own gesture.
/// </para>
/// </summary>
public sealed class ImportPlanItemsCommandHandler(
    IRoadmapPlanRepository plans,
    IPlanningVelocity velocity,
    IRoadmapItemRollup rollups,
    TimeProvider clock,
    RoadmapPlanGate gate) : ICommandHandler<ImportPlanItemsCommand, Result<PlanImportResultDto>>
{
    public async Task<Result<PlanImportResultDto>> Handle(
        ImportPlanItemsCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var held = await gate.EnterAsync(cancellationToken);
        var plan = await plans.LoadAsync(cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        // Every pace read once: each item is placed at the pace of the repositories it
        // is filed under, and asking per item would read the backlog once per item.
        var paces = await velocity.ReadPacesInUseAsync(cancellationToken);

        var skipped = new List<string>();
        var ambiguous = new List<AmbiguousPlanTagDto>();
        var unresolved = new List<UnresolvedPlanDependencyDto>();
        var scheduled = new List<RoadmapItemScheduledDto>();

        // Pass one: match every entry to its item, or create it, and learn every local
        // id before any after: is read — an entry may wait on one written below it.
        var touched = new List<Touched>();
        var byLocalId = new Dictionary<string, Guid>(StringComparer.Ordinal);

        foreach (var entry in EntriesToLayOut(plan, command))
        {
            if (string.IsNullOrWhiteSpace(entry.Tag))
            {
                skipped.Add(entry.Title);
                continue;
            }

            var tag = PlanningTag.Of(entry.Tag);
            var matched = Match(plan, entry, tag, ambiguous);
            Error? failure = matched switch
            {
                Ok<Touched>(var current) => Matched(current, LocalIdOf(entry, tag)),
                Error error => error,
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        // Pass two: the document's dependencies replace each item's set. Cleared
        // first, all of them, so a re-import that reverses an edge is not mistaken
        // for a cycle half-way through.
        foreach (var current in touched) plan.ClearDependencies(current.Item.Id);

        foreach (var current in touched)
        {
            foreach (var after in current.Entry.After ?? [])
            {
                var dependsOn = Resolve(plan, byLocalId, after);
                if (dependsOn is null)
                {
                    unresolved.Add(new UnresolvedPlanDependencyDto(current.Item.Tag.Value, after));
                    continue;
                }

                // The aggregate's own invariant decides. A refusal ends the import
                // before anything is saved: the whole batch, not the one edge.
                var added = plan.AddDependency(current.Item.Id, dependsOn.Value);
                if (added is Error refused) return refused;
                if (added is Failure notAdded) return notAdded;
            }
        }

        // Placement, predecessors first, so an item starts after what it waits on as
        // that now stands — part by part, each repository's part at its own pace, over
        // the work Tasks has just written. The whole plan's work is gathered once, after
        // Match has set each item's tag and repositories from its entry.
        var effort = EffortByTag(command.GatheredEffort);
        var gathered = await GatherAsync(plan, cancellationToken);

        foreach (var current in InDependencyOrder(touched))
        {
            var item = current.Item;
            if (item.PlacedByImport is null) continue; // moved by hand: kept, dates and all

            var (window, placement) = Place(plan, item, current.Entry.Due, gathered, paces, today, current.Entry.Start);

            var placed = plan.PlaceByImport(item.Id, window, placement);
            if (placed is Error unplaced) return unplaced;
            if (placed is Failure notPlaced) return notPlaced;

            // A start a person chose makes the window theirs, as dragging a bar does: the
            // keep-up projection would otherwise slide it back to today the next time the
            // roadmap opens.
            if (current.Entry.Start is not null)
            {
                var kept = plan.KeepAsPlaced(item.Id);
                if (kept is Error unkept) return unkept;
                if (kept is Failure notKept) return notKept;
            }

            if (current.Previous is null || current.Previous != item.Window)
            {
                scheduled.Add(item.Scheduled(current.Previous));
            }
        }

        var relengthened = Relengthen(plan, touched, effort.Keys, gathered, paces, today, scheduled);

        // A task-level import whose tags carry no item, or only hand-placed ones,
        // changed nothing — and a save that changes nothing is still a write the
        // other devices would sync.
        if (touched.Count > 0 || relengthened.Count > 0) await plans.SaveAsync(plan, cancellationToken);

        return Result.Success(new PlanImportResultDto(
            [.. touched.Where(current => current.Previous is null).Select(current => current.Item.ToDto())],
            [.. touched.Where(current => current.Previous is not null).Select(current => current.Item.ToDto())],
            skipped,
            ambiguous,
            unresolved,
            scheduled,
            relengthened));

        // The rest of pass one for an entry that matched; null lets the loop go on.
        Error? Matched(Touched current, string localId)
        {
            // Two entries of one document sharing a tag speak for one item, and the
            // later one wins — but an item this import created stays created.
            var earlier = touched.Find(other => other.Item.Id == current.Item.Id);
            if (earlier is not null)
            {
                touched.Remove(earlier);
                current = current with { Previous = earlier.Previous };
            }

            touched.Add(current);

            byLocalId.TryAdd(localId, current.Item.Id);
            return null;
        }
    }

    /// <summary>
    /// The document's entries, followed by each "create if missing" entry whose tag no
    /// item carries and no entry of the document names — so a laid-out tag is created
    /// once and an existing item is never revised from an entry the importer made up.
    /// </summary>
    private static IEnumerable<PlanImportEntryDto> EntriesToLayOut(RoadmapPlan plan, ImportPlanItemsCommand command)
    {
        var named = command.Entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Tag))
            .Select(entry => PlanningTag.Of(entry.Tag).Value)
            .ToHashSet(StringComparer.Ordinal);

        var missing = (command.CreateIfMissing ?? [])
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Tag))
            .Where(entry => named.Add(PlanningTag.Of(entry.Tag).Value))
            .Where(entry => plan.ItemsTagged(PlanningTag.Of(entry.Tag)).Count == 0);

        return command.Entries.Concat(missing);
    }

    /// <summary>
    /// Lays out again the item each gathered tag names that no entry of this import
    /// touched, while its window is still effort-placed (ADR 0013, ruling 5): placed the
    /// way the keep-up projection places it (<see cref="Place"/>) — work nobody has begun
    /// from the later of today and the day after its predecessors end, begun work from the
    /// day it began, each repository's part at its own pace. A due-date-placed item keeps
    /// the end the person wrote; a hand-placed one is untouched. When several items carry
    /// the tag, the first by creation order, as for an entry.
    /// </summary>
    private static List<RoadmapItemDto> Relengthen(
        RoadmapPlan plan,
        List<Touched> touched,
        IEnumerable<string> tags,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto> gathered,
        PacesInUseDto paces,
        DateOnly today,
        List<RoadmapItemScheduledDto> scheduled)
    {
        var relengthened = new List<RoadmapItemDto>();
        var done = touched.Select(current => current.Item.Id).ToHashSet();

        foreach (var tag in tags)
        {
            var carrying = plan.ItemsTagged(PlanningTag.Of(tag));
            if (carrying.Count == 0) continue;

            var item = carrying[0];
            if (!done.Add(item.Id) || item.PlacedByImport is not ImportPlacement.Effort) continue;

            var previous = item.Window;
            var (window, placement) = Place(plan, item, due: null, gathered, paces, today);
            if (window == previous) continue;

            var placed = plan.PlaceByImport(item.Id, window, placement);
            if (placed is Error or Failure) continue;

            scheduled.Add(item.Scheduled(previous));
            relengthened.Add(item.ToDto());
        }

        return relengthened;
    }

    /// <summary>
    /// Where the import places <paramref name="item"/>'s window, and the rule that placed
    /// it (ADR 0013, rulings 4 and 5 as amended on 2026-10-07).
    /// <para>
    /// The floor is the later of today and the day after the latest end among its
    /// predecessors as they now stand — at import as in the keep-up projection. A
    /// <paramref name="due"/> ends the window there. Otherwise the window is the envelope
    /// of the item's parts (<see cref="RoadmapProjection.One"/>): each repository's part
    /// counted at that repository's own pace, after the parts it waits on, from the floor.
    /// An item whose parts place nothing — it gathers no work — takes one working week from
    /// the floor.
    /// </para>
    /// <para>
    /// A <paramref name="start"/> a person chose raises the floor to it; one before today
    /// leaves it at today, because open work is placed from today. A chosen start also wins
    /// over work that has already begun: the window opens on the floor it set — the chosen
    /// day, or today for a day already past — rather than the day the work began, its open
    /// points forecast from there. The Calendar shelf says "Drag onto a day to start its
    /// window there".
    /// </para>
    /// </summary>
    private static (PlannedWindow Window, ImportPlacement Placement) Place(
        RoadmapPlan plan,
        RoadmapItem item,
        DateOnly? due,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto> gathered,
        PacesInUseDto paces,
        DateOnly today,
        DateOnly? start = null)
    {
        var closes = plan.Nodes().ToDictionary(node => node.Id, node => node.Closes);
        var after = ImportedPlanPlacement.StartAfter(item.Dependencies.All.Select(id => closes[id]), today);
        var floor = after > today ? after : today;
        if (start is { } chosen && chosen > floor) floor = chosen;

        // A chosen day holds back begun work too — on the day itself, or on the floor when
        // that is later — so even a plan dropped on today opens today.
        DateOnly? startsOn = start is null ? null : floor;

        // Nothing gathered is counted at this pace: an end the effort does not decide is
        // one working week, whatever the pace.
        var (window, placement) = ImportedPlanPlacement.Place(floor, due, gatheredEffort: 0, paces.Global, paces.Week);
        if (placement is not ImportPlacement.Effort) return (window, placement);

        var sized = item.ToDto() with
        {
            Start = window.Start,
            End = window.End,
            PlacedByImport = ImportPlacement.Effort
        };

        var (_, layout) = RoadmapProjection.One(sized, gathered.GetValueOrDefault(item.Id), paces, today, floor, startsOn: startsOn);

        return layout.Placement is PartsPlacement.Stored
            ? (window, placement)
            : (PlannedWindow.Of(layout.Start, layout.End), placement);
    }

    /// <summary>
    /// What the plan's import-placed items gather, by id, off one read — the only items
    /// whose window the import places. Nothing is read when there are none.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherAsync(
        RoadmapPlan plan,
        CancellationToken cancellationToken)
    {
        var all = plan.ToDto();
        List<RoadmapItemDto> placed = [.. all.Items.Where(item => item.PlacedByImport is not null)];
        if (placed.Count == 0) return new Dictionary<Guid, RoadmapItemRollupDto>();

        return await rollups.GatherPlanAsync(all with { Items = placed }, cancellationToken);
    }

    /// <summary>
    /// The item an entry speaks for: the first by creation order carrying its tag, or a
    /// new one. When several carry it the first is updated and the rest reported, so a
    /// person sees the ambiguity rather than finding the wrong item quietly revised.
    /// </summary>
    private static Result<Touched> Match(
        RoadmapPlan plan,
        PlanImportEntryDto entry,
        PlanningTag tag,
        List<AmbiguousPlanTagDto> ambiguous)
    {
        var scope = RepositoryScope.Of(entry.RepositoryAliases);
        var carrying = plan.ItemsTagged(tag);

        if (carrying.Count == 0)
        {
            // A provisional window: the placement pass sets the real one once every
            // predecessor is known.
            var added = plan.AddImportedItem(
                entry.Title,
                tag,
                PlannedWindow.Of(DateOnly.MinValue, DateOnly.MinValue),
                ImportPlacement.Effort,
                entry.Priority,
                scope,
                entry.Notes,
                KnowledgeReferences.Of(entry.KnowledgeRefs));

            return added switch
            {
                Ok<RoadmapItem>(var created) => Result.Success(new Touched(entry, created, Previous: null)),
                Error error => Result.Failure<Touched>(error),
                Failure failure => failure,
            };
        }

        var first = carrying[0];
        if (carrying.Count > 1)
        {
            ambiguous.Add(new AmbiguousPlanTagDto(tag.Value, first.Id, [.. carrying.Skip(1).Select(item => item.Id)]));
        }

        var previous = first.Window;
        var revised = plan.ReviseFromImport(first.Id, entry.Title, entry.Priority, scope, entry.Notes);

        return revised switch
        {
            Ok<RoadmapItem>(var item) => Result.Success(new Touched(entry, item, previous)),
            Error error => Result.Failure<Touched>(error),
            Failure failure => failure,
        };
    }

    /// <summary>An entry's <c>id:</c>, defaulting to its tag so a roadmap document need
    /// not write both.</summary>
    private static string LocalIdOf(PlanImportEntryDto entry, PlanningTag tag) =>
        string.IsNullOrWhiteSpace(entry.LocalId) ? tag.Value : entry.LocalId.Trim();

    /// <summary>
    /// An <c>after:</c> value, in a fixed order of confidence: a sibling entry's local
    /// id; then the tag of an item already on the plan, when exactly one carries it;
    /// then a node id. Null when it names nothing — it is then dropped and reported
    /// rather than stored, because the plan refuses an edge to an unknown node.
    /// </summary>
    private static Guid? Resolve(RoadmapPlan plan, Dictionary<string, Guid> byLocalId, string after)
    {
        var value = after.Trim();
        if (value.Length == 0) return null;

        if (byLocalId.TryGetValue(value, out var sibling)) return sibling;

        var tagged = plan.ItemsTagged(PlanningTag.Of(value));
        if (tagged.Count == 1) return tagged[0].Id;

        return Guid.TryParse(value, out var id) && plan.Nodes().Any(node => node.Id == id) ? id : null;
    }

    private static Dictionary<string, int> EffortByTag(IReadOnlyList<PlanTagEffortDto>? gathered)
    {
        var effort = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var tag in gathered ?? [])
        {
            if (string.IsNullOrWhiteSpace(tag.Tag)) continue;
            effort.TryAdd(PlanningTag.Of(tag.Tag).Value, Math.Max(0, tag.TotalEffort));
        }

        return effort;
    }

    /// <summary>
    /// The touched items with every predecessor among them first, ties kept in
    /// document order. Acyclic by the time this runs — the dependency pass refused
    /// any cycle — so every item is reached.
    /// </summary>
    private static IEnumerable<Touched> InDependencyOrder(List<Touched> touched)
    {
        var ids = touched.Select(current => current.Item.Id).ToHashSet();
        var placed = new HashSet<Guid>();
        var waiting = new List<Touched>(touched);

        while (waiting.Count > 0)
        {
            var next = waiting.First(current =>
                current.Item.Dependencies.All.All(id => !ids.Contains(id) || placed.Contains(id)));

            waiting.Remove(next);
            placed.Add(next.Item.Id);
            yield return next;
        }
    }

    /// <param name="Previous">The window the item had before this import; null when
    /// the import created it.</param>
    private sealed record Touched(PlanImportEntryDto Entry, RoadmapItem Item, PlannedWindow? Previous);
}
