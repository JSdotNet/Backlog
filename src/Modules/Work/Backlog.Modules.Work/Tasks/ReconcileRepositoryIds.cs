using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>ReconcileRepositoryIds</c> use case, one file (local ADR 0085 §6).</summary>
public static class ReconcileRepositoryIds
{
    /// <summary>
    /// Brings every entry's <c>repo_ids</c> up to the identity the registry states, at startup
    /// and after the workspace root moves; an entry naming a renamed coordinate follows the rename.
    /// <para>
    /// Rewrites through <c>TaskItem.RenameRepository</c> so issue links move with the assignment.
    /// Idempotent, so it needs no version column (local ADR 0086 §4); the metadata line is composed
    /// from these fields, so no markdown is rewritten.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/domain.md#rename-record</remarks>
    public sealed record Command();

    /// <summary>
    /// Runs the pass and answers how many entries it changed.
    /// <para>
    /// A count rather than nothing, because the caller is a startup path with no
    /// screen of its own: the number is the only way a test — or a log line — can
    /// tell "there was nothing to do" from "it did not run".
    /// </para>
    /// </summary>
    public sealed class Handler(ITaskRepository entries, IRepositoryDirectory repositories)
        : ICommandHandler<Command, Result<int>>
    {
        public async Task<Result<int>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Snapshotted, because the loop below saves into the same store it is
            // reading from. Every real adapter materialises its answer, but a use case
            // that only works against the ones that do is a use case waiting to break.
            var stored = (await entries.ListAsync(cancellationToken)).ToList();

            // One memo for the whole pass, keyed on the stored value exactly as it is
            // written. A workspace where forty entries name one repository is one
            // question about one repository, and asking forty times is how an
            // id-shaped value nothing recognises would get registered forty times.
            var canonical = new Dictionary<string, string>(StringComparer.Ordinal);
            var changed = 0;

            foreach (var entry in stored)
            {
                // Written only when something actually moved. A second run over a
                // reconciled workspace is a pure read, which is what makes the pass
                // safe to put on every start rather than behind a once-flag.
                if (!Reconcile(entry, canonical)) continue;

                await entries.SaveAsync(entry, cancellationToken);
                changed++;
            }

            return changed;
        }

        /// <summary>
        /// Moves every value the entry names — an assignment or an issue link — to
        /// its canonical form, and answers whether anything moved.
        /// <para>
        /// One rename per distinct stored value, which de-duplicates for the reason
        /// the resolver does: before the registry has spoken, two casings of one
        /// repository are genuinely two strings, and after it both land on the one
        /// spelling and collapse into one assignment.
        /// </para>
        /// </summary>
        private bool Reconcile(TaskItem entry, Dictionary<string, string> canonical)
        {
            var moved = false;

            var named = entry.RepoIds
                .Concat(entry.ProjectionRefs.Select(link => link.RepoId))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            foreach (var value in named)
            {
                var answer = Memoized(value, canonical);
                if (string.Equals(answer, value, StringComparison.Ordinal)) continue;
                if (string.IsNullOrWhiteSpace(value)) continue;

                moved |= entry.RenameRepository(value.Trim(), answer);
            }

            return moved;
        }

        private string Memoized(string value, Dictionary<string, string> canonical)
        {
            if (canonical.TryGetValue(value, out var already)) return already;

            var answer = Canonical(value);
            canonical[value] = answer;
            return answer;
        }

        /// <summary>
        /// One stored value, reconciled: a known alias or id answers the registry's own spelling; an
        /// unknown <c>owner/name</c> is registered as a directory-less repository; anything else, an
        /// alias-shaped typo, a removed id or an id whose registration failed, stays as written.
        /// <para>
        /// Not <c>RepositoryIdResolver</c>: that registers everything unrecognised or nothing, and this
        /// needs an answer that depends on the value's shape.
        /// </para>
        /// </summary>
        /// <remarks>Rule: .devbook/domain/repositories/domain.md#removal-record (local ADR 0096)</remarks>
        private string Canonical(string value)
        {
            if (repositories.Resolve(value) is { } known) return known.Id;

            if (!IsIdShaped(value) || repositories.WasRemoved(value)) return value;

            return repositories.Register(value) switch
            {
                Ok<TasksRepositoryRef>(var registered) => registered.Id,
                Failure => value,
            };
        }

        /// <summary>Whether a value is an <c>owner/name</c> coordinate: exactly two
        /// non-empty parts either side of a single <c>/</c>. The same test the
        /// registry applies when it reads a row, so a value this pass registers is a
        /// value the registry will keep.</summary>
        private static bool IsIdShaped(string value)
        {
            var parts = value.Split('/');
            return parts.Length == 2 && parts.All(part => part.Trim().Length > 0);
        }
    }
}
