using System.Runtime.CompilerServices;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>
/// How a gathered thing came to be under a roadmap item: named outright, found by
/// its tag, or both.
/// <para>
/// <see cref="Both"/> is a real state and not a rounding of the other two: an entry
/// can be the item's direct <c>TaskId</c> <em>and</em> carry its tag, and a
/// reader deciding whether the link is safe to remove needs to know it is held by
/// two threads rather than one.
/// </para>
/// </summary>
public enum RollupOrigin
{
    /// <summary>Named outright — the item's <c>TaskId</c>, or one of its
    /// <c>KnowledgeRefs</c>.</summary>
    Direct,

    /// <summary>Found because it carries the item's tag — a backlog entry tagged
    /// with it, or a devbook chapter whose <c>roadmap</c> list names it.</summary>
    Tag,

    /// <summary>Reached both ways at once.</summary>
    Both
}

/// <summary>
/// How far along a gathered thing is, in the roadmap's own words.
/// <para>
/// The plan side's vocabulary and not the backlog's, deliberately. The four members read
/// like the backlog's statuses because they describe the same journey, but the plan
/// side keeps its own words for it, and a timeline that coloured its steps by the
/// task side's enum would be reading a vocabulary it has no say in. The translation happens once, in the one adapter
/// allowed to see both.
/// </para>
/// <para>
/// Four members, not five: a backlog entry that has been archived has finished its
/// work, and the roadmap has no fifth colour for "finished, then filed away". What
/// the roadmap draws is progress, and archiving is not a step back from done.
/// </para>
/// </summary>
public enum RoadmapProgress
{
    /// <summary>Not yet picked up, and not yet declared ready to be.</summary>
    Planned,

    /// <summary>Ready to be started.</summary>
    Ready,

    /// <summary>Being worked on now.</summary>
    InProgress,

    /// <summary>The work is over.</summary>
    Done
}

