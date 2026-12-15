using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// The project manager as the sequencer sees it (local ADR 0080 §3), read through the Sessions
/// context's published surface: whether one is checked in for a repository, from the loops'
/// check-ins; and the person's queue approval a run carries — an entry or plan request one of the
/// run's sessions was started from, that queued its entry, or that queued a plan its entry
/// belongs to (<see cref="ProjectManagers.QueueApprovalOf"/>). Every part the host did not
/// compose, and every read that fails, answers none: nothing is held on a guess, and no gate is
/// decided under an approval that could not be read.
/// </summary>
/// <param name="presence">Whether a project manager is checked in; null where the host composed none.</param>
/// <param name="requests">The session request queue; null where the host composed none.</param>
/// <param name="surface">The delivery surface, read for the run's sessions; null where none.</param>
/// <param name="scopes">Where Work's scoped entries are resolved, for the plan an entry belongs to; null where none.</param>
public sealed class SessionProjectManagerGates(
    Func<IProjectManagerPresence?> presence,
    Func<ISessionRequestStore?> requests,
    IDeliverySurfaceLifecycle? surface,
    IServiceScopeFactory? scopes = null) : IProjectManagerGates
{
    /// <inheritdoc />
    public async Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
        presence() is { } present ? await present.TickForAsync(repository, cancellationToken).ConfigureAwait(false) : null;

    /// <inheritdoc />
    public async Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, CancellationToken cancellationToken = default)
    {
        if (requests() is not { } queue) return null;

        var listed = await queue.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var sessions = surface is null
            ? []
            : (await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false))?.SessionIds ?? [];
        var plans = entryId is { } entry ? await PlansOfAsync(entry, cancellationToken).ConfigureAwait(false) : [];

        var mine = listed.Where(request => string.Equals(request.Repository.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase));

        return ProjectManagers.QueueApprovalOf(mine, sessions, entryId, plans) is { } approval
            ? new RunQueueApproval(approval.Kind == SessionRequestKind.Plan ? $"plan +{approval.PlanTag}" : "entry", approval.ApprovedAt)
            : null;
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
