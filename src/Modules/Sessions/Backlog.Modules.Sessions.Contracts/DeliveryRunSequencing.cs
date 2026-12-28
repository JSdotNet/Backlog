using System.Text.Json.Nodes;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>
/// What pinning a run on a sequencer's configuration answered (local ADR 0094 §22): the pinned
/// version, lane, target branch and level with the run's first step, or the refusal that kept it
/// from starting on one.
/// </summary>
/// <param name="Answer">The pinned facts and the first step, verbatim, or null on a refusal.</param>
/// <param name="Refusal">Why the run could not start on the configuration, or null.</param>
public sealed record DeliveryRunSequenced(JsonObject? Answer, string? Refusal);

/// <summary>
/// The other half of <c>start_run</c> when a flow starts on a <c>delivery.sequencer@1</c>
/// configuration (devbook's engine contract, <b>The Sequencer</b>): the surface records the run,
/// and this pins it on the configuration. Declared here, where <c>start_run</c> is served, and
/// answered by the context that keeps the configurations — Sessions never reads one.
/// </summary>
public interface IDeliveryRunSequencer
{
    /// <summary>
    /// Pins <paramref name="runId"/> on <paramref name="configuration"/>, or answers what it
    /// pinned before for a run that reattached. Null when sequencing is switched off, on which
    /// the run is recorded and follows the built-in order.
    /// </summary>
    /// <param name="worktree">The worktree the run works in.</param>
    /// <param name="runId">The run <c>start_run</c> recorded.</param>
    /// <param name="repository">The repository as <c>owner/name</c>, where the caller sent one.</param>
    /// <param name="skillId">The flow's skill id, which names the flow the run follows.</param>
    /// <param name="configuration">The <c>configuration</c> <c>get_configuration</c> answered.</param>
    /// <param name="version">The <c>version</c> <c>get_configuration</c> answered — the commit
    /// the run is pinned at — or null for the tip the sequencer reads now.</param>
    /// <param name="entryId">The Backlog entry the run works, or null.</param>
    /// <param name="level">The autonomy level the run's brief holds it to, or null. It only ever
    /// lowers the level the run is pinned at.</param>
    Task<DeliveryRunSequenced?> StartAsync(
        string worktree,
        string runId,
        string? repository,
        string skillId,
        string configuration,
        string? version,
        Guid? entryId,
        string? level,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Until when the run's undecided Personal Validation gate is held for the repository's
    /// project manager (local ADR 0094 §17) — while it holds, the person is not asked yet — or
    /// null where nothing holds it: sequencing switched off, a run not sequenced, at another
    /// step, decided, or a hold over.
    /// </summary>
    /// <param name="worktree">The worktree the run works in.</param>
    /// <param name="runId">The run <c>start_run</c> recorded.</param>
    Task<DateTimeOffset?> ProjectManagerHoldAsync(string worktree, string runId, CancellationToken cancellationToken = default);
}