/// <summary>
/// One thing a roadmap item has gathered: a backlog entry or a devbook chapter,
/// with how it was reached, what it registered as effort, how far along it is, and
/// what it waits on.
/// </summary>
/// <param name="Key">A stable identity for de-duplication — a backlog entry's id,
/// or a devbook chapter's <c>&lt;path&gt;#&lt;slug&gt;</c> reference. The same
/// thing reached both directly and by tag shares one key and is counted once.</param>
/// <param name="Title">What to show for it.</param>
/// <param name="Effort">The story points it registered, or <see langword="null"/>
/// when it registered none. <c>null</c> is "not estimated" and contributes nothing
/// to a total; <c>0</c> is a real estimate that contributes zero.</param>
/// <param name="Origin">How it was reached.</param>
/// <param name="Progress">How far along it is, or <see langword="null"/> when it
/// registered no progress at all — which is the honest answer for a knowledge
/// chapter, because a chapter has no status to read. <c>null</c> is to
/// <see cref="RoadmapProgress"/> exactly what it is to <paramref name="Effort"/>:
/// nothing registered, and so nothing counted. Calling an unstarted-looking thing
/// <see cref="RoadmapProgress.Planned"/> would be inventing a state, which is the
/// one thing a rollup does not do.</param>
/// <param name="DependsOn">The <em>gathered</em> keys this one waits on — the
/// subset of what it named that this same item also gathered, so a step's chain
/// survives into the roadmap without the roadmap holding a dependency of its own.
/// Empty for anything that waits on nothing here. An id naming something outside
/// the item is dropped rather than kept dangling: it still blocks the work, but it
/// is not an edge between two steps drawn in this bar, and a key that resolves to
/// no step would order nothing.</param>
/// <param name="RepositoryIds">The repositories the work is filed against, as the
/// backlog stores them (<c>owner/name</c>, or a name Import could not resolve).
/// Opaque here: a reader matches them against the repositories it knows, which is
/// how an item spanning several repositories is drawn as one part per repository.
/// Empty for a devbook chapter and for work filed nowhere.</param>
/// <param name="StartedOn">The day work on it first moved to in progress — or,
/// when the entry never recorded that, the day the first AI session linked to it
/// began. <see langword="null"/> when neither says, and always for a knowledge
/// chapter, which has no status to move.</param>
/// <param name="CompletedOn">The day it was ticked off — or, for finished work
/// nobody ticked, the day the last AI session linked to it ended.
/// <see langword="null"/> while it is still open. Null for a knowledge
/// chapter.</param>
/// <param name="CreatedOn">The local date the entry was created — a fallback start
/// for work stamped before <c>started:</c> existed. Null for a knowledge
/// chapter.</param>
/// <param name="UnresolvedBecause">Why the reference names nothing this reader can find
/// — a Brain note on a device with no Brain readable, one the Brain does not hold, or a
/// reference that is no Brain address (local ADR 0053 §3) — or null for everything that
/// resolved. It is still listed, titled by the address, with no effort; the reason lets
/// a reader say truly why it does not open.</param>
public sealed record RoadmapGatheredLink(
    string Key,
    string Title,
    int? Effort,
    RollupOrigin Origin,
    RoadmapProgress? Progress = null,
    IReadOnlyList<string>? DependsOn = null,
    IReadOnlyList<string>? RepositoryIds = null,
    DateOnly? StartedOn = null,
    DateOnly? CompletedOn = null,
    DateOnly? CreatedOn = null,
    RoadmapUnresolvedReason? UnresolvedBecause = null)
{
    /// <summary>
    /// Something that registered no progress, as a devbook chapter does, never reads as
    /// done (local ADR 0079): progress has four states, and unknown is not a fifth. The
    /// rule allows a reading of done only from a known progress.
    /// </summary>
    public static readonly Guard<RoadmapProgress?> UnknownProgressIsNeverFinished = Rule.Guard<RoadmapProgress?>(
        "work.roadmap-item-gathering.unknown-progress-is-never-finished",
        progress => progress is not null,
        "Nothing registered progress here, so it is not finished.");

    /// <summary>Whether the reference named nothing this reader can find.</summary>
    public bool Unresolved => UnresolvedBecause is not null;

    /// <summary>The gathered keys this waits on, never null.</summary>
    public IReadOnlyList<string> Waits => DependsOn ?? [];

    /// <summary>The repositories the work is filed against, never null.</summary>
    public IReadOnlyList<string> Repositories => RepositoryIds ?? [];

    /// <summary>Whether its work is over. Something that registered no progress is
    /// not done — it is unknown, and unknown never counts as finished.</summary>
    public bool IsDone => Progress is { } known ? known is RoadmapProgress.Done : UnknownProgressIsNeverFinished.Check(Progress);
}

/// <summary>
/// Why a gathered Brain note reads as unresolved (local ADR 0053 §3) — the fact a
/// reader is told, so the Brain's owner is never told that only the owner can open
/// their own deleted note.
/// </summary>
public enum RoadmapUnresolvedReason
{
    /// <summary>No Brain is readable on this device: none is set, or its index cannot
    /// be read. Whoever owns the note can open it where their Brain is.</summary>
    NoBrain,

    /// <summary>This device's Brain was read and holds no such note or heading.</summary>
    NotInBrain,

    /// <summary>The reference wears the <c>#brain:</c> prefix but names no note — an
    /// empty path, or one that climbs out of the Brain with <c>..</c>.</summary>
    NotAnAddress
}

