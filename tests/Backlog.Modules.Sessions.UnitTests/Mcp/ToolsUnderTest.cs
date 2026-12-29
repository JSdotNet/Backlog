using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

// The tools these tests call, each its use case's Tool over its Handler as the module composes
// them, grouped by the area the tests are about and built from the ports the tests hand in. The
// pipeline is left out: what it adds is the HostComposition tests' (local ADR 0085 §12).

/// <summary><c>list_sessions</c>.</summary>
internal sealed class SessionToolsUnderTest(IAgentSessionSource sessions, IRepositoryDirectory repositories)
{
    public global::Backlog.Modules.Sessions.ListSessions.Tool ListSessions => new(new global::Backlog.Modules.Sessions.ListSessions.Handler(sessions, repositories));
}

/// <summary>The delivery surface's eight tools.</summary>
internal sealed class SurfaceToolsUnderTest(IDeliverySurfaceLifecycle surface, IDeliveryRunSequencer? sequencer = null)
{
    public global::Backlog.Modules.Sessions.OpenDashboard.Tool OpenDashboard => new(new global::Backlog.Modules.Sessions.OpenDashboard.Handler(surface));

    public global::Backlog.Modules.Sessions.StartRun.Tool StartRun => new(new global::Backlog.Modules.Sessions.StartRun.Handler(surface, sequencer));

    public global::Backlog.Modules.Sessions.RecordPrompt.Tool RecordPrompt => new(new global::Backlog.Modules.Sessions.RecordPrompt.Handler(surface));

    public global::Backlog.Modules.Sessions.SetRunContext.Tool SetRunContext => new(new global::Backlog.Modules.Sessions.SetRunContext.Handler(surface));

    public global::Backlog.Modules.Sessions.UpdateStage.Tool UpdateStage => new(new global::Backlog.Modules.Sessions.UpdateStage.Handler(surface));

    public global::Backlog.Modules.Sessions.FinishRun.Tool FinishRun => new(new global::Backlog.Modules.Sessions.FinishRun.Handler(surface));

    public global::Backlog.Modules.Sessions.ListRuns.Tool ListRuns => new(new global::Backlog.Modules.Sessions.ListRuns.Handler(surface));

    public global::Backlog.Modules.Sessions.GetRun.Tool GetRun => new(new global::Backlog.Modules.Sessions.GetRun.Handler(surface));
}

/// <summary><c>list_run_usage</c>.</summary>
internal sealed class UsageToolsUnderTest(
    IDeliveryRunSource runs,
    IAgentSessionSource sessions,
    IClaudeApiRequestStore requests,
    TimeProvider? clock = null)
{
    public global::Backlog.Modules.Sessions.ListRunUsage.Tool ListRunUsage => new(new global::Backlog.Modules.Sessions.ListRunUsage.Handler(runs, sessions, requests, clock));
}

/// <summary><c>report_schedule_run</c>, in the zone a test pins.</summary>
internal sealed class ScheduleToolsUnderTest(
    IScheduleRegister register,
    IAgentSessionSource? sessions = null,
    TimeProvider? clock = null)
{
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    public global::Backlog.Modules.Sessions.ReportScheduleRun.Tool ReportScheduleRun => new(new global::Backlog.Modules.Sessions.ReportScheduleRun.Handler(register, sessions, clock) { Zone = Zone });
}

/// <summary>The dispatcher and answer delivery tools.</summary>
internal sealed class SessionRequestToolsUnderTest(
    ISessionRequestStore requests,
    TimeProvider? clock = null,
    IWaitingQuestionStore? questions = null,
    IAgentSessionSource? sessions = null,
    IAgentLimitsReader? limits = null)
{
    public global::Backlog.Modules.Sessions.ClaimSessionRequest.Tool ClaimSessionRequest => new(new global::Backlog.Modules.Sessions.ClaimSessionRequest.Handler(requests, clock, limits));

    public global::Backlog.Modules.Sessions.MarkSessionRequest.Tool MarkSessionRequest => new(new global::Backlog.Modules.Sessions.MarkSessionRequest.Handler(requests, clock, sessions));

    public global::Backlog.Modules.Sessions.ListSessionRequests.Tool ListSessionRequests => new(new global::Backlog.Modules.Sessions.ListSessionRequests.Handler(requests, clock, limits));

    public global::Backlog.Modules.Sessions.ClaimDelivery.Tool ClaimDelivery => new(new global::Backlog.Modules.Sessions.ClaimDelivery.Handler(clock, questions, sessions, limits));

    public global::Backlog.Modules.Sessions.MarkDelivery.Tool MarkDelivery => new(new global::Backlog.Modules.Sessions.MarkDelivery.Handler(clock, questions, sessions));

    public global::Backlog.Modules.Sessions.ListDeliveries.Tool ListDeliveries => new(new global::Backlog.Modules.Sessions.ListDeliveries.Handler(clock, questions, sessions));
}

/// <summary><c>set_dispatch_paused</c>.</summary>
internal sealed class QueueControlToolsUnderTest(ISessionRequestStore queue)
{
    public global::Backlog.Modules.Sessions.SetDispatchPaused.Tool SetDispatchPaused => new(new global::Backlog.Modules.Sessions.SetDispatchPaused.Handler(queue));
}

/// <summary>The limits on the orchestrating agents.</summary>
internal sealed class AgentLimitToolsUnderTest(IAgentLimitStore store, IAgentLimitsReader reader)
{
    public global::Backlog.Modules.Sessions.GetAgentLimits.Tool GetAgentLimits => new(new global::Backlog.Modules.Sessions.GetAgentLimits.Handler(reader));

    public global::Backlog.Modules.Sessions.SetKillSwitch.Tool SetKillSwitch => new(new global::Backlog.Modules.Sessions.SetKillSwitch.Handler(store, reader));

    public global::Backlog.Modules.Sessions.ResumeRepository.Tool ResumeRepository => new(new global::Backlog.Modules.Sessions.ResumeRepository.Handler(store, reader));
}

/// <summary><c>check_in</c>.</summary>
internal sealed class LoopToolsUnderTest(
    ILoopRegister register,
    TimeProvider? clock = null,
    ISessionRequestStore? requests = null,
    IWaitingQuestionStore? questions = null,
    ICapacityReader? capacity = null,
    IAgentLimitsReader? limits = null,
    IEnumerable<IProjectManagerHolds>? holds = null)
{
    public global::Backlog.Modules.Sessions.CheckIn.Tool CheckIn => new(new global::Backlog.Modules.Sessions.CheckIn.Handler(register, clock, requests, questions, capacity, limits, holds));
}

/// <summary>The project managers' digest, in the zone a test pins.</summary>
internal sealed class DigestToolsUnderTest(IProjectManagerDigest? digest = null, TimeProvider? clock = null)
{
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    public global::Backlog.Modules.Sessions.RecordDigest.Tool RecordDigest => new(new global::Backlog.Modules.Sessions.RecordDigest.Handler(digest, clock));

    public global::Backlog.Modules.Sessions.ListDigest.Tool ListDigest => new(new global::Backlog.Modules.Sessions.ListDigest.Handler(digest, clock) { Zone = Zone });
}
