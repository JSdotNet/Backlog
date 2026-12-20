namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// The lifecycle graph an entry's status moves along, and the two questions anybody asks
/// of it: may it go there, and where may it go. A predicate only: each caller decides what
/// a refusal does.
/// </summary>
/// <remarks>
/// Rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle.
/// In Abstractions so a caller outside the module, such as the MCP <c>transition</c> tool listing the
/// legal next moves, reads it rather than a copy (local ADR 0085 §5); a static table, not a port method,
/// because the answer never varies per entry.
/// </remarks>
public static class EntryStatusFlow
{
    /// <summary>
    /// The graph itself: from each status, the statuses it may move to directly.
    /// <para>
    /// Private because the two methods below are the whole of what a caller
    /// needs, and an exposed dictionary is an exposed <em>mutable</em> dictionary
    /// unless somebody remembers to wrap it. The shape mirrors the mermaid
    /// diagram in <c>.devbook/domain/work/domain.task.md#task</c> edge for edge, so a reader can hold
    /// the two side by side and see that they agree.
    /// </para>
    /// </summary>
    private static readonly Dictionary<EntryStatus, EntryStatus[]> Transitions = new()
    {
        [EntryStatus.Draft] = [EntryStatus.Ready],
        [EntryStatus.Ready] = [EntryStatus.InProgress, EntryStatus.Draft],
        [EntryStatus.InProgress] = [EntryStatus.Done, EntryStatus.Ready],
        [EntryStatus.Done] = [EntryStatus.Archived, EntryStatus.InProgress],
        [EntryStatus.Archived] = [EntryStatus.Draft],
    };

    /// <summary>
    /// Whether an entry at <paramref name="from"/> may move directly to <paramref name="to"/>.
    /// <c>from == to</c> is allowed, so an idempotent re-run is not an error.
    /// </summary>
    public static bool IsAllowed(EntryStatus from, EntryStatus to) =>
        from == to || (Transitions.TryGetValue(from, out var allowed) && Array.IndexOf(allowed, to) >= 0);

    /// <summary>
    /// The statuses an entry at <paramref name="from"/> may move to, excluding the one it is
    /// already at; what a refusal is explained with. Never empty.
    /// </summary>
    /// <remarks>
    /// Wrapped rather than returning the stored array, which a caller could cast back and
    /// rewrite the lifecycle for the whole process.
    /// </remarks>
    public static IReadOnlyList<EntryStatus> NextFrom(EntryStatus from) =>
        Transitions.TryGetValue(from, out var allowed) ? Array.AsReadOnly(allowed) : [];
}