/// <summary>
/// Everything a roadmap item gathers, and the arithmetic over the effort those
/// things registered.
/// <para>
/// The lists are already de-duplicated and merged: a thing reached both
/// directly and by tag appears once, wearing <see cref="RollupOrigin.Both"/>. The
/// totals are read off those lists, so <see cref="TotalEffort"/> and
/// <see cref="UnestimatedCount"/> never disagree with what is drawn.
/// </para>
/// <para>
/// It is arithmetic over registered values and nothing more — no estimate is
/// inferred for something that registered none, and no progress is inferred for
/// something that registered none. That is the whole reason
/// <see cref="UnestimatedCount"/> exists beside <see cref="TotalEffort"/>: a total
/// that silently dropped the unestimated work would read as smaller than the work
/// actually is. <see cref="DoneCount"/> sits beside <see cref="DoneEffort"/> for
/// the same reason and is the same guard one level in — a progress fill drawn from
/// effort alone would read as further along than the plan is the moment finished
/// work turned out to be unsized.
/// </para>
/// <para>
/// Brain notes are their own list (local ADR 0053 §5), never matched against a
/// repository's chapters: they count toward the effort like a chapter does, and like
/// a chapter they have no status, so they never make the item finished.
/// </para>
/// </summary>
/// <param name="BacklogEntries">The backlog entries gathered.</param>
/// <param name="KnowledgeChapters">The repository devbook chapters gathered.</param>
/// <param name="BrainNoteLinks">The owner's Brain notes gathered, or null for none —
/// read through <see cref="BrainNotes"/>.</param>
public sealed record RoadmapItemRollupDto(
    IReadOnlyList<RoadmapGatheredLink> BacklogEntries,
    IReadOnlyList<RoadmapGatheredLink> KnowledgeChapters,
    IReadOnlyList<RoadmapGatheredLink>? BrainNoteLinks = null)
{
    /// <summary>Nothing gathered — the honest state of an item nothing points at
    /// yet.</summary>
    public static RoadmapItemRollupDto Empty { get; } = new([], []);

    /// <summary>
    /// Gathered work that registered no estimate adds nothing to the total and is counted
    /// as unestimated instead (local ADR 0079). The rule allows a figure into the total
    /// only when one was registered.
    /// </summary>
    public static readonly Guard<int?> NoEstimateIsInvented = Rule.Guard<int?>(
        "work.roadmap-item-gathering.no-estimate-is-invented",
        effort => effort is not null,
        "Nothing was estimated here, so it adds nothing to the total.");

    /// <summary>
    /// An item's total registered effort is the sum of the story points registered on what
    /// it gathers (local ADR 0079): the rule adds each registered estimate to the total.
    /// </summary>
    public static readonly Effect RegisteredEffortIsSummed =
        Rule.Effect("work.roadmap-item-gathering.registered-effort-is-summed");

    /// <summary>
    /// The finished effort sums the estimates registered on finished work only (local ADR
    /// 0079). The rule allows an estimate into the finished effort only from work that is
    /// done; finished work with no estimate is counted by <see cref="DoneCount"/> instead.
    /// </summary>
    public static readonly Guard<bool> FinishedEffortCountsRegisteredEstimatesOnly = Rule.Guard<bool>(
        "work.roadmap-item-gathering.finished-effort-counts-registered-estimates-only",
        done => done,
        "This work is not finished, so its estimate is not finished effort.");

    /// <summary>The Brain notes gathered, never null. Each one's
    /// <see cref="RoadmapGatheredLink.Progress"/> is null: a note has no status.</summary>
    public IReadOnlyList<RoadmapGatheredLink> BrainNotes => BrainNoteLinks ?? [];

    private IEnumerable<RoadmapGatheredLink> All => BacklogEntries.Concat(KnowledgeChapters).Concat(BrainNotes);

    /// <summary>How many things were gathered in total, backlog, knowledge and Brain
    /// together. Each is counted once regardless of how it was reached.</summary>
    public int GatheredCount => BacklogEntries.Count + KnowledgeChapters.Count + BrainNotes.Count;

    /// <summary>The sum of the story points every gathered thing registered.
    /// Things that registered none contribute nothing; <c>0</c> contributes
    /// zero.</summary>
    public int TotalEffort
    {
        get
        {
            var total = new StrongBox<int>(0);
            foreach (var link in All.Where(link => NoEstimateIsInvented.Check(link.Effort)))
            {
                RegisteredEffortIsSummed.Apply(total, link.Effort ?? 0, static (sum, effort) => sum.Value += effort);
            }

            return total.Value;
        }
    }

    /// <summary>How many gathered things registered an estimate at all —
    /// <c>0</c> counts, absence does not.</summary>
    public int EstimatedCount => All.Count(link => NoEstimateIsInvented.Check(link.Effort));

    /// <summary>How many gathered things registered no estimate. The figure the
    /// total is not allowed to hide.</summary>
    public int UnestimatedCount => All.Count(link => !NoEstimateIsInvented.Check(link.Effort));

    /// <summary>The sum of the story points registered by the gathered things whose
    /// work is over — the numerator of a progress fill over
    /// <see cref="TotalEffort"/>. Finished work that registered no estimate adds
    /// nothing here, because there is nothing to add; it shows up in
    /// <see cref="DoneCount"/> instead.</summary>
    public int DoneEffort => All
        .Where(link => FinishedEffortCountsRegisteredEstimatesOnly.Check(link.IsDone))
        .Sum(link => link.Effort ?? 0);

    /// <summary>How many gathered things have finished, estimated or not. The
    /// figure the fill is not allowed to hide, the way
    /// <see cref="UnestimatedCount"/> is the figure the total is not allowed to
    /// hide.</summary>
    public int DoneCount => All.Count(link => link.IsDone);

    /// <summary>Whether nothing at all was gathered.</summary>
    public bool IsEmpty => GatheredCount == 0;

    /// <summary>
    /// Whether the item's work is over: it gathered at least one backlog entry and
    /// every one of them is done. Devbook chapters and Brain notes are not asked — they
    /// have no status, and an item made only of references has no work to finish.
    /// </summary>
    public bool IsFinished => BacklogEntries.Count > 0 && BacklogEntries.All(link => link.IsDone);

    /// <summary>
    /// When the work actually began: the earliest day any gathered entry moved to in
    /// progress, and for an entry stamped before <c>started:</c> existed, the day it
    /// was created. Null when no entry says either.
    /// </summary>
    public DateOnly? FirstStartedOn => BacklogEntries
        .Select(link => link.StartedOn ?? link.CreatedOn)
        .Where(day => day is not null)
        .Min();

    /// <summary>
    /// When the work actually ended: the latest day a gathered entry was ticked off,
    /// or its last linked session ended. Null when neither says — a done entry nobody
    /// ticked and no session worked says the work is over but not when.
    /// </summary>
    public DateOnly? LastCompletedOn => BacklogEntries
        .Select(link => link.CompletedOn)
        .Where(day => day is not null)
        .Max();
}

