
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The name <see cref="CheckIn"/> publishes, and how the wire's kind and state words read.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#loop-check-in</remarks>
public static class LoopTools
{
    internal const string CheckIn = global::Backlog.Modules.Sessions.CheckIn.Tool.Name;

    internal static LoopKind KindOf(string? kind) =>
        (kind ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "dispatcher" => LoopKind.Dispatcher,
            "brain-tender" => LoopKind.BrainTender,
            "project-manager" => LoopKind.ProjectManager,
            _ => throw McpFailure.From(Error.Validation(
                "loop.kind",
                $"kind must be 'dispatcher', 'brain-tender' or 'project-manager', not '{kind}'."))
        };

    internal static LoopActivity ActivityOf(string? state) =>
        (state ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "listening" => LoopActivity.Listening,
            "holding" => LoopActivity.Holding,
            "working" => LoopActivity.Working,
            _ => throw McpFailure.From(Error.Validation(
                "loop.state",
                $"state must be 'listening', 'holding' or 'working', not '{state}'."))
        };
}

/// <summary>What <c>check_in</c> answered.</summary>
/// <param name="SessionId">The loop session, as it checked in.</param>
/// <param name="Kind"><c>dispatcher</c>, <c>brain-tender</c> or <c>project-manager</c>.</param>
/// <param name="Command"><c>pause</c>, <c>resume</c> or <c>stop</c> — what the person last
/// set on this loop — or null when they set none.</param>
/// <param name="CommandSetAt">When they set it, or null.</param>
/// <param name="CheckedInAt">When this check-in was recorded.</param>
/// <param name="StalledAfter">When the loop reads Stalled if it checks in no more: this
/// check-in plus its heartbeat plus 10 minutes.</param>
/// <param name="Waiting">The work waiting for a dispatcher; null for the Brain tender, which
/// has no queue.</param>
/// <param name="Capacity">The room the app measured for a dispatcher against its limits
/// (local ADR 0094 §13); null for the Brain tender and where the host measures none.</param>
/// <param name="Limits">Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20), for
/// a dispatcher and a project manager; null for the Brain tender and where the host reads
/// none.</param>
/// <param name="Repository">The repository a project manager checked in for; null for the other kinds.</param>
public sealed record LoopCheckInPayload(
    string SessionId,
    string Kind,
    string? Command,
    DateTimeOffset? CommandSetAt,
    DateTimeOffset CheckedInAt,
    DateTimeOffset StalledAfter,
    LoopWaitingPayload? Waiting,
    LoopCapacityPayload? Capacity = null,
    AgentLimitsPayload? Limits = null,
    string? Repository = null)
{
    /// <summary>The command the kill switch answers: the orchestrating agent stops.</summary>
    public const string KillSwitchCommand = "stop";

    /// <summary>
    /// While the kill switch is on, a dispatcher's check-in is answered with the command
    /// <see cref="KillSwitchCommand"/> and when the switch was set, whatever the person set on
    /// the loop itself (<c>.devbook/domain/sessions/domain.invariants.md#agent-limits</c>, local
    /// ADR 0079). The effect is the answer turning to stop, in <see cref="From"/>; only a
    /// dispatcher's check-in carries the limits it reads.
    /// </summary>
    public static readonly Effect TheKillSwitchAnswersStop =
        Rule.Effect("sessions.agent-limits.the-kill-switch-answers-stop");

    /// <summary>The answer for <paramref name="loop"/> as it now stands: its capacity is the
    /// reading kept with its latest check-in. While <paramref name="limits"/> has the kill
    /// switch on, the command is <c>stop</c> whatever the person set on the loop itself
    /// (local ADR 0094 §20).</summary>
    public static LoopCheckInPayload From(LoopSession loop, LoopWaitingPayload? waiting, AgentLimitsPayload? limits = null)
    {
        ArgumentNullException.ThrowIfNull(loop);

        var stopped = TheKillSwitchAnswersStop.Apply(false, limits, static (_, read) => read is { KillSwitch: true });

        return new LoopCheckInPayload(
            loop.SessionId,
            WireName(loop.CheckIn.Kind),
            stopped ? KillSwitchCommand : loop.Command == LoopCommand.None ? null : SessionRequestPayload.WireName(loop.Command),
            stopped ? limits!.KillSwitchSetAt : loop.CommandSetAt,
            loop.CheckIn.At,
            LoopSessions.StalledAfter(loop.CheckIn),
            waiting,
            loop.CheckIn.Reading is { } reading ? LoopCapacityPayload.From(reading) : null,
            limits,
            loop.CheckIn.Repository);
    }

    /// <summary>A loop kind as the wire spells it.</summary>
    public static string WireName(LoopKind kind) => kind switch
    {
        LoopKind.Dispatcher => "dispatcher",
        LoopKind.BrainTender => "brain-tender",
        LoopKind.ProjectManager => "project-manager",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A loop kind with no wire name.")
    };
}

