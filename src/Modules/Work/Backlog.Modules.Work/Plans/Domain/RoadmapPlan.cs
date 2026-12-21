using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain.Rules;
using Backlog.Modules.Work.Plans.Services;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Plans.Domain;

/// <summary>
/// The plan aggregate of Work, and its root: the single plan for the
/// workspace, and the consistency boundary for every item, milestone, and
/// dependency in it; its id is <see cref="WorkspacePlanId"/>.
/// </summary>
/// <remarks>
/// Every refusal is a <see cref="Result"/>, never a throw, coded by its rule in
/// <see cref="RoadmapPlanRules"/> (local ADR 0079). Every change raises <see cref="PlanChanged"/>,
/// once until the events are dequeued, for the command's events step (local ADR 0086 §6).
/// Term: .devbook/domain/work/domain.plan.md#plan
/// </remarks>
public sealed class RoadmapPlan : AggregateRoot<string>
{
    /// <summary>The id of the one plan a workspace holds.</summary>
    public const string WorkspacePlanId = "workspace";

    private readonly List<RoadmapItem> _items;
    private readonly List<Milestone> _milestones;
    private BandColours _bandColours;

    private RoadmapPlan(List<RoadmapItem> items, List<Milestone> milestones, BandColours bandColours)
        : base(WorkspacePlanId)
    {
        _items = items;
        _milestones = milestones;
        _bandColours = bandColours;
    }

    public static RoadmapPlan Empty() => new([], [], BandColours.None());

    /// <summary>
    /// Rebuilds a plan from what storage wrote.
    /// <para>
    /// Entries sharing an id are collapsed to the first of them, and dependencies
    /// naming nothing in the plan are dropped. Neither can happen through this
    /// module — but the plan is one hand-editable file, and a plan that refuses to
    /// load because somebody duplicated a block while editing it is worse than a
    /// plan that loads without the duplicate.
    /// </para>
    /// </summary>
    public static RoadmapPlan Rehydrate(
        IEnumerable<RoadmapItem>? items,
        IEnumerable<Milestone>? milestones,
        BandColours? bandColours = null)
    {
        var loadedItems = Distinct(items ?? [], item => item.Id);
        var loadedMilestones = Distinct(milestones ?? [], milestone => milestone.Id);

        var known = loadedItems.Select(item => item.Id)
            .Concat(loadedMilestones.Select(milestone => milestone.Id))
            .ToHashSet();

        foreach (var dependencies in loadedItems.Select(item => item.Dependencies)
                     .Concat(loadedMilestones.Select(milestone => milestone.Dependencies)))
        {
            foreach (var dangling in dependencies.All.Where(id => !RoadmapPlanRules.ADependencyNamesANode.Check((id, known.Contains(id)))).ToList())
            {
                dependencies.Remove(dangling);
            }
        }

        return new RoadmapPlan(loadedItems, loadedMilestones, bandColours ?? BandColours.None());
    }

    public IReadOnlyList<RoadmapItem> Items => _items;

    public IReadOnlyList<Milestone> Milestones => _milestones;

    public bool IsEmpty => _items.Count == 0 && _milestones.Count == 0;

    /// <summary>Which colour each repository's band has been given, for the ones
    /// somebody has chosen. A repository absent from this has not been chosen for and
    /// is left to the view to place.</summary>
    public BandColours BandColours => _bandColours;

    /// <summary>Every item and milestone as a dependency endpoint, which is the
    /// only shape the graph questions need.</summary>
    public IReadOnlyList<PlanNode> Nodes() =>
    [
        .. _items.Select(item => new PlanNode(item.Id, item.Title, item.Window.Start, item.Window.End, item.Dependencies.All)),
        .. _milestones.Select(milestone => new PlanNode(milestone.Id, milestone.Title, milestone.On, milestone.On, milestone.Dependencies.All))
    ];

    /// <summary>Everywhere the plan currently disagrees with itself. Reported,
    /// never corrected.</summary>
    public IReadOnlyList<PlanContradiction> Contradictions() => PlanSequencing.Contradictions(Nodes());

