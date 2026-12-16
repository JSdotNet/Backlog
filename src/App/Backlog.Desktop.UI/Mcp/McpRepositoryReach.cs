using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// Which repository a call reaches, read from what the app holds (local ADR 0080 §2): an entry's
/// repositories, the repository a Claude session runs in, a delivery run's, and an import plan's.
/// <see cref="McpProjectManagerAccess"/> holds a grant bound to one repository to these answers,
/// and <c>list_needs_you</c> narrows its list by <see cref="RepositoryOfAsync"/>.
/// <para>
/// <b>Fails closed.</b> A part the host did not compose, a read that throws, or a thing that
/// names no repository answers null or empty, and a bound grant is then refused: a call is never
/// admitted because its repository could not be read.
/// </para>
/// </summary>
/// <param name="entries">The backlog's entries; null where the host composed none.</param>
/// <param name="sessions">The session list; null where the host composed none.</param>
/// <param name="runs">The delivery runs; null where the host composed none.</param>
/// <param name="centre">The notification centre the questions are read from; null where none.</param>
/// <param name="directory">The registered repositories, to read an alias as <c>owner/name</c>; null where none.</param>
/// <param name="held">The questions Backlog holds for a project manager first (local ADR 0080 §3),
/// which a question id may name before it is published; null where none.</param>
public sealed class McpRepositoryReach(
    ITaskItems? entries = null,
    IAgentSessionSource? sessions = null,
    IDeliveryRunSource? runs = null,
    INotificationCentre? centre = null,
    IRepositoryDirectory? directory = null,
    IHeldQuestions? held = null) : IQuestionRepositoryReader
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
        if (entries is null) return [];

        try
        {
            var entry = await entries.GetAsync(id, cancellationToken).ConfigureAwait(false);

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
        if (entries is null || string.IsNullOrWhiteSpace(planId)) return null;

        try
        {
            var all = await entries.ListAsync(cancellationToken).ConfigureAwait(false);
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
    /// in that folder, by the one this app placed it in or the one it recorded. Paths compare
    /// without regard to case or slash direction. Empty for a worktree nothing names, or unreadable.
    /// </summary>
    public async Task<IReadOnlyList<string>> RepositoriesOfWorktreeAsync(string? worktree, CancellationToken cancellationToken = default)
    {
        if (FolderOf(worktree) is not { } folder) return [];

        var found = new List<string>();

        try
        {
            if (runs is not null)
            {
                var catalog = await runs.GetRunsAsync(cancellationToken).ConfigureAwait(false);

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
                }
            }

            if (sessions is not null)
            {
                var catalog = await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false);

                found.AddRange(catalog.Sessions
                    .Where(session => string.Equals(FolderOf(session.WorkingFolder), folder, StringComparison.OrdinalIgnoreCase))
                    .Select(session => Canonical(session.ResolvedRepository ?? session.Repository))
                    .OfType<string>());
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return [];
        }

        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase)];

        static string? FolderOf(string? path) =>
            string.IsNullOrWhiteSpace(path) ? null : path.Trim().Replace('\\', '/').TrimEnd('/');
    }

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
            var held = await centre.ListAsync(cancellationToken).ConfigureAwait(false);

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
