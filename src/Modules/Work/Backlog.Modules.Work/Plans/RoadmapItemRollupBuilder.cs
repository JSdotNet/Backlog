using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.SharedKernel;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// Turns what a roadmap item reaches — its direct links and everything carrying its
/// tag — into the de-duplicated lists a rollup shows: backlog entries, repository
/// devbook chapters, and the owner's Brain notes.
/// </summary>
/// <remarks>
/// Pure, apart from the adapter that reads its inputs, so the gathering rules are checked without a
/// store. The one place an <see cref="EntryStatus"/> and an <c>after:</c> id become Roadmap shapes.
/// Rules: .devbook/domain/work/domain.invariants.md#roadmap-item-gathering
/// </remarks>
public static class RoadmapItemRollupBuilder
{
    /// <summary>
    /// A gathered thing carries as its dependencies only the other things this same item
    /// gathered (local ADR 0079); a wait on work outside the item is no edge the item draws.
    /// </summary>
    public static readonly Guard<(string Key, bool Gathered)> AWaitOnWorkTheItemDidNotGatherIsDropped =
        Rule.Guard<(string Key, bool Gathered)>(
            "work.roadmap-item-gathering.a-wait-on-work-the-item-did-not-gather-is-dropped",
            wait => wait.Gathered,
            wait => $"{wait.Key} is not gathered by this item.");

    /// <summary>
    /// A gathered entry's own dates win over its sessions': a linked session supplies only a
    /// date the entry lacks (local ADR 0079). The rule allows a session to fill an empty date.
    /// </summary>
    public static readonly Guard<DateOnly?> AnEntrysOwnDatesWinOverItsSessions = Rule.Guard<DateOnly?>(
        "work.roadmap-item-gathering.an-entrys-own-dates-win-over-its-sessions",
        own => own is null,
        own => $"The entry already records {own:d MMM yyyy}.");

    /// <summary>
    /// A linked session dates the end of an entry only when the entry's work is over
    /// (local ADR 0079): a session ending says nothing about open work being finished.
    /// </summary>
    public static readonly Guard<EntryStatus> ASessionNeverEndsOpenWork = Rule.Guard<EntryStatus>(
        "work.roadmap-item-gathering.a-session-never-ends-open-work",
        IsOver,
        status => $"The entry is {status}, so its work is not over.");

    /// <param name="item">The roadmap item to gather for.</param>
    /// <param name="backlog">Every backlog entry.</param>
    /// <param name="knowledge">Every knowledge node.</param>
    /// <param name="sessions">The AI sessions by id, read only to date an undated entry. Null, or a
    /// linked session missing from it, leaves the entry's dates as Tasks recorded them.</param>
    /// <param name="brainNotes">This device's Brain notes (local ADR 0053), or null where no Brain is
    /// readable: every <c>#brain:</c> ref then reads unresolved and no note is gathered by tag.
    /// An empty list is a Brain that holds nothing.</param>
    public static RoadmapItemRollupDto Build(
        RoadmapItemDto item,
        IReadOnlyList<TaskItemDto> backlog,
        IReadOnlyList<KnowledgeGraphNode> knowledge,
        IReadOnlyDictionary<string, RoadmapSessionActivity>? sessions = null,
        IReadOnlyList<RoadmapBrainNote>? brainNotes = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(backlog);
        ArgumentNullException.ThrowIfNull(knowledge);

        return Build(item, backlog, knowledge, DependencyCandidates(backlog), sessions ?? NoSessions, BrainIndex.Of(brainNotes));
    }

    /// <summary>One rollup per item of a plan, off one read of each source; de-duplicated within an
    /// item, not across the plan.</summary>
    /// <remarks>
    /// Not a loop over <c>Build</c>: the dependency candidates come from the whole backlog, so
    /// deriving them once is cheaper and keeps the answer the same for every item.
    /// Rule: .devbook/domain/work/domain.invariants.md#invariant-a-whole-plan-is-gathered-the-way-each-item-is
    /// </remarks>
    public static IReadOnlyDictionary<Guid, RoadmapItemRollupDto> BuildPlan(
        RoadmapPlanDto plan,
        IReadOnlyList<TaskItemDto> backlog,
        IReadOnlyList<KnowledgeGraphNode> knowledge,
        IReadOnlyDictionary<string, RoadmapSessionActivity>? sessions = null,
        IReadOnlyList<RoadmapBrainNote>? brainNotes = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(backlog);
        ArgumentNullException.ThrowIfNull(knowledge);

        var candidates = DependencyCandidates(backlog);
        var brain = BrainIndex.Of(brainNotes);
        var rollups = new Dictionary<Guid, RoadmapItemRollupDto>();

        foreach (var item in plan.Items)
        {
            // Last write wins on a repeated id rather than throwing. A plan holding
            // one id twice is already broken, and refusing to draw any of it is a
            // worse answer than drawing it once.
            rollups[item.Id] = Build(item, backlog, knowledge, candidates, sessions ?? NoSessions, brain);
        }

        return rollups;
    }