    /// <summary>
    /// The distinct tags in use across the plan's items, in the order they first
    /// appear. A plain query rather than an index: it is asked for on the read path
    /// and answered from the items, so there is nothing to keep in step with them.
    /// <para>
    /// A tag is not unique across items — two may deliberately share one to be read as
    /// a group. This is what lets a caller notice that: pair it with
    /// <see cref="ItemsTagged"/> to see which items a shared tag gathers.
    /// </para>
    /// </summary>
    public IReadOnlyList<PlanningTag> TagsInUse()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. _items.Select(item => item.Tag).Where(tag => seen.Add(tag.Value))];
    }

    /// <summary>The items carrying a given tag, in plan order. Empty when nothing does.
    /// More than one is not a fault: a shared tag is a deliberate grouping.</summary>
    public IReadOnlyList<RoadmapItem> ItemsTagged(PlanningTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return [.. _items.Where(item => item.Tag == tag)];
    }

    /// <summary>
    /// Puts a piece of planned work on the plan, as a form holds it. Refused when the dates make
    /// no window, then when it has no title. A blank tag means "derive one from the title".
    /// </summary>
    public Result<RoadmapItem> AddItem(IRoadmapItemSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        return PlannedWindow.Create(spec.Start, spec.End) switch
        {
            Ok<PlannedWindow>(var window) => AddNewItem(
                spec.Title,
                window,
                spec.Priority,
                RepositoryScope.Of(spec.RepositoryAliases),
                PlanningLane.Of(spec.Lane),
                spec.TaskId,
                spec.Notes,
                TagOf(spec.Tag),
                KnowledgeReferences.Of(spec.KnowledgeRefs)),
            Failure failure => failure,
        };
    }

    private Result<RoadmapItem> AddNewItem(
        string title,
        PlannedWindow window,
        PlanningPriority priority = PlanningPriority.Medium,
        RepositoryScope? scope = null,
        PlanningLane? lane = null,
        Guid? taskId = null,
        string? notes = null,
        PlanningTag? tag = null,
        KnowledgeReferences? knowledgeRefs = null)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (string.IsNullOrWhiteSpace(title)) return Result.Failure<RoadmapItem>(RoadmapErrors.TitleRequired());

        var item = new RoadmapItem(
            Guid.NewGuid(),
            title.Trim(),
            window,
            priority,
            scope ?? RepositoryScope.Unfiled,
            lane ?? PlanningLane.Default,
            Dependencies.None(),
            taskId,
            notes,
            // Null means "derive one from the title"; the item does that for itself so
            // there is a single home for the rule.
            tag,
            knowledgeRefs ?? KnowledgeReferences.Empty);

        _items.Add(item);
        Changed();
        return Result.Success(item);
    }

    /// <summary>Moves an item in time, and to another lane when one is given; refused when
    /// the dates make no window, then for an unknown item. Dependencies are deliberately left
    /// alone: the plan is allowed to contradict itself, and dragging the dependent work along
    /// would hide the fact worth seeing.</summary>
    public Result<RoadmapItem> Reschedule(Guid itemId, IRescheduleItemSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        return PlannedWindow.Create(spec.Start, spec.End) switch
        {
            Ok<PlannedWindow>(var window) => MoveItem(window),
            Failure failure => failure,
        };

        Result<RoadmapItem> MoveItem(PlannedWindow window)
        {
            var item = FindItem(itemId);
            if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

            item.MoveTo(window, spec.Lane is null ? null : PlanningLane.Of(spec.Lane));
            Changed();
            return Result.Success(item);
        }
    }

    /// <summary>Fixes where an item ends, keeping its start. This is how a person
    /// overrides the forecast end of started work. Started work is drawn from when it
    /// began, which can be earlier than its planned start, so an end before the stored
    /// start is not a mistake: the start moves back to it and the window is that one day.</summary>
    public Result<RoadmapItem> PinEnd(Guid itemId, DateOnly end)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        var window = PlannedWindow.Create(end < item.Window.Start ? end : item.Window.Start, end);
        return window switch
        {
            Ok<PlannedWindow>(var pinned) => Pinned(item, pinned),
            Failure failure => failure,
        };

        Result<RoadmapItem> Pinned(RoadmapItem item, PlannedWindow pinned)
        {
            item.PinEnd(pinned);
            Changed();
            return Result.Success(item);
        }
    }

    /// <summary>Lets the forecast decide the end of started work again.</summary>
    public Result<RoadmapItem> UnpinEnd(Guid itemId)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.UnpinEnd();
        Changed();
        return Result.Success(item);
    }

    /// <summary>Records the day an item's work was done, for work no task carries. The
    /// plan cannot see whether tasks carry it — that is the task side's answer — so it records the
    /// day either way and the readers decide: gathered tasks outrank it.</summary>
    public Result<RoadmapItem> CompleteItem(Guid itemId, DateOnly on)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.Complete(on);
        Changed();
        return Result.Success(item);
    }

    /// <summary>
    /// Puts the plan <paramref name="tag"/> names on the My Day of <paramref name="on"/>, or
    /// takes it off with null (local ADR 0097 §15). Every item carrying the tag takes the date; a
    /// tag no item carries gets a new item, titled by the tag, on that one day and unfiled. Taking
    /// such a tag off creates nothing.
    /// </summary>
    /// <remarks>Rules: .devbook/domain/work/domain.invariants.md#invariant-every-item-carrying-the-tag-takes-the-date,
    /// .devbook/domain/work/requirements.task.md#requirement-a-plan-tag-with-no-roadmap-item-gets-one-on-my-day</remarks>
    /// <returns>The items now carrying the date, empty when a tag no item carries was
    /// taken off. <see cref="PlanChanged"/> is raised only when a date moved.</returns>
    public Result<IReadOnlyList<RoadmapItem>> PutPlanOnMyDay(IPutPlanOnMyDaySpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var tag = TagOfPlan(spec.Tag);
        var on = spec.On;
        var tagged = ItemsTagged(tag);
        if (tagged.Count > 0) return PutOn(tagged);
        if (on is not { } day) return Result.Success<IReadOnlyList<RoadmapItem>>([]);

        var added = AddNewItem(tag.Value, PlannedWindow.Of(day, day), tag: tag);
        return added switch
        {
            Ok<RoadmapItem>(var created) => PutOn([created]),
            Failure failure => failure,
        };

        Result<IReadOnlyList<RoadmapItem>> PutOn(IReadOnlyList<RoadmapItem> items)
        {
            foreach (var item in items)
            {
                var before = item.MyDayOn;
                RoadmapPlanRules.EveryItemCarryingTheTagTakesTheDate.Apply(item, on, static (tagged, day) => tagged.PutOnMyDay(day));
                if (item.MyDayOn != before) Changed();
            }

            return Result.Success(items);
        }
    }

    /// <summary>The plan a My Day choice names: its tag, the <c>+</c> the entries wear taken off.</summary>
    private static PlanningTag TagOfPlan(string tag) => PlanningTag.Of((tag ?? string.Empty).TrimStart('+'));

    /// <summary>Opens a completed item again. An open item stays open.</summary>
    public Result<RoadmapItem> ReopenItem(Guid itemId)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.Reopen();
        Changed();
        return Result.Success(item);
    }

    public Result<RoadmapItem> Prioritise(Guid itemId, PlanningPriority priority)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.Prioritise(priority);
        Changed();
        return Result.Success(item);
    }

    /// <summary>
    /// Applies everything an editor submits at once: title, window, priority, scope,
    /// lane, link and notes. Nothing is optional, so an omitted field never blurs "leave it" with "clear it".
    /// </summary>
    /// <remarks>
    /// One method, so a refused field leaves the plan unedited rather than half-edited
    /// (.devbook/domain/work/features.plan.md#refusing-an-edit-rather-than-half-applying-it). Dependencies
    /// keep their own operations: they can be refused for reasons beyond the item's own contents.
    /// </remarks>
    /// <para>Refused when the dates make no window, then for a blank title, then for an unknown item.</para>
    public Result<RoadmapItem> UpdateItem(Guid itemId, IRoadmapItemSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        return PlannedWindow.Create(spec.Start, spec.End) switch
        {
            Ok<PlannedWindow>(var window) => Edit(window),
            Failure failure => failure,
        };

        Result<RoadmapItem> Edit(PlannedWindow window)
        {
            var title = spec.Title;
            if (string.IsNullOrWhiteSpace(title)) return Result.Failure<RoadmapItem>(RoadmapErrors.TitleRequired());

            var item = FindItem(itemId);
            if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

            item.Rename(title.Trim());
            item.MoveTo(window, PlanningLane.Of(spec.Lane));
            item.Prioritise(spec.Priority);
            item.FileUnder(RepositoryScope.Of(spec.RepositoryAliases));
            item.LinkTo(spec.TaskId);
            item.Annotate(spec.Notes);
            // The tag is set from what was submitted rather than recomputed from the new
            // title: an edit is where a tag moves, and a rename is not. A submission with
            // no tag means "derive one from the title" — the field was cleared on purpose.
            item.Retag(TagOf(spec.Tag) ?? PlanningTag.From(title.Trim()));
            item.ReferenceKnowledge(KnowledgeReferences.Of(spec.KnowledgeRefs));

            Changed();
            return Result.Success(item);
        }
    }

    /// <summary>
    /// Adds an item an import brought in, its window placed by <paramref name="placement"/>.
    /// Always tagged: the tag is how the next import finds it again, so an import never
    /// lets one be derived from the title. The entry's <paramref name="knowledgeRefs"/>
    /// — repository chapters and Brain notes alike (a Knowledge Ref may hold either, local ADR 0092 §13) — are set here,
    /// at creation, and nowhere else an import reaches.
    /// </summary>
    public Result<RoadmapItem> AddImportedItem(
        string title,
        PlanningTag tag,
        PlannedWindow window,
        ImportPlacement placement,
        PlanningPriority priority = PlanningPriority.Medium,
        RepositoryScope? scope = null,
        string? notes = null,
        KnowledgeReferences? knowledgeRefs = null)
    {
        ArgumentNullException.ThrowIfNull(tag);

        var added = AddNewItem(title, window, priority, scope, notes: notes, tag: tag, knowledgeRefs: knowledgeRefs);
        if (added is Ok<RoadmapItem>(var item)) item.PlaceByImport(window, placement);
        return added;
    }

    /// <summary>
    /// Replaces what a re-imported entry states about an existing item: title,
    /// priority, repository scope and notes (ADR 0096 §7). Everything the
    /// document does not speak for — the lane, the linked task, the tag, the
    /// chapters, and the window — is left alone here.
    /// </summary>
    public Result<RoadmapItem> ReviseFromImport(
        Guid itemId,
        string title,
        PlanningPriority priority,
        RepositoryScope? scope,
        string? notes)
    {
        if (string.IsNullOrWhiteSpace(title)) return Result.Failure<RoadmapItem>(RoadmapErrors.TitleRequired());

        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.Rename(title.Trim());
        item.Prioritise(priority);
        item.FileUnder(scope ?? RepositoryScope.Unfiled);
        item.Annotate(notes);
        Changed();
        return Result.Success(item);
    }

    /// <summary>
    /// Places an item's window by an import rule. Refused for a window a person has
    /// placed: once somebody moved it, it is a decision, and the importer does not
    /// overrule decisions.
    /// </summary>
    public Result<RoadmapItem> PlaceByImport(Guid itemId, PlannedWindow window, ImportPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(window);

        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));
        // A conflict with what a person decided, not bad input, so it keeps the conflict type.
        var placedBy = (item.PlacedByImport, item.Title);
        if (!RoadmapPlanRules.TheImporterNeverMovesAWindowAPersonPlaced.Check(placedBy))
        {
            return Result.Failure<RoadmapItem>(Error.Conflict(
                RoadmapPlanRules.TheImporterNeverMovesAWindowAPersonPlaced.Id,
                $"'{item.Title}' has been moved by hand since it was imported, so an import keeps its dates."));
        }

        item.PlaceByImport(window, placement);
        Changed();
        return Result.Success(item);
    }

    /// <summary>
    /// Makes an item's window, as it stands, a person's placement: the import provenance
    /// goes and nothing the importer or the keep-up projection does moves it again. How a
    /// window an import placed from a start the person chose stays where they put it.
    /// </summary>
    public Result<RoadmapItem> KeepAsPlaced(Guid itemId)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.KeepAsPlaced();
        Changed();
        return Result.Success(item);
    }

    /// <summary>Takes every dependency off one node, so a re-import can replace the
    /// set rather than merge into it.</summary>
    public Result ClearDependencies(Guid nodeId)
    {
        var dependencies = DependenciesOf(nodeId);
        if (dependencies is null) return Result.Failure(RoadmapErrors.NodeNotFound(nodeId));

        foreach (var dependsOn in dependencies.All.ToList()) dependencies.Remove(dependsOn);
        Changed();
        return Result.Success();
    }

    public Result<RoadmapItem> Rename(Guid itemId, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return Result.Failure<RoadmapItem>(RoadmapErrors.TitleRequired());

        var item = FindItem(itemId);
        if (item is null) return Result.Failure<RoadmapItem>(RoadmapErrors.ItemNotFound(itemId));

        item.Rename(title.Trim());
        Changed();
        return Result.Success(item);
    }

    /// <summary>Removes an item, and every dependency anywhere in the plan that
    /// pointed at it — an arrow to something that is gone is not a weaker plan, it
    /// is a wrong one.</summary>
    public Result RemoveItem(Guid itemId)
    {
        var item = FindItem(itemId);
        if (item is null) return Result.Failure(RoadmapErrors.ItemNotFound(itemId));

        _items.Remove(item);
        ForgetDependenciesOn(itemId);
        Changed();
        return Result.Success();
    }

    /// <summary>Puts a fixed point on the plan, as a form holds it. Refused when it has no title.</summary>
    public Result<Milestone> AddMilestone(IMilestoneSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (string.IsNullOrWhiteSpace(spec.Title)) return Result.Failure<Milestone>(RoadmapErrors.TitleRequired());

        var milestone = new Milestone(
            Guid.NewGuid(),
            spec.Title.Trim(),
            spec.On,
            spec.Kind,
            RepositoryScope.Of(spec.RepositoryAliases),
            PlanningLane.Of(spec.Lane),
            Dependencies.None(),
            spec.IsPlanWide);

        _milestones.Add(milestone);
        Changed();
        return Result.Success(milestone);
    }

    /// <summary>
    /// Applies everything a milestone editor submits at once, for the same reason
    /// <see cref="UpdateItem"/> does: a form is one decision, and a field left out of a
    /// partial update cannot say whether it was meant to be left alone or emptied.
    /// </summary>
    public Result<Milestone> UpdateMilestone(Guid milestoneId, IMilestoneSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (string.IsNullOrWhiteSpace(spec.Title)) return Result.Failure<Milestone>(RoadmapErrors.TitleRequired());

        var milestone = FindMilestone(milestoneId);
        if (milestone is null) return Result.Failure<Milestone>(RoadmapErrors.NodeNotFound(milestoneId));

        milestone.Rename(spec.Title.Trim());
        milestone.MoveTo(spec.On);
        milestone.Reclassify(spec.Kind);
        milestone.FileUnder(RepositoryScope.Of(spec.RepositoryAliases));
        milestone.MoveToLane(PlanningLane.Of(spec.Lane));
        milestone.ReadAgainstThePlan(spec.IsPlanWide);

        Changed();
        return Result.Success(milestone);
    }

    public Result RemoveMilestone(Guid milestoneId)
    {
        var milestone = FindMilestone(milestoneId);
        if (milestone is null) return Result.Failure(RoadmapErrors.NodeNotFound(milestoneId));

        _milestones.Remove(milestone);
        ForgetDependenciesOn(milestoneId);
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Records that <paramref name="dependsOnId"/> has to land before
    /// <paramref name="nodeId"/> can. Either end may be an item or a milestone.
    /// <para>
    /// Refused, with the plan left exactly as it was, when either end is not in this
    /// plan, when a node would wait for itself, or when the edge would close a
    /// cycle. Declaring a dependency that is already recorded succeeds and changes
    /// nothing.
    /// </para>
    /// </summary>
    public Result AddDependency(Guid nodeId, Guid dependsOnId)
    {
        // The node being edited is looked up as every other operation looks one up; what it
        // names is the rule's question.
        var dependencies = DependenciesOf(nodeId);
        if (dependencies is null) return Result.Failure(RoadmapErrors.NodeNotFound(nodeId));
        if (!RoadmapPlanRules.ADependencyNamesANode.Check((dependsOnId, DependenciesOf(dependsOnId) is not null)))
        {
            // Nothing to wait on is something the plan does not hold, so the refusal keeps the
            // not-found type.
            return Result.Failure(Error.NotFound(
                RoadmapPlanRules.ADependencyNamesANode.Id,
                $"There is nothing in this plan with id {dependsOnId}, so nothing can depend on it."));
        }

        var waitsForItself = RoadmapPlanRules.NothingWaitsForItself.Enforce((nodeId, dependsOnId));
        if (waitsForItself is Failure failure) return failure;
        if (!RoadmapPlanRules.ADependencyDeclaredTwiceIsOne.Check((dependencies, dependsOnId)))
        {
            // Already recorded: the command still saves the plan, so it still raises the event
            // a save is heard by.
            Changed();
            return Result.Success();
        }

        // A cycle is a conflict with the plan's current state rather than bad input: the
        // same edge would have been fine before the others were added.
        if (!RoadmapPlanRules.ACycleIsRefused.Check((Nodes(), nodeId, dependsOnId)))
        {
            return Result.Failure(Error.Conflict(
                RoadmapPlanRules.ACycleIsRefused.Id,
                $"'{TitleOf(nodeId)}' already has to land before '{TitleOf(dependsOnId)}', so this would make each wait for the other. "
                + "The plan has been left as it was."));
        }

        dependencies.Add(dependsOnId);
        Changed();
        return Result.Success();
    }

    /// <summary>Takes a dependency back out. Removing one that was never there
    /// succeeds — the plan ends up the way the caller asked for.</summary>
    public Result RemoveDependency(Guid nodeId, Guid dependsOnId)
    {
        var dependencies = DependenciesOf(nodeId);
        if (dependencies is null) return Result.Failure(RoadmapErrors.NodeNotFound(nodeId));

        // Raised whether or not the edge was there: the command saves the plan either way.
        dependencies.Remove(dependsOnId);
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Follows repositories the registry relabelled (local ADR 0102 §4): each band colour
    /// and each item's and milestone's scope under an old alias moves to its new one, the whole
    /// mapping at once so a swap does not run into itself (local ADR 0102 §3). A colour already
    /// chosen for the new alias stays; an alias the mapping does not name stays as written.
    /// </summary>
    /// <returns>Whether anything moved, so a caller saves only a plan that changed.</returns>
    public bool MoveRepositoryAliases(IReadOnlyDictionary<string, string> oldToNew)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);

        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (from, to) in oldToNew)
        {
            var oldAlias = RepositoryScope.Normalize(from);
            var newAlias = RepositoryScope.Normalize(to);
            if (oldAlias.Length > 0 && newAlias.Length > 0 && oldAlias != newAlias) mapping[oldAlias] = newAlias;
        }

        if (mapping.Count == 0) return false;

        var colours = _bandColours.WithAliasesMoved(mapping);
        var changed = !ReferenceEquals(colours, _bandColours);
        _bandColours = colours;

        foreach (var item in _items)
        {
            if (Moved(item.Scope, mapping) is { } scope)
            {
                item.FileUnder(scope);
                changed = true;
            }
        }

        foreach (var milestone in _milestones)
        {
            if (Moved(milestone.Scope, mapping) is { } scope)
            {
                milestone.FileUnder(scope);
                changed = true;
            }
        }

        if (changed) Changed();
        return changed;
    }

    /// <summary>Every alias the plan keeps data under: the coloured bands and the
    /// scopes of its items and milestones.</summary>
    public IReadOnlyCollection<string> RepositoryAliases() =>
    [
        .. _bandColours.Chosen.Keys
            .Concat(_items.SelectMany(item => item.Scope.Aliases))
            .Concat(_milestones.SelectMany(milestone => milestone.Scope.Aliases))
            .Distinct(StringComparer.Ordinal)
    ];

    private static RepositoryScope? Moved(RepositoryScope scope, Dictionary<string, string> mapping)
    {
        if (!scope.Aliases.Any(mapping.ContainsKey)) return null;

        return RepositoryScope.Of(scope.Aliases.Select(alias => mapping.TryGetValue(alias, out var to) ? to : alias));
    }

    private RoadmapItem? FindItem(Guid itemId) => _items.Find(item => item.Id == itemId);

    /// <summary>A submitted tag, or null for a blank one, which means "derive one from the title".</summary>
    private static PlanningTag? TagOf(string? tag) => string.IsNullOrWhiteSpace(tag) ? null : PlanningTag.Of(tag);

    // One PlanChanged until the events are dequeued, however many behaviours the command ran.
    private void Changed()
    {
        if (!DomainEvents.OfType<PlanChanged>().Any()) Raise(new PlanChanged());
    }

    private Milestone? FindMilestone(Guid milestoneId) => _milestones.Find(milestone => milestone.Id == milestoneId);

    private Dependencies? DependenciesOf(Guid nodeId) =>
        FindItem(nodeId)?.Dependencies ?? FindMilestone(nodeId)?.Dependencies;

    private string TitleOf(Guid nodeId) =>
        FindItem(nodeId)?.Title ?? FindMilestone(nodeId)?.Title ?? nodeId.ToString();

    private void ForgetDependenciesOn(Guid removedId)
    {
        foreach (var dependencies in _items.Select(item => item.Dependencies)
                     .Concat(_milestones.Select(milestone => milestone.Dependencies)))
        {
            dependencies.Remove(removedId);
        }
    }

    private static List<T> Distinct<T>(IEnumerable<T> source, Func<T, Guid> id)
    {
        var seen = new HashSet<Guid>();
        return [.. source.Where(candidate => seen.Add(id(candidate)))];
    }
}
