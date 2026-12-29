using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Gates;

/// <summary>The project manager as the sequencer sees it, through Sessions' published surface:
/// whether one is checked in for a repository, the queue approval a run carries
/// (<see cref="ProjectManagers.QueueApprovalOf"/>), and the session it decides from. Anything not composed or not read answers none.</summary>
/// <remarks>Rule: local ADR 0094 §17</remarks>
/// <param name="presence">Whether a project manager is checked in; null where none.</param>
/// <param name="requests">The session request queue; null where none.</param>
/// <param name="surface">The delivery surface, read for the run's sessions; null where none.</param>
/// <param name="scopes">Where Work's entries are resolved, for an entry's plan; null where none.</param>
/// <param name="sessions">The session inventory, for the ids a request's session goes by, whether a
/// plan request's session still runs, and what a project manager's runs on; null leaves a plan's
/// child run with no approval.</param>
public sealed class SessionProjectManagerGates(
    Func<IProjectManagerPresence?> presence,
    Func<ISessionRequestStore?> requests,
    IDeliverySurfaceLifecycle? surface,
    IServiceScopeFactory? scopes = null,
    Func<IAgentSessionSource?>? sessions = null) : IProjectManagerGates
{
    /// <inheritdoc />
    public async Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
        presence() is { } present ? await present.TickForAsync(repository, ProjectManagerDuty.Gates, cancellationToken).ConfigureAwait(false) : null;

    /// <inheritdoc />
    public async Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default)
    {
        if (requests() is not { } queue) return null;

        var listed = await queue.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var runSessions = surface is null
            ? []
            : (await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false))?.SessionIds ?? [];
        var plans = entryId is { } entry ? await PlansOfAsync(entry, cancellationToken).ConfigureAwait(false) : [];
        IReadOnlyList<AgentSession> known = sessions?.Invoke() is { } source
            ? (await source.GetSessionsAsync(cancellationToken).ConfigureAwait(false)).Sessions
            : [];
        var running = RunningSessions(known);

        var mine = listed.Where(request => string.Equals(request.Repository.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase));

        return ProjectManagers.QueueApprovalOf(mine, runSessions, plans, startedAt, running.Contains, known) is { } approval
            ? new RunQueueApproval(approval.Kind == SessionRequestKind.Plan ? $"plan +{approval.PlanTag}" : "entry", approval.ApprovedAt)
            : null;
    }

    /// <inheritdoc />
    public async Task<ProjectManagerSession?> SessionForAsync(string repository, string worktree, string runId, CancellationToken cancellationToken = default)
    {
        if (presence() is not { } present) return null;
        if (await present.SessionForAsync(repository, cancellationToken).ConfigureAwait(false) is not { } id) return null;

        var session = sessions?.Invoke() is { } source
            ? (await source.GetSessionsAsync(cancellationToken).ConfigureAwait(false)).Sessions
                .FirstOrDefault(listed => Same(listed.Id, id) || Same(listed.DesktopSessionId, id))
            : null;

        // A session may go by its transcript's id or the desktop app's: either ties it to the run.
        string?[] own = [id, session?.Id, session?.DesktopSessionId];
        var worked = surface is null
            ? null
            : (await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false))?.SessionIds;

        // A session that used several models does not say which one judged, so none is named.
        return new ProjectManagerSession(
            session?.Kind == AgentSessionKind.Claude ? "anthropic" : null,
            session?.ModelUsage is [var only] ? only.Model : null,
            worked is { Count: > 0 } ? worked.Any(run => own.Any(mine => Same(mine, run))) : null);

        static bool Same(string? a, string? b) =>
            !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The ids of the sessions in <paramref name="known"/> not finished, by the transcript's
    /// id and the desktop app's alike; none where it holds none.</summary>
    private static HashSet<string> RunningSessions(IReadOnlyList<AgentSession> known) =>
        known
            .Where(session => session.State != AgentSessionState.Finished)
            .SelectMany(session => new[] { session.Id, session.DesktopSessionId })
            .OfType<string>()
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The plans <paramref name="entryId"/> belongs to: the import plan it came from and
    /// every plan tag it carries.</summary>
    private async Task<IReadOnlyList<string>> PlansOfAsync(Guid entryId, CancellationToken cancellationToken)
    {
        if (scopes is null) return [];

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            if (scope.ServiceProvider.GetService<IQueryHandler<GetTask.Query, TaskView?>>() is not { } tasks) return [];

            var entry = await tasks.Handle(new GetTask.Query(entryId), cancellationToken).ConfigureAwait(false);
            if (entry is null) return [];

            return [.. entry.Tags.Where(tag => tag.StartsWith('+')), .. entry.ImportPlanId is { } plan ? [plan] : Array.Empty<string>()];
        }
    }
}