/// <summary>
/// Combines the candidates a roadmap item gathers into one list per source, so a
/// thing reached both directly and by tag is counted once, and orders them the way
/// the work itself is ordered.
/// <para>
/// The rule the merge keeps is the one the total depends on: identity is the
/// candidate's key, order is first appearance, and an origin seen more than one way
/// becomes <see cref="RollupOrigin.Both"/>. Both functions here are pure functions
/// of their input so the "counted once" guarantee and the ordering can be asserted
/// without a store behind them.
/// </para>
/// </summary>
public static class RoadmapRollup
{
    /// <summary>
    /// A task, chapter or Brain note reached both by name and by tag is gathered once and
    /// marked as reached both ways (local ADR 0079).
    /// </summary>
    public static readonly Effect SomethingReachedBothWaysIsCountedOnce =
        Rule.Effect("work.roadmap-item-gathering.something-reached-both-ways-is-counted-once");

    /// <summary>
    /// In the order of an item's steps, a step goes only once nothing it waits on is left
    /// (local ADR 0079). The rule allows a step whose count of steps still to go before it
    /// is zero.
    /// </summary>
    public static readonly Guard<int> NothingIsPlacedBeforeWhatItWaitsOn = Rule.Guard<int>(
        "work.roadmap-item-gathering.nothing-is-placed-before-what-it-waits-on",
        stillWaitingOn => stillWaitingOn <= 0,
        stillWaitingOn => $"This step still waits on {stillWaitingOn} other.");

