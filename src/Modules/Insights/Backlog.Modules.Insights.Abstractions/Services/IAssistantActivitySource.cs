namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>One stretch, in Insights' words. Half-open.</summary>
public sealed record AssistantActivityInterval(DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// What one session was doing, reduced to what a utilisation figure is worked out from.
/// </summary>
/// <param name="Id">
/// The session's own identifier, matched against <see cref="AssistantSession.Id"/> so a
/// session with no parsable activity record is still counted.
/// </param>
/// <param name="MachineId">Matched against <see cref="InsightsScope.MachineId"/>.</param>
/// <param name="MachineName">Carried beside the id rather than looked up, for the
/// reason <see cref="AssistantSession.MachineName"/> gives.</param>
/// <param name="Assistant">Claude, Copilot — whatever the source calls the tool. A
/// string for the reason <see cref="AssistantSession.Assistant"/> is one: this module
/// does not own the list of assistants.</param>
/// <param name="Active">The session's activity runs: disjoint within it, overlapping
/// across sessions (Term: .devbook/domain/sessions/domain.md#activity-run).</param>
/// <param name="Waiting">The session's waits; empty for Copilot
/// (Term: .devbook/domain/sessions/domain.md#wait).</param>
public sealed record AssistantActivitySession(
    string Id,
    string MachineId,
    string MachineName,
    string Assistant,
    IReadOnlyList<AssistantActivityInterval> Active,
    IReadOnlyList<AssistantActivityInterval> Waiting);

/// <summary>Which allowance an assistant refused a request against.</summary>
public enum AssistantLimitKind
{
    FiveHour,
    SevenDay
}

/// <summary>
/// One allowance refusal, in Insights' words: when, which allowance, when it
/// resets, and which session on which machine.
/// </summary>
public sealed record AssistantLimitHit(
    DateTimeOffset At,
    AssistantLimitKind Kind,
    DateTimeOffset ResetsAt,
    string SessionId,
    string MachineId)
{
    /// <summary>What the refusal said about paid overage — <c>rejected</c>, say — or
    /// null where it did not say. Init properties from here down, so the positional
    /// shape the fixtures build stays as it is.</summary>
    public string? OverageStatus { get; init; }

    /// <summary>Why overage was not available, as the assistant spelled it —
    /// <c>org_spend_cap_reached</c> — or null.</summary>
    public string? OverageDisabledReason { get; init; }

    /// <summary>Whether the account was already spending overage when refused, or null
    /// where the refusal did not say.</summary>
    public bool? IsUsingOverage { get; init; }
}

/// <summary>
/// What one agent a session spawned was doing, reduced to what a concurrency figure is
/// worked out from.
/// </summary>
/// <param name="Id">The agent's own identifier, which tells two overlapping stretches
/// apart as two agents.</param>
/// <param name="SessionId">The session that spawned it, matched against
/// <see cref="AssistantSession.Id"/>; counts the sessions a peak spread across.</param>
/// <param name="MachineId">Matched against <see cref="InsightsScope.MachineId"/>.</param>
/// <param name="MachineName">Carried beside the id, for
/// <see cref="AssistantSession.MachineName"/>'s reason.</param>
/// <param name="Assistant">The tool, as a string for
/// <see cref="AssistantActivitySession.Assistant"/>'s reason; Claude in practice.</param>
/// <param name="Active">This agent's activity runs. They always overlap its parent
/// session's, so they are kept apart from the session's own.</param>
public sealed record AssistantActivitySubagent(
    string Id,
    string SessionId,
    string MachineId,
    string MachineName,
    string Assistant,
    IReadOnlyList<AssistantActivityInterval> Active);

/// <summary>
/// Everything one activity read produced.
/// </summary>
/// <param name="Sessions">One entry per session with a parsable record; a session that
/// left none is absent, which the surface counts as unrecorded.</param>
/// <param name="Unreadable">The sources that could not be read, by name.</param>
/// <param name="Since">The horizon the source was asked for, so a surface reporting a
/// floor knows where the floor is.</param>
/// <param name="IdleAfter">The gap that ends a run, so the sentence on screen names
/// the source's number rather than a second copy of it.</param>
public sealed record AssistantActivityReport(
    IReadOnlyList<AssistantActivitySession> Sessions,
    IReadOnlyList<string> Unreadable,
    DateTimeOffset Since,
    TimeSpan IdleAfter)
{
    /// <summary>
    /// One entry per agent a session spawned with a parsable record; empty when none did.
    /// Kept apart from <see cref="Sessions"/>: nothing that measures the sessions may see
    /// these. An init property because the fixtures construct this positionally.
    /// </summary>
    public IReadOnlyList<AssistantActivitySubagent> Subagents { get; init; } = [];

    /// <summary>
    /// Every moment inside the horizon an assistant refused a request against an
    /// allowance, oldest first — Claude's alone, because Copilot records none. The
    /// weekly kind's reset instant is what the sessions part cuts its weeks with when
    /// the person has not said otherwise; the five-hour kind is marked on the grids.
    /// An init property on <see cref="Subagents"/>' precedent.
    /// </summary>
    public IReadOnlyList<AssistantLimitHit> Limits { get; init; } = [];

    public static AssistantActivityReport Empty { get; } =
        new([], [], DateTimeOffset.MinValue, TimeSpan.Zero);
}

/// <summary>
/// PORT — when the assistants on this installation were actually producing.
/// <para>
/// A port of its own, apart from <see cref="IAssistantSessionSource"/>, because its cost
/// grows with the horizon it is asked for. Availability is
/// <see cref="IAssistantSessionSource.GetAvailabilityAsync"/>'s: the folders are the same.
/// </para>
/// <para>
/// Nothing in this contract names a Sessions type; the adapter that answers it may.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
public interface IAssistantActivitySource
{
    /// <summary>Everything since <paramref name="since"/>. Intervals are clipped to it
    /// rather than dropped, so a session that began before the horizon reports the part
    /// of itself inside it.</summary>
    Task<AssistantActivityReport> GetActivityAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default);
}
