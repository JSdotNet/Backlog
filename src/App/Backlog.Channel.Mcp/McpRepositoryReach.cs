using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Channel.Mcp;

/// <summary>
/// Which repository a call reaches (an entry's, a session's, a run's or a plan's), for
/// <see cref="McpProjectManagerAccess"/> (local ADR 0094 §16), and this host's
/// <see cref="IQuestionRepositoryReader"/>: the repository <c>list_needs_you</c> names on each
/// question it lists, a held one placed by its session. Fails closed: an unknown answers null or
/// empty. Each parameter is null where the host composed none.
/// </summary>
/// <param name="get">One backlog entry by its id; null where the host composed none.</param>
/// <param name="list">The backlog in rank order; null where the host composed none.</param>
/// <param name="sessions">The session list; null where the host composed none.</param>
/// <param name="runs">The delivery runs; null where the host composed none.</param>
/// <param name="centre">The notification centre the questions are read from; null where none.</param>
/// <param name="directory">The registered repositories, to read an alias as <c>owner/name</c>; null where none.</param>
/// <param name="held">The questions Backlog holds for a project manager first (local ADR 0094 §17),
/// which a question id may name before it is published; null where none.</param>
/// <param name="clones">The clones registered on this machine, which place a worktree nothing is
/// recorded in; null where the host composed none.</param>
public sealed class McpRepositoryReach(
    IQueryHandler<GetTask.Query, TaskView?>? get = null,
    IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>? list = null,
    IAgentSessionSource? sessions = null,
    IDeliveryRunSource? runs = null,
    NotificationScreen? centre = null,
    IRepositoryDirectory? directory = null,
    IHeldQuestions? held = null,
    IRegisteredClones? clones = null) : IQuestionRepositoryReader
{
    /// <summary>Whether <paramref name="repository"/> names <paramref name="bound"/>: the same
    /// <c>owner/name</c> without regard to case, an alias read through the registry first.</summary>
    public bool Names(string? repository, string bound) =>
        !string.IsNullOrWhiteSpace(repository)
        && string.Equals(Canonical(repository), bound.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The repositories entry <paramref name="id"/> is filed against, as <c>owner/name</c>;
    /// empty for an entry that is unknown, filed against none, or unreadable.</summary>
    public async Task<IReadOnlyList<string>> RepositoriesOfEntryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (get is null) return [];

        try
        {
            var entry = await get.Handle(new GetTask.Query(id), cancellationToken).ConfigureAwait(false);

            return entry?.RepoIds is { } repositories ? [.. repositories.Select(Canonical).OfType<string>()] : [];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>The repositories of every entry of the import plan <paramref name="planId"/>, as
    /// <c>get_plan_items</c> reads the plan; null when the plan cannot be read, so it is refused.</summary>
    public async Task<IReadOnlyList<string>?> RepositoriesOfPlanAsync(string planId, CancellationToken cancellationToken = default)
    {
        if (list is null || string.IsNullOrWhiteSpace(planId)) return null;

        try
        {
            var all = await list.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
            var plan = all.Where(entry => entry.ImportPlanId is { } owner
                ? string.Equals(owner, planId, StringComparison.Ordinal)
                : entry.Tags.Contains(planId, StringComparer.Ordinal)).ToList();

            // An entry of the plan filed against no repository reaches no repository's plan.
            return [.. plan.Select(entry => (entry.RepoIds ?? []).Select(Canonical).OfType<string>().FirstOrDefault() ?? string.Empty)];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>The repository the Claude session <paramref name="sessionId"/> runs in: the one this
    /// app placed it in, else the one it recorded; null when unknown.</summary>
    public async Task<string?> RepositoryOfSessionAsync(string? sessionId, CancellationToken cancellationToken = default)
    {
        if (sessions is null || string.IsNullOrWhiteSpace(sessionId)) return null;

        try
        {
            var catalog = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);
            var session = catalog.Sessions.FirstOrDefault(candidate => string.Equals(candidate.Id, sessionId.Trim(), StringComparison.Ordinal));

            return Canonical(session?.ResolvedRepository ?? session?.Repository);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>The repository of delivery run <paramref name="runId"/>: the one it stated, else
    /// the repository of a session it ran in; null when unknown.</summary>
    public async Task<string?> RepositoryOfRunAsync(string? runId, CancellationToken cancellationToken = default)
    {
        if (runs is null || string.IsNullOrWhiteSpace(runId)) return null;

        try
        {
            var catalog = await runs.GetRunsAsync(cancellationToken).ConfigureAwait(false);

            if (catalog.Runs.FirstOrDefault(run => string.Equals(run.Id, runId.Trim(), StringComparison.Ordinal)) is not { } found) return null;
            if (Canonical(found.Repository) is { } stated) return stated;

            foreach (var session in found.SessionIds)
            {
                if (await RepositoryOfSessionAsync(session, cancellationToken).ConfigureAwait(false) is { } placed) return placed;
            }

            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// The repositories the worktree at <paramref name="worktree"/> is known in: each run recorded
    /// there, by the repository it stated or a session it ran in, and each Claude session working
    /// in that folder, by the one this app placed it in or the one it recorded. With no run
    /// there and no session naming one, the repository whose registered clone git links the worktree to. Paths compare
    /// without regard to case or slash direction. Empty for a worktree nothing places, or unreadable.
    /// </summary>
    public async Task<IReadOnlyList<string>> RepositoriesOfWorktreeAsync(string? worktree, CancellationToken cancellationToken = default)
    {
        if (FolderOf(worktree) is not { } folder) return [];

        var found = new List<string>();

        // Whether a run there names no repository, or a source could not be read: git, which knows
        // nothing of either, then places nothing.
        var unknown = false;

        try
        {
            if (runs is not null)
            {
                var catalog = await runs.GetRunsAsync(cancellationToken).ConfigureAwait(false);
                unknown |= catalog.Unreadable.Count > 0;

                // A run is filed under its worktree's dashboard key (DeliveryRunWorktrees.KeyOf),
                // which hashes the path as spelled: both slash spellings are asked for.
                var keys = new HashSet<string>(
                    new[] { worktree!.Trim(), folder, folder.Replace('/', '\\') }
                        .Select(DeliveryRunWorktrees.KeyOf)
                        .OfType<string>(),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var run in catalog.Runs.Where(run => run.Worktree is { } filed
                    && (keys.Contains(filed) || string.Equals(FolderOf(filed), folder, StringComparison.OrdinalIgnoreCase))))
                {
                    if (await RepositoryOfRunAsync(run.Id, cancellationToken).ConfigureAwait(false) is { } repository) found.Add(repository);
                    else unknown = true;
                }
            }

            if (sessions is not null)
            {
                var catalog = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);
                unknown |= catalog.Unreadable.Count > 0;

                found.AddRange(catalog.Sessions
                    .Where(session => string.Equals(FolderOf(session.WorkingFolder), folder, StringComparison.OrdinalIgnoreCase))
                    .Select(session => Canonical(session.ResolvedRepository ?? session.Repository))
                    .OfType<string>());
            }

            if (found.Count == 0 && !unknown) found.AddRange(RepositoriesOfClone(worktree!.Trim()));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return [];
        }

        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase)];

        static string? FolderOf(string? path) =>
            string.IsNullOrWhiteSpace(path) ? null : path.Trim().Replace('\\', '/').TrimEnd('/');
    }

    /// <summary>The repositories registered with the clone git links <paramref name="worktree"/> to:
    /// both share one git folder. Empty for a folder git links to no registered clone.</summary>
    private IEnumerable<string> RepositoriesOfClone(string worktree) =>
        clones is not null && GitCommonFolder.Of(worktree) is { } common
            ? clones.List()
                .Where(clone => GitCommonFolder.Same(GitCommonFolder.Of(clone.CloneDirectory), common))
                .Select(clone => Canonical(clone.Repository))
                .OfType<string>()
            : [];

    /// <summary>The repository of the open question <paramref name="notificationId"/>: the session's
    /// when it is a question a Claude session asked about itself (<see cref="McpManagerAccess.MayAnswer"/>),
    /// published or still held for a project manager; null for any other — a gate, a pairing,
    /// another context's — and for one neither the centre nor the hold holds.</summary>
    public async Task<string?> RepositoryOfQuestionAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        if (held is not null)
        {
            try
            {
                var holding = await held.ListAsync(cancellationToken).ConfigureAwait(false);

                if (holding.FirstOrDefault(question => question.Id == notificationId) is { } waiting)
                {
                    return await RepositoryOfSessionAsync(waiting.SessionId, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        if (centre is null) return null;

        try
        {
            var held = await centre.List.Handle(new ListNotifications.Query(), cancellationToken).ConfigureAwait(false);

            return held.FirstOrDefault(view => view.Id == notificationId) is { } question
                ? await RepositoryOfAsync(question, cancellationToken).ConfigureAwait(false)
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public Task<string?> RepositoryOfAsync(NotificationView question, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);

        return McpManagerAccess.MayAnswer(question)
            ? RepositoryOfSessionAsync(question.Subject!.Id, cancellationToken)
            : Task.FromResult<string?>(null);
    }

    /// <summary><paramref name="repository"/> as <c>owner/name</c>: the registry's spelling where it
    /// knows it, else as written, trimmed; null for blank.</summary>
    private string? Canonical(string? repository)
    {
        if (string.IsNullOrWhiteSpace(repository)) return null;

        var trimmed = repository.Trim();

        try
        {
            return directory?.Resolve(trimmed)?.Id ?? trimmed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return trimmed;
        }
    }
}