    private static RoadmapItemRollupDto Build(
        RoadmapItemDto item,
        IReadOnlyList<TaskItemDto> backlog,
        IReadOnlyList<KnowledgeGraphNode> knowledge,
        IReadOnlyCollection<DependencyResolution.Candidate> candidates,
        IReadOnlyDictionary<string, RoadmapSessionActivity> sessions,
        BrainIndex brain) =>
        new(
            RoadmapRollup.Merge(BacklogCandidates(item, backlog, candidates, sessions)),
            RoadmapRollup.Merge(KnowledgeCandidates(item, knowledge)),
            RoadmapRollup.Merge(BrainCandidates(item, brain)));

    private static readonly IReadOnlyDictionary<string, RoadmapSessionActivity> NoSessions =
        new Dictionary<string, RoadmapSessionActivity>();

    /// <summary>Whether <paramref name="item"/> gathers <paramref name="entry"/> at all —
    /// by its direct link or by carrying its tag. The adapter asks it to learn which
    /// entries' sessions are worth reading before any rollup is built.</summary>
    public static bool Gathers(RoadmapItemDto item, TaskItemDto entry)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(entry);

        return IsDirect(item, entry) || IsTagged(item, entry);
    }

    /// <summary>
    /// Whether a session could date <paramref name="entry"/>: it names at least one
    /// session, and it lacks a date a session can stand in for — a start, or, once
    /// its work is over, a completion.
    /// </summary>
    public static bool NeedsSessionDates(TaskItemDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return (entry.StartedOn is null || (IsOver(entry.Status) && entry.CompletedOn is null))
            && SessionIds(entry).Any();
    }

    /// <summary>The ids of the AI sessions linked to <paramref name="entry"/>.</summary>
    public static IEnumerable<string> SessionIds(TaskItemDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry.Projections
            .Where(projection => string.Equals(projection.TargetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase))
            .Select(projection => projection.ExternalId)
            .Where(id => !string.IsNullOrWhiteSpace(id));
    }

    /// <summary>Every live entry an <c>after:</c> value may name, for the resolver
    /// below. Built from the whole backlog because a plan-local id is resolved
    /// against the store, not against one item's gatherings.</summary>
    private static IReadOnlyCollection<DependencyResolution.Candidate> DependencyCandidates(
        IReadOnlyList<TaskItemDto> backlog) =>
        [.. backlog.Select(entry => new DependencyResolution.Candidate(entry.Id, entry.ImportItemId, entry.ImportPlanId))];

    private static IEnumerable<RoadmapGatheredLink> BacklogCandidates(
        RoadmapItemDto item,
        IReadOnlyList<TaskItemDto> backlog,
        IReadOnlyCollection<DependencyResolution.Candidate> candidates,
        IReadOnlyDictionary<string, RoadmapSessionActivity> sessions)
    {
        var gathered = new List<(TaskItemDto Entry, bool Direct, bool Tagged)>();
        foreach (var entry in backlog)
        {
            var direct = IsDirect(item, entry);
            var tagged = IsTagged(item, entry);

            if (direct || tagged) gathered.Add((entry, direct, tagged));
        }

        // Which keys an edge may point at is only known once the whole gathering is
        // known, so the links are built in a second pass over the first pass's result
        // rather than streamed out of one.
        var keys = new HashSet<string>(gathered.Select(found => found.Entry.Id.ToString()), StringComparer.OrdinalIgnoreCase);

        foreach (var (entry, direct, tagged) in gathered)
        {
            var (startedOn, completedOn) = Dates(entry, sessions);

            yield return new RoadmapGatheredLink(
                entry.Id.ToString(),
                entry.Title,
                entry.Effort,
                Origin(direct, tagged),
                Progress(entry.Status),
                GatheredDependencies(entry, keys, candidates),
                entry.RepoIds ?? [],
                startedOn,
                completedOn,
                entry.CreatedAt is { } createdAt ? DateOnly.FromDateTime(createdAt.LocalDateTime) : null);
        }
    }

    /// <summary>
    /// When an entry's work ran: the dates Tasks recorded, and where one is missing, the linked
    /// sessions' earliest activity as a start and the latest session's last activity as a
    /// completion. Nothing is written back.
    /// </summary>
    /// <remarks>
    /// A session start comes ahead of a reader's created-on fallback: a session is the work itself.
    /// Rules: .devbook/domain/work/domain.invariants.md#invariant-an-entrys-own-dates-win-over-its-sessions,
    /// .devbook/domain/work/domain.invariants.md#invariant-a-session-never-ends-open-work
    /// </remarks>
    private static (DateOnly? StartedOn, DateOnly? CompletedOn) Dates(
        TaskItemDto entry,
        IReadOnlyDictionary<string, RoadmapSessionActivity> sessions)
    {
        var startedOn = entry.StartedOn;
        var completedOn = entry.CompletedOn;
        if (sessions.Count == 0 || !NeedsSessionDates(entry)) return (startedOn, completedOn);

        var worked = SessionIds(entry)
            .Select(id => sessions.TryGetValue(id, out var session) ? session : null)
            .OfType<RoadmapSessionActivity>()
            .ToList();
        if (worked.Count == 0) return (startedOn, completedOn);

        if (AnEntrysOwnDatesWinOverItsSessions.Check(startedOn)) startedOn = LocalDay(worked.Min(session => session.EarliestAt));
        if (ASessionNeverEndsOpenWork.Check(entry.Status) && AnEntrysOwnDatesWinOverItsSessions.Check(completedOn))
        {
            completedOn = LocalDay(worked.Max(session => session.LastActivityAt));
        }

        return (startedOn, completedOn);
    }

    private static DateOnly LocalDay(DateTimeOffset instant) => DateOnly.FromDateTime(instant.LocalDateTime);

    private static bool IsDirect(RoadmapItemDto item, TaskItemDto entry) =>
        item.TaskId is { } linked && entry.Id == linked;

    private static bool IsTagged(RoadmapItemDto item, TaskItemDto entry) =>
        !string.IsNullOrWhiteSpace(item.Tag) && entry.Tags.Any(candidate => CarriesPlanTag(candidate, item.Tag!));

    private static bool IsOver(EntryStatus status) => Progress(status) == RoadmapProgress.Done;

    /// <summary>The gathered keys one entry waits on.</summary>
    /// <remarks>
    /// Resolved before filtered: a stored <c>after:</c> may be a plan-local slug that matches no id, so
    /// filtering first would drop every edge of a plan imported over two sittings.
    /// <see cref="DependencyResolution"/> is the rule Import and the tasks pane share.
    /// Rule: .devbook/domain/work/domain.invariants.md#invariant-a-wait-on-work-the-item-did-not-gather-is-dropped
    /// </remarks>
    private static IReadOnlyList<string> GatheredDependencies(
        TaskItemDto entry,
        HashSet<string> keys,
        IReadOnlyCollection<DependencyResolution.Candidate> candidates)
    {
        var declared = entry.DependsOn;
        if (declared is null || declared.Count == 0) return [];

        var resolved = DependencyResolution.ResolveAll(declared, candidates, entry.ImportPlanId, entry.Tags);

        return [.. resolved.Where(key => AWaitOnWorkTheItemDidNotGatherIsDropped.Check((key, keys.Contains(key))))];
    }

    private static IEnumerable<RoadmapGatheredLink> KnowledgeCandidates(
        RoadmapItemDto item,
        IReadOnlyList<KnowledgeGraphNode> knowledge)
    {
        var byId = new Dictionary<string, KnowledgeGraphNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in knowledge) byId.TryAdd(node.Id, node);

        // Direct references first, so their order is the person's reading order — the
        // tag matches that follow keep whatever order the graph lists them in.
        foreach (var reference in item.Knowledge)
        {
            if (string.IsNullOrWhiteSpace(reference)) continue;

            // A Brain address is the Brain's, routed out before the graph is asked: a
            // repository's devbook never answers for a note (local ADR 0053 §1 and §6), not
            // even through a node that happens to share the string.
            if (BrainNoteAddress.Is(reference)) continue;

            if (byId.TryGetValue(reference, out var node))
            {
                yield return new RoadmapGatheredLink(node.Id, node.Label, node.Effort, RollupOrigin.Direct);
            }
            else
            {
                // A reference to a chapter the graph does not know is an ordinary
                // state, not an error: it is shown as itself, with no effort to sum.
                yield return new RoadmapGatheredLink(reference, reference, null, RollupOrigin.Direct);
            }
        }

        var tag = item.Tag;
        if (string.IsNullOrWhiteSpace(tag)) yield break;

        foreach (var node in knowledge)
        {
            if (!node.Roadmap.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;
            yield return new RoadmapGatheredLink(node.Id, node.Label, node.Effort, RollupOrigin.Tag);
        }
    }

    /// <summary>
    /// The owner's Brain notes the item reaches: its <c>#brain:</c> refs, in the
    /// person's order, then every note whose <c>roadmap</c> list names its tag
    /// (local ADR 0053 §5). A ref naming no note here is still listed, titled by its address,
    /// with no effort, and marked unresolved with the reason. Keys are the address in its one
    /// spelling, so a ref and a tag match of the same note meet.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.plan.md#knowledge-ref</remarks>
    private static IEnumerable<RoadmapGatheredLink> BrainCandidates(RoadmapItemDto item, BrainIndex brain)
    {
        foreach (var reference in item.Knowledge)
        {
            if (!BrainNoteAddress.Is(reference)) continue;

            var written = reference.Trim();
            if (!BrainNoteAddress.TryParse(written, out var address))
            {
                yield return Unresolved(written, written, RoadmapUnresolvedReason.NotAnAddress);
            }
            else if (!brain.IsReadable)
            {
                yield return Unresolved(address.Value, written, RoadmapUnresolvedReason.NoBrain);
            }
            else if (brain.Find(address) is { } note)
            {
                yield return BrainLink(note, RollupOrigin.Direct);
            }
            else
            {
                yield return Unresolved(address.Value, written, RoadmapUnresolvedReason.NotInBrain);
            }
        }

        var tag = item.Tag;
        if (string.IsNullOrWhiteSpace(tag)) yield break;

        foreach (var note in brain.Notes)
        {
            if (!note.Roadmap.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;
            yield return BrainLink(note, RollupOrigin.Tag);
        }
    }

    private static RoadmapGatheredLink Unresolved(string key, string written, RoadmapUnresolvedReason reason) =>
        new(key, written, null, RollupOrigin.Direct, UnresolvedBecause: reason);

    private static RoadmapGatheredLink BrainLink(RoadmapBrainNote note, RollupOrigin origin) =>
        new(BrainNoteAddress.Format(note.Path, note.Slug), note.Title, note.Effort, origin);

    /// <summary>
    /// The Brain's notes by address, built once per gathering so a plan-wide build
    /// indexes them once. A note as a whole is found by its path and also by its top
    /// heading's slug, the address a person may well have copied from the pane.
    /// </summary>
    private sealed class BrainIndex
    {
        private static readonly BrainIndex None = new([]) { IsReadable = false };

        private readonly Dictionary<string, RoadmapBrainNote> _byAddress = new(StringComparer.OrdinalIgnoreCase);

        private BrainIndex(IReadOnlyList<RoadmapBrainNote> notes)
        {
            Notes = notes;

            foreach (var note in notes)
            {
                if (string.IsNullOrWhiteSpace(note.Path)) continue;

                _byAddress.TryAdd(BrainNoteAddress.Format(note.Path, note.Slug), note);
                if (note.Slug is null && !string.IsNullOrEmpty(note.TitleSlug))
                {
                    _byAddress.TryAdd(BrainNoteAddress.Format(note.Path, note.TitleSlug), note);
                }
            }
        }

        public IReadOnlyList<RoadmapBrainNote> Notes { get; }

        /// <summary>Whether a Brain was read at all — false where none is readable on
        /// this device, true for a Brain that holds nothing.</summary>
        public bool IsReadable { get; private init; } = true;

        public static BrainIndex Of(IReadOnlyList<RoadmapBrainNote>? notes) =>
            notes is null ? None : new BrainIndex(notes);

        public RoadmapBrainNote? Find(BrainNoteAddress address) =>
            _byAddress.TryGetValue(address.Value, out var note) ? note : null;
    }

    /// <summary>Whether a backlog entry's stored tag names the roadmap item's slug, with or without
    /// its <c>+</c>.</summary>
    /// <remarks>
    /// Delegates to <see cref="PlanTagMatch.Carries"/>, which "Open in Tasks" asks too, so the list
    /// under a bar cannot miss work this rollup counted.
    /// Rule: .devbook/domain/work/domain.invariants.md#invariant-a-plan-tag-matches-with-or-without-its-sigil
    /// </remarks>
    private static bool CarriesPlanTag(string candidate, string slug) => PlanTagMatch.Carries(candidate, slug);

    private static RollupOrigin Origin(bool direct, bool tagged) =>
        direct && tagged ? RollupOrigin.Both : direct ? RollupOrigin.Direct : RollupOrigin.Tag;

    /// <summary>A backlog status read in the roadmap's four words; <see cref="EntryStatus.Archived"/>
    /// reads <see cref="RoadmapProgress.Done"/>, and <c>CompletedOn</c> is not consulted.</summary>
    /// <remarks>
    /// The roadmap draws whether the work is over, which the status says and the tick does not.
    /// Term: .devbook/domain/work/domain.md#completed
    /// </remarks>
    private static RoadmapProgress Progress(EntryStatus status) => status switch
    {
        EntryStatus.Draft => RoadmapProgress.Planned,
        EntryStatus.Ready => RoadmapProgress.Ready,
        EntryStatus.InProgress => RoadmapProgress.InProgress,
        EntryStatus.Done => RoadmapProgress.Done,
        EntryStatus.Archived => RoadmapProgress.Done,
        _ => RoadmapProgress.Planned
    };
}
