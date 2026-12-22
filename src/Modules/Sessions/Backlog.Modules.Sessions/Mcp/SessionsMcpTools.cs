using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The Sessions MCP tool groups — the inventory, the delivery surface, run usage, schedules,
/// the session-request queue and the loop check-in — with the scope each tool requires and
/// the notice each write raises. Sessions' inbound surface, one group per use case's tool (local
/// ADR 0085 §6 and §8); the channel composes it into the catalog.
/// </summary>
public static class SessionsMcpTools
{
    /// <summary>The notice a session-request write names: none is raised, the Tasks pane
    /// polls (<see cref="Contracts.SessionRequests.PolledNotice"/>, published once for every
    /// tool set that writes the queue).</summary>
    public const string SessionRequestsPolled = Contracts.SessionRequests.PolledNotice;

    /// <summary>The notice a run write names: the Sessions pane reads its list on request and
    /// nothing polls (.devbook/domain/sessions/features.md#re-read-on-request). Making it live
    /// is a change of its own, which replaces these entries.</summary>
    public const string SessionsNotRefreshedYet =
        "Sessions pane: not refreshed yet - separate change (its list is read on request)";

    /// <summary>Why the tools' commands begin no unit of work of their own.</summary>
    public const string ThroughTheStores =
        "As before the tool became a use case, each write commits where its port commits it: the Sessions stores in their own transactions, a delivery run in its file, which no transaction holds.";

    /// <summary>The sessions tool, behind <c>sessions</c>. Its own group because it is its own
    /// switchable area: a person who has turned the sessions inventory off has turned off the
    /// thing this tool reads.</summary>
    public static McpToolGroup Sessions { get; } = new(
        SessionFeatures.Sessions,
        typeof(ListSessions.Tool),
        [ListSessions.Tool.Name]);

    /// <summary>
    /// The delivery surface — the operations of <c>delivery.surface.lifecycle@1</c> — behind
    /// <c>sessions</c>, the same key <see cref="Sessions"/> reads: the delivery surface is the
    /// Sessions context (local ADR 0093 §7). One group per use case, in the order of
    /// <see cref="DeliverySurfaceOperations.All"/>, the wire contract's one spelling, each tool's
    /// arguments checked against its schema first (<see cref="McpToolGroup.PreparesArguments"/>).
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Surface { get; } =
    [
        SurfaceGroup(typeof(OpenDashboard.Tool), OpenDashboard.Tool.Name),
        SurfaceGroup(typeof(StartRun.Tool), StartRun.Tool.Name),
        SurfaceGroup(typeof(RecordPrompt.Tool), RecordPrompt.Tool.Name),
        SurfaceGroup(typeof(SetRunContext.Tool), SetRunContext.Tool.Name),
        SurfaceGroup(typeof(UpdateStage.Tool), UpdateStage.Tool.Name),
        SurfaceGroup(typeof(FinishRun.Tool), FinishRun.Tool.Name),
        SurfaceGroup(typeof(ListRuns.Tool), ListRuns.Tool.Name),
        SurfaceGroup(typeof(GetRun.Tool), GetRun.Tool.Name),
    ];

    /// <summary>The delivery surface's tool names, in <see cref="Surface"/>'s order.</summary>
    public static IReadOnlyList<string> SurfaceToolNames { get; } = [.. Surface.SelectMany(group => group.ToolNames)];

    /// <summary>
    /// <c>list_run_usage</c>, the measured token figures of every run in a window, behind
    /// <c>sessions</c>. A group of its own rather than a tool on <see cref="SurfaceTools"/>
    /// because <c>get_run</c> leaves these figures out on purpose (<see cref="RunPayload"/>),
    /// and a tool beside it on the surface would hand them to the flow driving the run — the
    /// reader that must not have them.
    /// </summary>
    public static McpToolGroup Usage { get; } = new(
        SessionFeatures.Sessions,
        typeof(ListRunUsage.Tool),
        [ListRunUsage.Tool.Name]);

    /// <summary>
    /// <c>report_schedule_run</c>, a scheduled run's start, skip, finish or failure (local ADR
    /// 0094 §11), behind <c>sessions</c>: §14 puts the schedules in the Sessions area with no
    /// flag of their own.
    /// </summary>
    public static McpToolGroup Schedules { get; } = new(
        SessionFeatures.Sessions,
        typeof(ReportScheduleRun.Tool),
        [ReportScheduleRun.Tool.Name]);

