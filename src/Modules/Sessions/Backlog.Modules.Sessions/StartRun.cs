using System.ComponentModel;
using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SurfaceTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>start_run</c> of <c>delivery.surface.lifecycle@1</c>: begins a run, or reattaches to the
/// one already under way for this skill in this worktree.
/// <para>
/// Reattaching rather than refusing is the engine's rule and the reason the tool is marked
/// idempotent: a resumed session calls it again with the same arguments and has to get the run
/// it left, not a second one beside it.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#delivery-run-recording</remarks>
public static class StartRun
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Worktree,
        string SkillId,
        string Title,
        IReadOnlyList<string> Stages,
        string? ChangeKind = null,
        string? SessionId = null,
        string? Trigger = null,
        string? Schedule = null,
        string? Repo = null,
        string? Configuration = null,
        string? Version = null,
        Guid? EntryId = null,
        string? Level = null);

    /// <summary>Records the run, then pins it on the configuration named, where one is.</summary>
    /// <param name="surface">The delivery surface's port.</param>
    /// <param name="sequencer">The factory sequencer; null where the host composed none, and then
    /// a configuration is not pinned.</param>
    public sealed class Handler(IDeliverySurfaceLifecycle surface, IDeliveryRunSequencer? sequencer = null) : ICommandHandler<Command, RunStartedPayload>
    {
        public async Task<RunStartedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (worktree, skillId, title, stages, changeKind, sessionId, trigger, schedule, repo, configuration, version, entryId, level) = command;

            var started = await surface
                .StartRunAsync(worktree, skillId, title, stages, changeKind, sessionId, trigger, schedule, repo, cancellationToken)
                .ConfigureAwait(false) switch
            {
                Ok<DeliveryRunStarted>(var value) => value,
                Failure { Error: var refused } => throw Relayed(refused, nameof(trigger)),
            };

            if (string.IsNullOrWhiteSpace(configuration) || sequencer is null) return Projections.RunStarted(started);

            // The run is recorded either way; pinning it on the configuration is the sequencer's,
            // and a refusal there is the caller's to see — a run never falls back mid-run, so it
            // must not start believing it follows a configuration it does not.
            var sequenced = await sequencer
                .StartAsync(worktree, started.RunId, repo, skillId, configuration, version, entryId, level, cancellationToken)
                .ConfigureAwait(false);

            if (sequenced?.Refusal is { } refusal) throw new McpException(refusal);

            return Projections.RunStarted(started) with { Sequencer = sequenced?.Answer };
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, RunStartedPayload> handler)
    {
        public const string Name = "start_run";

        [McpServerTool(
            Name = Name,
            Title = "Start or reattach to a run",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Starts tracking a run and declares its stages in order, or reattaches to the run already in progress for "
            + "the same skill in the same worktree and answers resumed:true — continue from the first stage that is "
            + "not done rather than starting over. Pass every stage the flow will run, including the shared closing "
            + "phases, because stages are addressed by their index in this list.")]
        public Task<RunStartedPayload> StartRunAsync(
            [Description("The full path of the worktree the run is running in.")]
            string worktree,
            [Description("The flow's skill id, e.g. flow-code. What a reattach matches on, with the worktree.")]
            string skillId,
            [Description("A short title for the run, as the pane lists it.")]
            string title,
            [Description("The stage names, in the order the flow runs them. Stages are addressed by index into this list.")]
            IReadOnlyList<string> stages,
            [Description("Optional. The change kind, when it is already known: new-functionality, bug-fix, dependency-update or none.")]
            string? changeKind = null,
            [Description("Optional. The host's session id, so the run and the session it ran in join by identity rather than by time.")]
            string? sessionId = null,
            [Description("Optional. What started the run: attended when a person did, scheduled when a schedule fired it. Omitted reads as attended.")]
            string? trigger = null,
            [Description("Optional. The catalog name of the schedule that fired the run, e.g. devbook-pull-sweep. Scheduled runs are grouped by it.")]
            string? schedule = null,
            [Description("Optional. The repository the run works in, as owner/name. A scheduled run sends it.")]
            string? repo = null,
            [Description("Optional. The configuration get_configuration answered, when the run follows the repository's factory configuration (delivery.sequencer@1): \".devbook/factory.json\". Send repo and version with it. The run is then pinned on the file at that commit, the lane Scope picks, the target branch and the autonomy level, and the answer carries sequencer: the pinned facts and the first step.")]
            string? configuration = null,
            [Description("Optional, with configuration. The version get_configuration answered: the commit the run is pinned at.")]
            string? version = null,
            [Description("Optional. The Backlog entry the run works, as a GUID, when it follows a configuration.")]
            Guid? entryId = null,
            [Description("Optional, with configuration. Send manual when the brief that started the run holds it for a person, as a fixer's does: the run is then pinned at the lower of this and the repository's level, so only a person answers its Personal Validation, whatever the size of its change. It never raises the level.")]
            string? level = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(
                new Command(worktree, skillId, title, stages, changeKind, sessionId, trigger, schedule, repo, configuration, version, entryId, level),
                cancellationToken);
    }
}
