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
/// How far along a gathered thing is, in the plan's own four-state vocabulary; an
/// archived backlog entry reads as <see cref="Done"/>.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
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

/// <summary>One thing a roadmap item has gathered: a backlog entry, a devbook chapter or a Brain note.</summary>
/// <remarks>Rules: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
/// <param name="Key">The de-duplication key: a backlog entry's id, or a chapter's <c>&lt;path&gt;#&lt;slug&gt;</c>.</param>
/// <param name="Title">What to show for it.</param>
/// <param name="Effort">The story points it registered; null when none (adds nothing), <c>0</c> a real zero.</param>
/// <param name="Origin">How it was reached.</param>
/// <param name="Progress">How far along it is; null when it registered none, as a chapter or Brain note does.</param>
/// <param name="DependsOn">The gathered keys this one waits on; a wait on anything the item did not gather is dropped.</param>
/// <param name="RepositoryIds">The repositories the work is filed against, as the backlog stores them; empty for a chapter and for work filed nowhere.</param>
/// <param name="StartedOn">The day it first moved to in progress, else the day its first linked AI session began; null when neither says, and for a chapter.</param>
/// <param name="CompletedOn">The day it was ticked off, else the day its last linked AI session ended; null while open, and for a chapter.</param>
/// <param name="CreatedOn">The local date the entry was created, the fallback start; null for a chapter.</param>
/// <param name="UnresolvedBecause">Why the reference names nothing this reader can find (local ADR 0092 §13), or null when it resolved.</param>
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
/// Why a gathered Brain note reads as unresolved (local ADR 0092 §13) — the fact a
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
/// Everything a roadmap item gathers, de-duplicated and merged, and the arithmetic
/// over the effort those things registered; the totals are read off the lists, so
/// they never disagree with what is drawn. Brain notes are their own list (local ADR 0092 §13).
/// </summary>
/// <remarks>Rules: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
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
            var total = 0;
            foreach (var link in All.Where(link => NoEstimateIsInvented.Check(link.Effort)))
            {
                total = RegisteredEffortIsSummed.Apply(total, link.Effort ?? 0, static (sum, effort) => sum + effort);
            }

            return total;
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
/// Merges the candidates a roadmap item gathers into one list per source and orders
/// them the way the work is ordered. Pure functions of their input, so the merge and
/// the order can be asserted without a store.
/// </summary>
/// <remarks>Rules: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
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
    /// Orders gathered links so that nothing comes before something it waits on, ties
    /// in the order handed in; a cycle is released at its earliest waiter rather than
    /// refused, and a wait on a key not in the input is no edge. Never throws on a cycle.
    /// </summary>
    /// <remarks>Rules: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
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
    /// Groups gathered links into waves, what could run side by side: a link's wave is
    /// one past the latest wave of anything it waits on. Tolerant as
    /// <see cref="InDependencyOrder"/> is, and within a wave links keep its order.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-plans-waves-follow-its-dependencies</remarks>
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
        var picked = -1;
        for (var index = 0; index < emitted.Length; index++)
        {
            if (emitted[index] || !qualifies(index)) continue;
            if (earliest < 0) earliest = index;
            picked = index;
        }

        if (earliest >= 0) picked = earliestWins.Apply(picked, earliest, static (_, first) => first);
        return picked;
    }

    private static RollupOrigin Combine(RollupOrigin first, RollupOrigin second) =>
        first == second ? first : RollupOrigin.Both;
}