    /// <summary>
    /// Of two steps equally free to go next, the one gathered first comes first (local ADR
    /// 0079): the order invents no ranking of its own. The rule picks the earliest of the
    /// free steps over the latest.
    /// </summary>
    public static readonly Effect StepsEquallyFreeKeepTheOrderTheyWereGatheredIn =
        Rule.Effect("work.roadmap-item-gathering.steps-equally-free-keep-the-order-they-were-gathered-in");

    /// <summary>
    /// When every remaining step waits on another, the earliest gathered of them is
    /// released and the ordering goes on (local ADR 0079). The rule picks the earliest
    /// waiter over the latest; either way one is released, so the order always ends.
    /// </summary>
    public static readonly Effect ACycleOfWaitsIsReleasedAtTheEarliestWaiter =
        Rule.Effect("work.roadmap-item-gathering.a-cycle-of-waits-is-released-at-the-earliest-waiter");

    /// <summary>
    /// De-duplicates gathered candidates on <see cref="RoadmapGatheredLink.Key"/>,
    /// keeping the first title, effort, progress and dependencies seen for a key and
    /// merging the origins of every candidate that shares it. Keys compare
    /// case-insensitively; order is the order a key first appears.
    /// </summary>
    public static IReadOnlyList<RoadmapGatheredLink> Merge(IEnumerable<RoadmapGatheredLink> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var order = new List<string>();
        var byKey = new Dictionary<string, RoadmapGatheredLink>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in candidates)
        {
            if (!byKey.TryGetValue(candidate.Key, out var existing))
            {
                order.Add(candidate.Key);
                byKey[candidate.Key] = candidate;
                continue;
            }

            // The first title, effort, progress and dependencies win — the same
            // thing reached twice registered one of each. Only the origin can
            // genuinely differ, and two ways of reaching it read as Both.
            SomethingReachedBothWaysIsCountedOnce.Apply(byKey, (Held: existing, Reached: candidate), static (gathered, twice) =>
                gathered[twice.Held.Key] = twice.Held with { Origin = Combine(twice.Held.Origin, twice.Reached.Origin) });
        }

