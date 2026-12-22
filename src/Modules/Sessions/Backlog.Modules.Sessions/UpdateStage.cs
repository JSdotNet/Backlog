using System.ComponentModel;
using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SurfaceTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>update_stage</c> of <c>delivery.surface.lifecycle@1</c>: moves one stage, addressed by its
/// index in the list the run was started with.
/// <para>
/// Not idempotent, and that is the adapter's behaviour rather than a caution: the completion
/// count increments on every transition to <c>done</c>, so a stage re-run after requested changes
/// is visibly a second pass rather than the same one restated.
/// </para>
/// </summary>
public static class UpdateStage
{
    /// <summary>The tool's arguments as a model sent them. <c>execution</c> binds as a
    /// <see cref="JsonElement"/>, so a non-object reaches the handler and is refused by name.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Worktree,
        string RunId,
        int StageIndex,
        string Status,
        string? Output = null,
        IReadOnlyList<StageLinkInput>? Links = null,
        IReadOnlyList<ScenarioInput>? Scenarios = null,
        MonitoringInput? Monitoring = null,
        JsonElement? Execution = null,
        IReadOnlyList<EvidenceInput>? Evidence = null,
        string? SessionId = null);

    /// <summary>Moves the stage through the surface's port, its refusals relayed on the argument they judged.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : ICommandHandler<Command, StageUpdatedPayload>
    {
        public async Task<StageUpdatedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (worktree, runId, stageIndex, status, output, links, scenarios, monitoring, execution, evidence, _) = command;

            // Before the port, so a refused execution leaves the stage as it was rather
            // than half-moved.
            var executed = ObjectOrRefuse(execution, nameof(execution));

            var updated = await surface
                .UpdateStageAsync(
                    worktree,
                    runId,
                    stageIndex,
                    status,
                    output,
                    Projections.StageLinks(links),
                    Projections.Scenarios(scenarios),
                    Projections.Monitoring(monitoring),
                    executed,
                    Projections.Evidence(evidence),
                    cancellationToken)
                .ConfigureAwait(false) switch
            {
                Ok<DeliveryStageUpdated>(var value) => value,
                Failure { Error: var refused } when refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownStageStatusIsRefused.Id
                    => throw Relayed(refused, nameof(status)),
                Failure { Error: var refused } => throw Relayed(refused, nameof(stageIndex), stageIndex),
            };

            return Projections.StageUpdated(updated);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, StageUpdatedPayload> handler)
    {
        public const string Name = "update_stage";

        [McpServerTool(
            Name = Name,
            Title = "Update one stage of a run",
            ReadOnly = false,
            Idempotent = false,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Moves one stage of a run, addressed by its index in the stage list start_run was given, and answers with "
            + "the stage's new status and how many times it has completed. An index outside that list is refused rather "
            + "than ignored, as is a status outside pending, in_progress, done, blocked and skipped. Each transition to "
            + "done counts, so a stage re-run after requested changes reads as a second pass. An execution replaces the "
            + "stage's earlier one whole; a call without one keeps it. A verify stage may pass evidence, one entry per "
            + "journey part it ran.")]
        public Task<StageUpdatedPayload> UpdateStageAsync(
            [Description("The full path of the worktree the run is running in.")]
            string worktree,
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("The stage's index in the list start_run was given, from zero.")]
            int stageIndex,
            [Description("pending, in_progress, done, blocked or skipped.")]
            string status,
            [Description("Optional. What the stage did and produced, as the pane shows it.")]
            string? output = null,
            [Description("Optional. Links to show against the stage — the started application, a review target.")]
            IReadOnlyList<StageLinkInput>? links = null,
            [Description("Optional. QA scenarios and how each one went.")]
            IReadOnlyList<ScenarioInput>? scenarios = null,
            [Description("Optional. What a runtime monitor observed while the stage ran.")]
            MonitoringInput? monitoring = null,
            [Description("Optional. A JSON object: how the stage ran — mode, agent, runner, skill, model, effort, mcp, fallback, qualifier, runs of { agent, model, effort, slice, round }, and the pass's counts: round (the implement-review round, from 1), blockers (Review's open blockers) and defectsFound (Verify's defects review had passed). Kept verbatim; anything but an object is refused.")]
            JsonElement? execution = null,
            [Description("Optional. The journey parts a verify stage ran, one per part, read from the journey's run.json beside its scenarios file, .devbook/domain/<context>/scenarios/<journey>/run.json: the journey's anchor as stem, the part's anchor, its outcome (passed, failed or not-run) and the run's ranAt. Shown per part against the stage.")]
            IReadOnlyList<EvidenceInput>? evidence = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(
                new Command(worktree, runId, stageIndex, status, output, links, scenarios, monitoring, execution, evidence, sessionId),
                cancellationToken);
    }
}