/// <summary>The work waiting for a dispatcher at its check-in.</summary>
/// <param name="SessionRequests">Session requests reading Requested, a lapsed claim included.</param>
/// <param name="Deliveries">Answer deliveries reading Pending, a lapsed claim included.</param>
public sealed record LoopWaitingPayload(int SessionRequests, int Deliveries);

/// <summary>A dispatcher's room at its check-in (local ADR 0094 §13,
/// <c>.devbook/domain/sessions/domain.md#capacity-reading</c>): four figures beside the
/// loop's limits. A null figure is one the app could not measure, and holds nothing back.</summary>
/// <param name="HasRoom">Whether no limit is reached.</param>
/// <param name="HeldBy">Every limit reached, in the order <c>sessions</c>, <c>usage</c>,
/// <c>cpu</c>, <c>memory</c>; empty when there is room.</param>
/// <param name="WorkingSessions">The dispatched sessions Running or Stalled.</param>
/// <param name="PlanUsagePercent">The week's estimated share of the weekly limit, in percent.</param>
/// <param name="CpuPercent">CPU busy, in percent.</param>
/// <param name="FreeMemoryGb">Free memory, in GB.</param>
/// <param name="Limits">The limits the figures were held against.</param>
public sealed record LoopCapacityPayload(
    bool HasRoom,
    IReadOnlyList<string> HeldBy,
    int? WorkingSessions,
    double? PlanUsagePercent,
    double? CpuPercent,
    double? FreeMemoryGb,
    LoopLimitsPayload Limits)
{
    /// <summary>The payload for <paramref name="reading"/>.</summary>
    public static LoopCapacityPayload From(CapacityReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        return new LoopCapacityPayload(
            reading.HasRoom,
            [.. reading.HeldBy().Select(WireName)],
            reading.WorkingSessions,
            reading.PlanUsagePercent,
            reading.CpuPercent,
            reading.FreeMemoryGb,
            new LoopLimitsPayload(reading.Limits.Sessions, reading.Limits.UsagePercent, reading.Limits.CpuPercent, reading.Limits.MinFreeGb));
    }

    /// <summary>A capacity limit as the wire spells it.</summary>
    public static string WireName(CapacityLimit limit) => limit switch
    {
        CapacityLimit.Sessions => "sessions",
        CapacityLimit.Usage => "usage",
        CapacityLimit.Cpu => "cpu",
        CapacityLimit.Memory => "memory",
        _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "A capacity limit with no wire name.")
    };
}

/// <summary>The limits a dispatcher starts no more sessions at (local ADR 0094 §13).</summary>
/// <param name="Sessions">Dispatched sessions working at once.</param>
/// <param name="UsagePercent">Plan usage, in percent of the weekly limit.</param>
/// <param name="CpuPercent">CPU busy, in percent.</param>
/// <param name="MinFreeGb">Free memory the machine keeps, in GB.</param>
public sealed record LoopLimitsPayload(int Sessions, double UsagePercent, double CpuPercent, double MinFreeGb);
