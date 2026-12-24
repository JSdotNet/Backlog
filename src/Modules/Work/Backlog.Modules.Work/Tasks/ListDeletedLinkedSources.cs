using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>ListDeletedLinkedSources</c> use case, one file (local ADR 0085 §6).</summary>
public static class ListDeletedLinkedSources
{
    /// <summary>
    /// The sources with deleted linked tasks: every connector-and-target pair a
    /// tombstoned task names, with how many it names (local ADR 0096 §15), connected or not.
    /// <para>
    /// Matched as <see cref="ConnectedTarget.Is"/> matches, and shown in the spelling of the task deleted last.
    /// </para>
    /// </summary>
    public sealed record Query;

    /// <summary>One tombstone that names a source, projected by the read port.</summary>
    /// <param name="SourceRef">The source the deleted task followed.</param>
    /// <param name="UpdatedAt">When it last changed, which picks a source's spelling.</param>
    public sealed record Row(SourceRef SourceRef, DateTimeOffset UpdatedAt);

    public sealed class Handler(ITaskReads reads)
        : IQueryHandler<Query, IReadOnlyList<DeletedLinkedSource>>
    {
        public async Task<IReadOnlyList<DeletedLinkedSource>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var deleted = await reads.ListDeletedLinkedAsync(cancellationToken).ConfigureAwait(false);

            var sources = deleted
                .GroupBy(task => (task.SourceRef.ConnectorId, task.SourceRef.Target), PairComparer.Instance)
                .Select(group => new DeletedLinkedSource(
                    group.Key.ConnectorId,
                    group
                        .OrderByDescending(task => task.UpdatedAt)
                        .ThenBy(task => task.SourceRef.Target, StringComparer.Ordinal)
                        .First().SourceRef.Target,
                    group.Count()))
                .OrderBy(source => source.ConnectorId, StringComparer.Ordinal)
                .ThenBy(source => source.Target, StringComparer.OrdinalIgnoreCase);

            return [.. sources];
        }

        /// <summary>A pair as <see cref="ConnectedTarget.Is"/> compares one: the
        /// connector id exactly, the target without regard to case.</summary>
        private sealed class PairComparer : IEqualityComparer<(string ConnectorId, string Target)>
        {
            public static readonly PairComparer Instance = new();

            public bool Equals((string ConnectorId, string Target) x, (string ConnectorId, string Target) y) =>
                string.Equals(x.ConnectorId, y.ConnectorId, StringComparison.Ordinal)
                && string.Equals(x.Target, y.Target, StringComparison.OrdinalIgnoreCase);

            public int GetHashCode((string ConnectorId, string Target) obj) => HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.ConnectorId),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Target));
        }
    }
}
