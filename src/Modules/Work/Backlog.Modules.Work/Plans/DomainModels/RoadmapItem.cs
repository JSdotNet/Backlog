using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Plans.DomainModels.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Work.Plans.DomainModels;

/// <summary>
/// One piece of planned work inside a <see cref="RoadmapPlan"/>.
/// <para>
/// It has no status and no percentage. Both are questions about execution, and
/// execution belongs to Tasks: an item that gathers entries shows their progress.
/// An item that gathers none has no execution to read, so a person may record the
/// day its work was done — <see cref="CompletedOn"/> — and reopen it again. That
/// date is read only while nothing is gathered: once tasks carry the item, their
/// progress wins and the date is ignored, never cleared.
/// </para>
/// <para>
/// Every mutator is <c>internal</c> on purpose. An item is not a consistency
/// boundary — its most important rule, that dependencies never form a cycle, is
/// only decidable with the whole graph in view — so changes arrive through the
/// plan, which is the only thing that can see enough to allow them.
/// </para>
/// </summary>
public sealed class RoadmapItem : Entity<Guid>
{
    /// <summary>Full constructor, used by <see cref="RoadmapPlan"/> to add an item
    /// and by storage to rehydrate a persisted one. Public for the second reason
    /// only — an adapter in another assembly has to be able to rebuild what it
    /// wrote — which is why every way of <em>changing</em> an item below is not.</summary>
    public RoadmapItem(
        Guid id,
        string title,
        PlannedWindow window,
        PlanningPriority priority,
        RepositoryScope scope,
        PlanningLane lane,
        Dependencies dependencies,
        Guid? taskId,
        string? notes,
        PlanningTag? tag = null,
        KnowledgeReferences? knowledgeRefs = null,
        ImportPlacement? placedByImport = null,
        bool endPinned = false,
        DateOnly? completedOn = null,
        DateOnly? myDayOn = null)
        : base(id)
    {
        Title = title;
        Window = window;
        Priority = priority;
        Scope = scope;
        Lane = lane;
        Dependencies = dependencies;
        TaskId = taskId;
        Notes = notes;
        // Derived from the title when none was given, so every item — freshly added,
        // rehydrated, or read from a stored plan written before tags existed — always
        // has one. Done here rather than in each caller so the guarantee has a single
        // home: RoadmapPlanRules.EveryItemHasATag.
        Tag = tag!;
        if (tag is null) RoadmapPlanRules.EveryItemHasATag.Apply(this, title, static (item, named) => item.Tag = PlanningTag.From(named));
        KnowledgeRefs = knowledgeRefs ?? KnowledgeReferences.Empty;
        PlacedByImport = placedByImport;
        EndPinned = endPinned;
        CompletedOn = completedOn;
        MyDayOn = myDayOn;
    }

    public string Title { get; private set; }

    public PlannedWindow Window { get; private set; }

    /// <summary>The plan's own priority. Setting it never writes to a linked
    /// backlog entry, and that entry's priority never overwrites this.</summary>
    public PlanningPriority Priority { get; private set; }

    public RepositoryScope Scope { get; private set; }

    public PlanningLane Lane { get; private set; }

    public Dependencies Dependencies { get; }

