using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Sessions.Adapters.Mcp;

/// <summary>
/// The Sessions MCP tool groups — the inventory, the delivery surface, run usage, schedules,
/// the session-request queue and the loop check-in — with the scope each tool requires and
/// the notice each write raises. Sessions' inbound surface, shipped from its adapters (local
/// ADR 0074 §2); the channel composes it into the catalog.
/// </summary>
public static class SessionsMcpTools
{
    /// <summary>The notice a session-request write names: none is raised, the Tasks pane
    /// polls (<see cref="Abstractions.SessionRequests.PolledNotice"/>, published once for every
    /// tool set that writes the queue).</summary>
    public const string SessionRequestsPolled = Abstractions.SessionRequests.PolledNotice;

    /// <summary>The notice a run write names: the Sessions pane reads its list on request and
    /// nothing polls (.devbook/domain/sessions/features.md#re-read-on-request). Making it live
    /// is a change of its own, which replaces these entries.</summary>
    public const string SessionsNotRefreshedYet =
        "Sessions pane: not refreshed yet - separate change (its list is read on request)";

    /// <summary>The sessions tool, behind <c>sessions</c>. Its own group because it is its own
    /// switchable area: a person who has turned the sessions inventory off has turned off the
    /// thing this tool reads.</summary>
    public static McpToolGroup Sessions { get; } = new(
        SessionFeatures.Sessions,
        typeof(SessionTools),
        [SessionTools.ListSessions]);

    /// <summary>
    /// The delivery surface — the operations of <c>delivery.surface.lifecycle@1</c> — behind
    /// <c>sessions</c>, the same key <see cref="Sessions"/> reads.
    /// <para>
    /// <b>The shared key is the decision.</b> Local ADR 0012 §7 asks for one feature check
    /// per group, each behind its own context's flag, and the delivery surface is the
    /// Sessions context: somebody switching the sessions inventory off means "Backlog is not
    /// where I watch my agents work", which is as true of a run reported into it as of a
    /// session read off the disk.
    /// </para>
    /// <para>
    /// The names come from <see cref="DeliverySurfaceOperations.All"/> rather than being
    /// listed again here: they are a wire contract with the engine, and one spelling of them
    /// keeps the catalog, the attributes and the contract from drifting apart. Its arguments
    /// are read against the tool's schema before the SDK binds them
    /// (<see cref="McpToolGroup.PreparesArguments"/>).
    /// </para>
    /// </summary>
    public static McpToolGroup Surface { get; } = new(
        SessionFeatures.Sessions,
        typeof(SurfaceTools),
        DeliverySurfaceOperations.All)
    {
        PreparesArguments = true,
    };

    /// <summary>
    /// <c>list_run_usage</c>, the measured token figures of every run in a window, behind
    /// <c>sessions</c>. A group of its own rather than a tool on <see cref="SurfaceTools"/>
    /// because <c>get_run</c> leaves these figures out on purpose (<see cref="RunPayload"/>),
    /// and a tool beside it on the surface would hand them to the flow driving the run — the
    /// reader that must not have them.
    /// </summary>
    public static McpToolGroup Usage { get; } = new(
        SessionFeatures.Sessions,
        typeof(UsageTools),
        [UsageTools.ListRunUsage]);

    /// <summary>
    /// <c>report_schedule_run</c>, a scheduled run's start, skip, finish or failure (local ADR
    /// 0051 §1), behind <c>sessions</c>: §6 puts the schedules in the Sessions area with no
    /// flag of their own.
    /// </summary>
    public static McpToolGroup Schedules { get; } = new(
        SessionFeatures.Sessions,
        typeof(ScheduleTools),
        [ScheduleTools.ReportScheduleRun]);

    /// <summary>
    /// The dispatcher tools of local ADR 0038 §4 — claim a session request, report what came
    /// of it, list the queue — and the answer delivery tools beside them (local ADR 0041),
    /// behind <c>session-requests</c>, the key that also gates the Start session action and
    /// the wait route (§5). Its own key rather than <c>sessions</c>: somebody who watches
    /// sessions has not thereby asked for sessions to be started.
    /// </summary>
    public static McpToolGroup SessionRequests { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(SessionRequestTools),
        [
            SessionRequestTools.ClaimSessionRequest,
            SessionRequestTools.MarkSessionRequest,
            SessionRequestTools.ListSessionRequests,
            SessionRequestTools.ClaimDelivery,
            SessionRequestTools.MarkDelivery,
            SessionRequestTools.ListDeliveries
        ]);

    /// <summary>
    /// <c>set_dispatch_paused</c>, the herdr mods' pause and resume of the queue (local ADR 0058
    /// §4), behind <c>session-requests</c> like the dispatcher tools. Its own group because its
    /// own scope: <c>herdr:mods</c>, which the Manager's grant does not hold.
    /// </summary>
    public static McpToolGroup QueueControl { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(QueueControlTools),
        [QueueControlTools.SetDispatchPaused]);

    /// <summary>
    /// <c>get_agent_limits</c>, <c>set_kill_switch</c> and <c>resume_repository</c>, the herdr
    /// mods' read of Backlog's limits and the person's two acts on them (local ADR 0080 §4–§6),
    /// behind <c>session-requests</c> like the queue control beside them. Under <c>herdr:mods</c>:
    /// a dispatcher reads the limits in its <c>check_in</c> answer and sets none.
    /// </summary>
    public static McpToolGroup AgentLimits { get; } = new(
        SessionFeatures.SessionRequests,
        typeof(AgentLimitTools),
        [AgentLimitTools.GetAgentLimits, AgentLimitTools.SetKillSwitch, AgentLimitTools.ResumeRepository]);

    /// <summary>
    /// <c>check_in</c>, the loop sessions' two-way check-in (local ADR 0051 §3), behind
    /// <c>sessions</c>. Not on <see cref="SessionRequests"/>, whose key is off by default: the
    /// Brain tender checks in with no queue at all.
    /// </summary>
    public static McpToolGroup Loops { get; } = new(
        SessionFeatures.Sessions,
        typeof(LoopTools),
        [LoopTools.CheckIn]);

    /// <summary>
    /// <c>record_digest</c> and <c>list_digest</c>, the project managers' digest (local ADR 0080 §2
    /// step 9), behind <c>sessions</c> like the check-in its loop card sits beside. Under
    /// <c>sessions:dispatch</c>, so the orchestrator's Manager grant reads the merge order its mend
    /// takes; a project manager's grant reaches both for its own repository alone.
    /// </summary>
    public static McpToolGroup Digest { get; } = new(
        SessionFeatures.Sessions,
        typeof(DigestTools),
        [DigestTools.RecordDigest, DigestTools.ListDigest]);

    /// <summary>Sessions' groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Sessions, Surface, Usage, Schedules, SessionRequests, QueueControl, AgentLimits, Loops, Digest],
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

        foreach (var tool in SessionRequests.ToolNames) scopes.Add(tool, McpScopes.SessionsDispatch);

        scopes.Add(QueueControlTools.SetDispatchPaused, McpScopes.HerdrMods);

        foreach (var tool in AgentLimits.ToolNames) scopes.Add(tool, McpScopes.HerdrMods);

        foreach (var tool in Digest.ToolNames) scopes.Add(tool, McpScopes.SessionsDispatch);

        return scopes;
    }
}
