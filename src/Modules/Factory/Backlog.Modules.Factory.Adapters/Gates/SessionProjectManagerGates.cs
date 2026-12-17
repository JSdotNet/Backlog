using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>The project manager as the sequencer sees it, through Sessions' published surface:
/// whether one is checked in for a repository, and the queue approval a run carries
/// (<see cref="ProjectManagers.QueueApprovalOf"/>). Anything not composed or not read answers none.</summary>
/// <remarks>Rule: local ADR 0080 §3</remarks>
/// <param name="presence">Whether a project manager is checked in; null where none.</param>
/// <param name="requests">The session request queue; null where none.</param>
/// <param name="surface">The delivery surface, read for the run's sessions; null where none.</param>
/// <param name="scopes">Where Work's entries are resolved, for an entry's plan; null where none.</param>
/// <param name="sessions">The session inventory, for whether a plan request's session still runs;
/// null leaves a plan's child run with no approval.</param>
public sealed class SessionProjectManagerGates(
    Func<IProjectManagerPresence?> presence,
    Func<ISessionRequestStore?> requests,
    IDeliverySurfaceLifecycle? surface,
    IServiceScopeFactory? scopes = null,
    Func<IAgentSessionSource?>? sessions = null) : IProjectManagerGates
{
    /// <inheritdoc />
    public async Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
        presence() is { } present ? await present.TickForAsync(repository, cancellationToken).ConfigureAwait(false) : null;

    /// <inheritdoc />
    public async Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default)
    {
        if (requests() is not { } queue) return null;

        var listed = await queue.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var runSessions = surface is null
            ? []
            : (await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false))?.SessionIds ?? [];
        var plans = entryId is { } entry ? await PlansOfAsync(entry, cancellationToken).ConfigureAwait(false) : [];
        IReadOnlySet<string> running = plans.Count > 0 ? await RunningSessionsAsync(cancellationToken).ConfigureAwait(false) : new HashSet<string>();

        var mine = listed.Where(request => string.Equals(request.Repository.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase));

        return ProjectManagers.QueueApprovalOf(mine, runSessions, plans, startedAt, running.Contains) is { } approval
            ? new RunQueueApproval(approval.Kind == SessionRequestKind.Plan ? $"plan +{approval.PlanTag}" : "entry", approval.ApprovedAt)
            : null;
    }

    /// <summary>The sessions the inventory reads as not finished; none where it holds none.</summary>
    private async Task<IReadOnlySet<string>> RunningSessionsAsync(CancellationToken cancellationToken)
    {
        if (sessions?.Invoke() is not { } source) return new HashSet<string>();

        var catalog = await source.GetSessionsAsync(cancellationToken).ConfigureAwait(false);

        return catalog.Sessions
            .Where(session => session.State != AgentSessionState.Finished)
            .Select(session => session.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The plans <paramref name="entryId"/> belongs to: the import plan it came from and
    /// every plan tag it carries.</summary>
    private async Task<IReadOnlyList<string>> PlansOfAsync(Guid entryId, CancellationToken cancellationToken)
    {
        if (scopes is null) return [];

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            if (scope.ServiceProvider.GetService<ITaskItems>() is not { } tasks) return [];

            var entry = await tasks.GetAsync(entryId, cancellationToken).ConfigureAwait(false);
            if (entry is null) return [];

            return [.. entry.Tags.Where(tag => tag.StartsWith('+')), .. entry.ImportPlanId is { } plan ? [plan] : Array.Empty<string>()];
        }
    }
}