    /// <summary>
    /// The dispatcher tools of local ADR 0094 §4 — claim a session request, report what came
    /// of it, list the queue — and the answer delivery tools beside them (local ADR 0094 §9),
    /// behind <c>session-requests</c>, the key that also gates the Start session action and
    /// the wait route (§5). Its own key rather than <c>sessions</c>: somebody who watches
    /// sessions has not thereby asked for sessions to be started.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> SessionRequests { get; } =
    [
        new(SessionFeatures.SessionRequests, typeof(ClaimSessionRequest.Tool), [ClaimSessionRequest.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(MarkSessionRequest.Tool), [MarkSessionRequest.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(ListSessionRequests.Tool), [ListSessionRequests.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(ClaimDelivery.Tool), [ClaimDelivery.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(MarkDelivery.Tool), [MarkDelivery.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(ListDeliveries.Tool), [ListDeliveries.Tool.Name]),
    ];

    /// <summary>The dispatcher and delivery tool names, in <see cref="SessionRequests"/>' order.</summary>
    public static IReadOnlyList<string> SessionRequestToolNames { get; } = [.. SessionRequests.SelectMany(group => group.ToolNames)];

    /// <summary>
    /// <c>set_dispatch_paused</c>, the herdr mods' pause and resume of the queue (local ADR 0093
    /// §11), behind <c>session-requests</c> like the dispatcher tools. Its own group because its
    /// own scope: <c>herdr:mods</c>, which the Manager's grant does not hold.
    /// </summary>
    public static McpToolGroup QueueControl { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(SetDispatchPaused.Tool),
        [SetDispatchPaused.Tool.Name]);

    /// <summary>
    /// <c>get_agent_limits</c>, <c>set_kill_switch</c> and <c>resume_repository</c>, the herdr
    /// mods' read of Backlog's limits and the person's two acts on them (local ADR 0094 §18–§20),
    /// behind <c>session-requests</c> like the queue control beside them. Under <c>herdr:mods</c>:
    /// a dispatcher reads the limits in its <c>check_in</c> answer and sets none.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> AgentLimits { get; } =
    [
        new(SessionFeatures.SessionRequests, typeof(GetAgentLimits.Tool), [GetAgentLimits.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(SetKillSwitch.Tool), [SetKillSwitch.Tool.Name]),
        new(SessionFeatures.SessionRequests, typeof(ResumeRepository.Tool), [ResumeRepository.Tool.Name]),
    ];

    /// <summary>
    /// <c>check_in</c>, the loop sessions' two-way check-in (local ADR 0094 §12), behind
    /// <c>sessions</c>. Not on <see cref="SessionRequests"/>, whose key is off by default: the
    /// Brain tender checks in with no queue at all.
    /// </summary>
    public static McpToolGroup Loops { get; } = new(
        SessionFeatures.Sessions,
        typeof(CheckIn.Tool),
        [CheckIn.Tool.Name]);

    /// <summary>
    /// <c>record_digest</c> and <c>list_digest</c>, the project managers' digest (local ADR 0094 §16
    /// step 9), behind <c>sessions</c> like the check-in its loop card sits beside. Under
    /// <c>sessions:dispatch</c>, so the orchestrator's Manager grant reads the merge order its mend
    /// takes; a project manager's grant reaches both for its own repository alone.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Digest { get; } =
    [
        new(SessionFeatures.Sessions, typeof(RecordDigest.Tool), [RecordDigest.Tool.Name]),
        new(SessionFeatures.Sessions, typeof(ListDigest.Tool), [ListDigest.Tool.Name]),
    ];

    /// <summary>Registers each tool's handler, which its <c>Tool</c> takes; called from the module's
    /// registration inside its <c>AddHandlers</c>.</summary>
    internal static void AddToolHandlers(IServiceCollection handlers)
    {
        handlers.AddTransient<IQueryHandler<ListSessions.Query, SessionsPayload>, ListSessions.Handler>();
        handlers.AddTransient<ICommandHandler<OpenDashboard.Command, SurfaceOpenedPayload>, OpenDashboard.Handler>();
        handlers.AddTransient<ICommandHandler<StartRun.Command, RunStartedPayload>, StartRun.Handler>();
        handlers.AddTransient<ICommandHandler<RecordPrompt.Command>, RecordPrompt.Handler>();
        handlers.AddTransient<ICommandHandler<SetRunContext.Command>, SetRunContext.Handler>();
        handlers.AddTransient<ICommandHandler<UpdateStage.Command, StageUpdatedPayload>, UpdateStage.Handler>();
        handlers.AddTransient<ICommandHandler<FinishRun.Command>, FinishRun.Handler>();
        handlers.AddTransient<IQueryHandler<ListRuns.Query, RunsPayload>, ListRuns.Handler>();
        handlers.AddTransient<IQueryHandler<GetRun.Query, RunPayload?>, GetRun.Handler>();
        handlers.AddTransient<IQueryHandler<ListRunUsage.Query, UsagePayload>, ListRunUsage.Handler>();
        handlers.AddTransient<ICommandHandler<ReportScheduleRun.Command, ScheduleRunReportPayload>, ReportScheduleRun.Handler>();
        handlers.AddTransient<ICommandHandler<ClaimSessionRequest.Command, SessionRequestClaimPayload>, ClaimSessionRequest.Handler>();
        handlers.AddTransient<ICommandHandler<MarkSessionRequest.Command, SessionRequestMarkPayload>, MarkSessionRequest.Handler>();
        handlers.AddTransient<IQueryHandler<ListSessionRequests.Query, SessionRequestsPayload>, ListSessionRequests.Handler>();
        handlers.AddTransient<ICommandHandler<ClaimDelivery.Command, DeliveryClaimPayload>, ClaimDelivery.Handler>();
        handlers.AddTransient<ICommandHandler<MarkDelivery.Command, DeliveryMarkPayload>, MarkDelivery.Handler>();
        handlers.AddTransient<IQueryHandler<ListDeliveries.Query, DeliveriesPayload>, ListDeliveries.Handler>();
        handlers.AddTransient<ICommandHandler<SetDispatchPaused.Command, DispatchPausedPayload>, SetDispatchPaused.Handler>();
        handlers.AddTransient<IQueryHandler<GetAgentLimits.Query, AgentLimitsPayload>, GetAgentLimits.Handler>();
        handlers.AddTransient<ICommandHandler<SetKillSwitch.Command, AgentLimitsPayload>, SetKillSwitch.Handler>();
        handlers.AddTransient<ICommandHandler<ResumeRepository.Command, AgentLimitsPayload>, ResumeRepository.Handler>();
        handlers.AddTransient<ICommandHandler<CheckIn.Command, LoopCheckInPayload>, CheckIn.Handler>();
        handlers.AddTransient<ICommandHandler<RecordDigest.Command, DigestEntryPayload>, RecordDigest.Handler>();
        handlers.AddTransient<IQueryHandler<ListDigest.Query, DigestPayload>, ListDigest.Handler>();
    }

    private static McpToolGroup SurfaceGroup(Type tool, string name) => new(SessionFeatures.Sessions, tool, [name])
    {
        PreparesArguments = true,
    };

    /// <summary>Sessions' groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Sessions, .. Surface, Usage, Schedules, .. SessionRequests, QueueControl, .. AgentLimits, Loops, .. Digest],
        BuildScopes(),
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SessionRequestTools.ClaimSessionRequest] = SessionRequestsPolled,
            [SessionRequestTools.MarkSessionRequest] = SessionRequestsPolled,
            [SessionRequestTools.ClaimDelivery] = SessionRequestsPolled,
            [SessionRequestTools.MarkDelivery] = SessionRequestsPolled,
            [QueueControlTools.SetDispatchPaused] = SessionRequestsPolled,
            [AgentLimitTools.SetKillSwitch] = SessionRequestsPolled,
            [AgentLimitTools.ResumeRepository] = SessionRequestsPolled,

            [SurfaceTools.StartRun] = SessionsNotRefreshedYet,
            [SurfaceTools.RecordPrompt] = SessionsNotRefreshedYet,
            [SurfaceTools.SetRunContext] = SessionsNotRefreshedYet,
            [SurfaceTools.UpdateStage] = SessionsNotRefreshedYet,
            [SurfaceTools.FinishRun] = SessionsNotRefreshedYet,

            // The loop check-in and the schedule run report land in the Sessions pane's Loops
            // and Schedules sections, read with its list on request: the same separate change
            // covers them.
            [LoopTools.CheckIn] = SessionsNotRefreshedYet,
            [ScheduleTools.ReportScheduleRun] = SessionsNotRefreshedYet,
            [DigestTools.RecordDigest] = SessionsNotRefreshedYet,

            [SurfaceTools.OpenDashboard] = McpToolSet.NoDataNotice,
        });

    private static Dictionary<string, string> BuildScopes()
    {
        var scopes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The sessions inventory rides with the run tools: it reads what the delivery surface
        // reports into, behind the same flag.
        foreach (var tool in DeliverySurfaceOperations.All) scopes.Add(tool, McpScopes.RunsWrite);

        scopes.Add(UsageTools.ListRunUsage, McpScopes.RunsWrite);
        scopes.Add(SessionTools.ListSessions, McpScopes.RunsWrite);
        scopes.Add(ScheduleTools.ReportScheduleRun, McpScopes.RunsWrite);
        scopes.Add(LoopTools.CheckIn, McpScopes.RunsWrite);

        foreach (var tool in SessionRequestToolNames) scopes.Add(tool, McpScopes.SessionsDispatch);

        scopes.Add(QueueControlTools.SetDispatchPaused, McpScopes.HerdrMods);

        foreach (var tool in AgentLimits.SelectMany(group => group.ToolNames)) scopes.Add(tool, McpScopes.HerdrMods);

        foreach (var tool in Digest.SelectMany(group => group.ToolNames)) scopes.Add(tool, McpScopes.SessionsDispatch);

        return scopes;
    }
}