    /// <summary>The entry that executes this item, when there is one. A foreign id
    /// and nothing more: it may dangle, and a dangling link reads as unlinked
    /// rather than as an error.</summary>
    public Guid? TaskId { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>The slug this item is known by wherever tags are used. Every item has
    /// one; it is derived from the title when the item is first given none, and a
    /// rename never moves it — see <see cref="PlanningTag"/> for why that boundary
    /// matters.</summary>
    public PlanningTag Tag { get; private set; }

    /// <summary>The devbook chapters this item points at, as opaque references that
    /// may dangle. Empty means it points at none.</summary>
    public KnowledgeReferences KnowledgeRefs { get; private set; }

    /// <summary>Which rule an import placed the window by, while the window is still
    /// the importer's. Null once a person has placed it — and from then on a re-import
    /// keeps the window, dates and all (ADR 0013, ruling 5).</summary>
    public ImportPlacement? PlacedByImport { get; private set; }

    /// <summary>Whether a person has fixed where this item ends. Only ever read for
    /// started work, whose drawn end is otherwise a forecast: a pinned end outranks the
    /// forecast until it is handed back. A plain moved window never clears it — the
    /// person's date is theirs until they say otherwise.</summary>
    public bool EndPinned { get; private set; }

    /// <summary>The day a person said this item's work was done, or null while it is open.
    /// Only meaningful for an item no task carries: gathered tasks outrank it wherever the
    /// plan is read, so it is kept rather than cleared when tasks arrive, and reads again
    /// if they all go.</summary>
    public DateOnly? CompletedOn { get; private set; }

    /// <summary>The day a person put this item's plan on My Day, or null while it is on none
    /// (local ADR 0072 §8). A stamp, read by exactly the rule a task's <c>myday:</c> stamp is
    /// read by, under the same Clear My Day overnight setting — so nothing rewrites it when a
    /// day passes, and whether the plan is in today's My Day is a reading question Tasks
    /// answers.</summary>
    public DateOnly? MyDayOn { get; private set; }

    internal void Rename(string title) => Title = title;

    /// <summary>Puts the plan on the My Day of <paramref name="on"/>, or takes it off with
    /// null. The person's latest word is the one kept.</summary>
    internal void PutOnMyDay(DateOnly? on) => MyDayOn = on;

    /// <summary>Moves the item in time on a person's say-so. The lane is only changed
    /// when one is given: dropping something on a different row without travelling in
    /// time must not also snap its dates, and moving it in time must not silently
    /// refile it.
    /// <para>
    /// A window that actually moves is the person's from then on, so the import
    /// provenance goes with it. A lane-only drop keeps it: the importer never chose a
    /// lane, and nothing it placed has been overruled.
    /// </para></summary>
    internal void MoveTo(PlannedWindow window, PlanningLane? lane = null)
    {
        if (window != Window) RoadmapPlanRules.AHandMoveHandsTheWindowToThePerson.Apply(this, window, static (item, _) => item.PlacedByImport = null);
        Window = window;
        if (lane is not null) Lane = lane;
    }

    /// <summary>Fixes the end on a person's say-so. The window is the person's from
    /// then on, so the import provenance goes with it — even when the pinned date is the
    /// one the importer placed, because a pin is a hand placement either way.</summary>
    internal void PinEnd(PlannedWindow window)
    {
        RoadmapPlanRules.AHandMoveHandsTheWindowToThePerson.Apply(this, window, static (item, _) => item.PlacedByImport = null);
        Window = window;
        EndPinned = true;
    }

    /// <summary>Hands the end back to the forecast. The stored end stays where it is: it
    /// is only read again if the item is not started.</summary>
    internal void UnpinEnd() => EndPinned = false;

    /// <summary>Records the day the work was done. Completing a completed item moves the
    /// day: the person's latest word is the one kept.</summary>
    internal void Complete(DateOnly on)
    {
        if (CompletedOn is null) CompletedOn = on;
        else RoadmapPlanRules.CompletingAgainReplacesTheDay.Apply(this, on, static (item, day) => item.CompletedOn = day);
    }

    /// <summary>Opens the item again. The window stays where it was planned.</summary>
    internal void Reopen() => RoadmapPlanRules.ReopeningClearsTheDay.Apply(this, 0, static (item, _) => item.CompletedOn = null);

    /// <summary>The importer places the window, and records by which rule.</summary>
    internal void PlaceByImport(PlannedWindow window, ImportPlacement placement)
    {
        Window = window;
        PlacedByImport = placement;
    }

    /// <summary>The window as it stands becomes the person's: the import provenance goes,
    /// the dates stay.</summary>
    internal void KeepAsPlaced() => PlacedByImport = null;

    internal void Prioritise(PlanningPriority priority) => Priority = priority;

    internal void FileUnder(RepositoryScope scope) => Scope = scope;

    internal void LinkTo(Guid? taskId) => TaskId = taskId;

    internal void Annotate(string? notes) => Notes = notes;

    /// <summary>Replaces the tag. Deliberately its own operation and never a
    /// consequence of <see cref="Rename"/>: moving the tag is a decision, because
    /// something elsewhere may already be pointing at the old one.</summary>
    internal void Retag(PlanningTag tag) => Tag = tag;

    internal void ReferenceKnowledge(KnowledgeReferences knowledgeRefs) => KnowledgeRefs = knowledgeRefs;
}