        return [.. order.Select(key => byKey[key])];
    }

    /// <summary>
    /// Orders gathered links so that nothing comes before something it waits on —
    /// the order a plan's steps are drawn in.
    /// <para>
    /// Ties go to first appearance: two links that are equally free to go next come
    /// out in the order they arrived, so the caller decides what "first" means by
    /// deciding what it hands in, and this function invents no ordering of its own.
    /// </para>
    /// <para>
    /// A cycle is tolerated rather than refused. Tasks allows one to be written, so
    /// a drawing that threw on one would be a surface a person could break by typing
    /// an <c>after:</c>; instead the deadlock is broken by releasing the
    /// earliest-appearing link still waiting, and the pass continues. Work that sits
    /// downstream of the cycle therefore still lands after it, and a set that is
    /// nothing but one cycle degrades exactly to appearance order.
    /// </para>
    /// <para>
    /// A dependency naming a key not in the input is not an edge here. It is a real
    /// dependency and it really does block the work, but it is on something this
    /// list does not contain, so there is no position it could order against.
    /// </para>
    /// </summary>
    public static IReadOnlyList<RoadmapGatheredLink> InDependencyOrder(IEnumerable<RoadmapGatheredLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);

        var ordered = links.ToList();
        if (ordered.Count < 2) return ordered;

        // Position by key, so an edge can be followed to an index. A duplicate key
        // keeps its first position, matching Merge — which has normally already run.
        var positionOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < ordered.Count; index++) positionOf.TryAdd(ordered[index].Key, index);

        // Only edges that land inside this list count, and only once each: a link
        // naming the same predecessor twice waits on it once.
        var waitsFor = new List<HashSet<int>>(ordered.Count);
        var blocks = new List<List<int>>(ordered.Count);
        for (var index = 0; index < ordered.Count; index++)
        {
            waitsFor.Add([]);
            blocks.Add([]);
        }

        for (var index = 0; index < ordered.Count; index++)
        {
            foreach (var dependency in ordered[index].Waits)
            {
                if (string.IsNullOrEmpty(dependency)) continue;
                if (!positionOf.TryGetValue(dependency, out var target)) continue;
                if (target == index) continue; // A link waiting on itself blocks only itself.

                if (waitsFor[index].Add(target)) blocks[target].Add(index);
            }
        }

        var emitted = new bool[ordered.Count];
        var remaining = waitsFor.Select(set => set.Count).ToArray();
        var result = new List<RoadmapGatheredLink>(ordered.Count);

        while (result.Count < ordered.Count)
        {
            var next = FirstFree(emitted, remaining);

            // Nothing is free and something is left: every one of them is waiting on
            // another that is also waiting. Release the earliest and carry on.
            if (next < 0) next = FirstUnemitted(emitted);

            emitted[next] = true;
            result.Add(ordered[next]);

            foreach (var blocked in blocks[next]) remaining[blocked]--;
        }

        return result;
    }

    /// <summary>
    /// Groups gathered links into waves: what could run side by side. The first wave
    /// holds everything that waits on nothing in the list; each later wave holds what
    /// is freed once the one before it is done — a link's wave is one past the latest
    /// wave of anything it waits on, so its place is set by its longest chain.
    /// <para>
    /// Built on <see cref="InDependencyOrder"/>, and tolerant the same way: a wait on
    /// something not in the list, or one the order had to break to get out of a
    /// cycle, counts as nothing. Within a wave, links keep that order.
    /// </para>
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<RoadmapGatheredLink>> InWaves(IEnumerable<RoadmapGatheredLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);

        var waveOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var waves = new List<List<RoadmapGatheredLink>>();

        foreach (var link in InDependencyOrder(links))
        {
            // A duplicate key sits where it first landed, as in the order itself.
            if (waveOf.ContainsKey(link.Key)) continue;

            var wave = 0;
            foreach (var wait in link.Waits)
            {
                if (wait is not null && waveOf.TryGetValue(wait, out var before)) wave = Math.Max(wave, before + 1);
            }

            waveOf[link.Key] = wave;
            while (waves.Count <= wave) waves.Add([]);
            waves[wave].Add(link);
        }

        return [.. waves];
    }

    /// <summary>The earliest link that has nothing left to wait for, or
    /// <c>-1</c>.</summary>
    private static int FirstFree(bool[] emitted, int[] remaining) =>
        Earliest(emitted, index => NothingIsPlacedBeforeWhatItWaitsOn.Check(remaining[index]), StepsEquallyFreeKeepTheOrderTheyWereGatheredIn);

    /// <summary>The earliest link not yet placed — the waiter a cycle is broken at — or
    /// <c>-1</c>.</summary>
    private static int FirstUnemitted(bool[] emitted) =>
        Earliest(emitted, static _ => true, ACycleOfWaitsIsReleasedAtTheEarliestWaiter);

    /// <summary>Of the links not yet placed that <paramref name="qualifies"/> allows, the
    /// earliest — the choice <paramref name="earliestWins"/> makes; without it, the latest.
    /// <c>-1</c> when none qualifies.</summary>
    private static int Earliest(bool[] emitted, Func<int, bool> qualifies, Effect earliestWins)
    {
        var earliest = -1;
        var picked = new StrongBox<int>(-1);
        for (var index = 0; index < emitted.Length; index++)
        {
            if (emitted[index] || !qualifies(index)) continue;
            if (earliest < 0) earliest = index;
            picked.Value = index;
        }

        if (earliest >= 0) earliestWins.Apply(picked, earliest, static (pick, first) => pick.Value = first);
        return picked.Value;
    }

    private static RollupOrigin Combine(RollupOrigin first, RollupOrigin second) =>
        first == second ? first : RollupOrigin.Both;
}
