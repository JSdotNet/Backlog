using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Factory.Sessions;

/// <summary>
/// A run's own record as Sessions keeps it, read and written through the delivery surface's
/// port: its stages, its kind and its Personal Validation answer — the one the question's four
/// answers and a desktop decision write (local ADR 0094 §26).
/// </summary>
public sealed class SessionRunRecords(IDeliverySurfaceLifecycle surface) : IRunRecords
{
    /// <inheritdoc />
    public async Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default) =>
        RecordOf(await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    public IRunRecordWatch Watch(string worktree, string runId) => new RecordWatch(surface.GetRunWatch(worktree, runId));

    private static RunRecord? RecordOf(DeliveryRun? run)
    {
        if (run is null) return null;

        var approval = run.Approval is { } held
            ? new RunApproval(held.Decision, held.Note, held.DecidedAt, held.Choice, held.FollowUpEntryId)
            : null;

        return new RunRecord([.. run.Stages.Select(stage => stage.Name)], run.ChangeKind, approval)
        {
            LinkUrls = [.. run.Stages.SelectMany(stage => stage.Links).Select(link => link.Url).OfType<string>()],
        };
    }

    /// <inheritdoc />
    public Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default) =>
        surface.SetRunContextAsync(worktree, runId, approval: approval, approvalNote: note, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default) =>
        surface.AskHeldValidationAsync(worktree, runId, cancellationToken);

    private sealed class RecordWatch(IDeliveryRunWatch watch) : IRunRecordWatch
    {
        public async Task<RunRecord?> ReadAsync(CancellationToken cancellationToken = default) =>
            RecordOf(await watch.ReadAsync(cancellationToken).ConfigureAwait(false));
    }
}
