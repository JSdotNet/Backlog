using System.Globalization;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>Which loop a loop session runs (local ADR 0094 §12).</summary>
public enum LoopKind
{
    /// <summary>The Manager of local ADR 0094 §4: <c>dispatch-sessions</c> under <c>/loop</c>.</summary>
    Dispatcher,

    /// <summary>The Brain tender: <c>tend-brain</c> under <c>/loop</c>. It has no queue.</summary>
    BrainTender,

    /// <summary>One repository's project manager (local ADR 0094 §16): <c>project-manager</c>
    /// under <c>/loop</c>, checking in with its repository. It starts nothing, so it has no
    /// queue and never holds.</summary>
    ProjectManager
}

/// <summary>What a loop says it is doing when it checks in.</summary>
public enum LoopActivity
{
    /// <summary>Waiting for work.</summary>
    Listening,

    /// <summary>Work waits, and the loop is holding it back.</summary>
    Holding,

    /// <summary>Doing a tick's work.</summary>
    Working
}

/// <summary>How a loop session is doing, as Backlog reads it (the Loop State of
/// <c>.devbook/domain/sessions/domain.md#loop-state</c>). A reading, never stored.</summary>
public enum LoopState
{
    /// <summary>It checks in.</summary>
    Listening,

    /// <summary>It checks in, work waits, and it is holding it back.</summary>
    Holding,

    /// <summary>Its process is alive, and nothing checked in past its heartbeat plus 10 minutes.</summary>
    Stalled,

    /// <summary>It has no process, or its session is archived.</summary>
    NotRunning
}

/// <summary>What the person last asked of a loop. The loop obeys it; Backlog never stops
/// a session itself.</summary>
public enum LoopCommand
{
    /// <summary>Nothing asked: the default.</summary>
    None,

    /// <summary>Do no work, and keep checking in.</summary>
    Pause,

    /// <summary>Carry on.</summary>
    Resume,

    /// <summary>End the loop.</summary>
    Stop
}

/// <summary>Whether a loop session's process is alive, as the Liveness Assessment reads
/// its session.</summary>
public enum LoopProcess
{
    /// <summary>The session list holds no session with the loop's id.</summary>
    Unknown,

    /// <summary>The session reads Running, Waiting or Stalled.</summary>
    Alive,

    /// <summary>The session reads Finished: no process.</summary>
    Gone,

    /// <summary>The Claude desktop app archived the session.</summary>
    Archived
}

/// <summary>The work a loop says it holds when it checks in.</summary>
/// <param name="Requests">Session requests it claimed and has not marked yet.</param>
/// <param name="Deliveries">Answer deliveries it claimed and has not marked yet.</param>
/// <param name="Sessions">Sessions it started that are still working.</param>
/// <param name="Notes">Brain notes it has in hand this tick.</param>
public sealed record LoopHeldWork(int Requests, int Deliveries, int Sessions, int Notes)
{
    public static LoopHeldWork None { get; } = new(0, 0, 0, 0);
}

/// <summary>One check-in: the Loop Check-in of
/// <c>.devbook/domain/sessions/domain.md#loop-check-in</c>.</summary>
/// <param name="SessionId">The loop session's own id, the one its transcript is named after.</param>
/// <param name="Kind">Which loop it runs.</param>
/// <param name="Activity">What it says it is doing.</param>
/// <param name="HeartbeatMinutes">How often it says it checks in, in minutes.</param>
/// <param name="Held">The work it says it holds.</param>
/// <param name="At">When the check-in arrived, or the dispatch wait that last moved it.</param>
public sealed record LoopCheckIn(
    string SessionId,
    LoopKind Kind,
    LoopActivity Activity,
    int HeartbeatMinutes,
    LoopHeldWork Held,
    DateTimeOffset At)
{
    /// <summary>The limits the loop sent, each one it left out at its default (local ADR
    /// 0094 §12 and §13).</summary>
    public CapacityLimits Limits { get; init; } = CapacityLimits.Default;

    /// <summary>The room the app measured at this check-in, against <see cref="Limits"/>
    /// (local ADR 0094 §13); null for the Brain tender, which has no queue, and where the host
    /// measures none.</summary>
    public CapacityReading? Reading { get; init; }

    /// <summary>The session requests reading Requested when the check-in arrived: the work
    /// a reached limit holds back. Null when unknown — no queue composed, or it could not
    /// be read — and then the loop's own word decides Holding.</summary>
    public int? WorkWaiting { get; init; }

    /// <summary>The repository a project manager checks in for, as <c>owner/name</c> (local
    /// ADR 0094 §16); null for the dispatcher and the Brain tender, which serve every one.</summary>
    public string? Repository { get; init; }

    /// <summary>The Claude folder of the account a dispatcher says it starts its sessions on
    /// (local ADR 0094 §13); null when it named none, and for the other kinds.</summary>
    public string? AccountFolder { get; init; }

    /// <summary>Whether a project manager answers its sessions' questions; true when its check-in
    /// left it out, and for the other kinds, which cannot say it.</summary>
    /// <remarks>Rule: local ADR 0094 §17</remarks>
    public bool AnswersQuestions { get; init; } = true;

    /// <summary>Whether a project manager decides its runs' Personal Validation gates; true when
    /// its check-in left it out, and for the other kinds, which cannot say it.</summary>
    /// <remarks>Rule: local ADR 0094 §17</remarks>
    public bool DecidesGates { get; init; } = true;

    /// <summary>Whether this check-in leaves <paramref name="duty"/> with the project manager.</summary>
    public bool Takes(ProjectManagerDuty duty) => duty switch
    {
        ProjectManagerDuty.Questions => AnswersQuestions,
        ProjectManagerDuty.Gates => DecidesGates,
        _ => throw new ArgumentOutOfRangeException(nameof(duty), duty, "No such duty.")
    };

    /// <summary>When the full check-in that said all of this arrived, once a dispatch wait has
    /// moved <see cref="At"/> past it; null while <see cref="At"/> is that time. What the
    /// check-in said about holding stands only until its heartbeat from here (local ADR 0094 §12).</summary>
    public DateTimeOffset? ReportedAt { get; init; }
}

/// <summary>
/// One loop session in the Loop Register: its latest check-in and the command the person
/// last set on it. Kept per session id, in the app's local database.
/// </summary>
/// <param name="CheckIn">The latest check-in.</param>
/// <param name="Command">The command the person last set; <see cref="LoopCommand.None"/> until they set one.</param>
/// <param name="CommandSetAt">When they set it; null while <see cref="Command"/> is None.</param>
public sealed record LoopSession(LoopCheckIn CheckIn, LoopCommand Command, DateTimeOffset? CommandSetAt)
{
    public string SessionId => CheckIn.SessionId;
}

/// <summary>A loop session as the UI reads it: the register's record, its state now, and
/// whether its process is alive.</summary>
public sealed record LoopSessionReading(LoopSession Loop, LoopState State, LoopProcess Process);

/// <summary>
/// The Loop State's thresholds and reading (local ADR 0094 §12), as pure functions of the
/// latest check-in, the session's process and the clock.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#loop-state</remarks>
public static class LoopSessions
{
    /// <summary>How far past its own heartbeat a loop may go quiet before it reads Stalled.</summary>
    public static readonly TimeSpan StalledGrace = TimeSpan.FromMinutes(10);

    /// <summary>The longest heartbeat a check-in may state: a day.</summary>
    public const int MaxHeartbeatMinutes = 24 * 60;

    /// <summary>The title a loop gives its own session on its first turn
    /// (<c>plugins/backlog-tools/resources/standing-session.md</c>): its icon and its
    /// name in capitals.</summary>
    public static string Title(LoopKind kind) => kind switch
    {
        LoopKind.Dispatcher => "📡 SESSION DISPATCHER",
        LoopKind.BrainTender => "🧠 BRAIN TENDER",
        LoopKind.ProjectManager => "📋 PROJECT MANAGER",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A loop kind with no title.")
    };

    /// <summary>The <c>/loop</c> command a person starts the loop with.</summary>
    public static string LoopCommandLine(LoopKind kind) => kind switch
    {
        LoopKind.Dispatcher => "/loop /backlog-desktop:dispatch-sessions",
        LoopKind.BrainTender => "/loop /backlog-tools:tend-brain",
        LoopKind.ProjectManager => "/loop /backlog-herdr:project-manager",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A loop kind with no command.")
    };

    /// <summary>The loop a session title names, or null for any other title. The whole
    /// title, as the loop writes it; its name alone, without the icon, reads the same, so
    /// a host that drops the emoji still files the session as a loop.</summary>
    public static LoopKind? KindOfTitle(string? title)
    {
        var text = title?.Trim();

        if (string.IsNullOrEmpty(text)) return null;

        foreach (var kind in Enum.GetValues<LoopKind>())
        {
            var whole = Title(kind);

            if (string.Equals(text, whole, StringComparison.Ordinal)
                || string.Equals(text, whole[(whole.IndexOf(' ', StringComparison.Ordinal) + 1)..], StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>When a loop that checked in as <paramref name="checkIn"/> reads Stalled,
    /// if its process is still alive and it checks in no more.</summary>
    public static DateTimeOffset StalledAfter(LoopCheckIn checkIn)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        return checkIn.At + TimeSpan.FromMinutes(checkIn.HeartbeatMinutes) + StalledGrace;
    }

    /// <summary>The state a loop session reads as at <paramref name="now"/>.</summary>
    /// <remarks>A session the list does not hold (<see cref="LoopProcess.Unknown"/>) cannot be
    /// read as having no process, so it reads by its check-ins alone: Stalled once they stop.</remarks>
    public static LoopState StateAt(LoopCheckIn checkIn, LoopProcess process, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        if (process is LoopProcess.Archived or LoopProcess.Gone) return LoopState.NotRunning;

        if (now > StalledAfter(checkIn)) return LoopState.Stalled;

        return Holds(checkIn, now) ? LoopState.Holding : LoopState.Listening;
    }

    /// <summary>
    /// Whether a checked-in loop is holding work back at <paramref name="now"/> (local ADR
    /// 0094 §12 and §13). Nothing holds past the last full check-in's own heartbeat, since a
    /// dispatch wait says nothing new. Where the app's reading cannot decide, the loop's own
    /// <see cref="LoopActivity.Holding"/> does; only a dispatcher holds.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-backlogs-own-reading-decides-whether-a-loop-holds</remarks>
    private static bool Holds(LoopCheckIn checkIn, DateTimeOffset now)
    {
        if (checkIn.Kind != LoopKind.Dispatcher) return false;

        if (now > (checkIn.ReportedAt ?? checkIn.At) + TimeSpan.FromMinutes(checkIn.HeartbeatMinutes)) return false;

        if (checkIn.Reading is { } reading && Decides(reading))
        {
            if (reading.HasRoom) return false;
            if (checkIn.WorkWaiting is { } waiting) return waiting > 0;
        }

        return checkIn.Activity == LoopActivity.Holding;
    }

    /// <summary>Whether a reading is conclusive: a limit reached, or no figure unavailable.</summary>
    private static bool Decides(CapacityReading reading) =>
        !reading.HasRoom
        || reading is { WorkingSessions: not null, PlanUsagePercent: not null, CpuPercent: not null, FreeMemoryGb: not null };

    /// <summary>How a session's state and archived flag read as a loop's process.</summary>
    public static LoopProcess ProcessOf(AgentSession? session)
    {
        if (session is null) return LoopProcess.Unknown;
        if (session.Archived is true) return LoopProcess.Archived;

        return session.State == AgentSessionState.Finished ? LoopProcess.Gone : LoopProcess.Alive;
    }

    /// <summary>Why a check-in with these parts is refused — no session id, a heartbeat
    /// outside one minute to a day, a negative count — or null when it is not.</summary>
    public static string? Refusal(string? sessionId, int heartbeatMinutes, LoopHeldWork held)
    {
        ArgumentNullException.ThrowIfNull(held);

        if (string.IsNullOrWhiteSpace(sessionId)) return "sessionId is required.";

        if (heartbeatMinutes is < 1 or > MaxHeartbeatMinutes)
        {
            return $"heartbeatMinutes must be between 1 and {MaxHeartbeatMinutes}, not {heartbeatMinutes}.";
        }

        return held.Requests < 0 || held.Deliveries < 0 || held.Sessions < 0 || held.Notes < 0
            ? "A held count cannot be negative."
            : null;
    }

    /// <summary>Why a check-in's limits are refused (local ADR 0094 §13) — fewer than one
    /// session, a usage or CPU share not above 0 and at most 100 percent, negative free
    /// memory — or null when they are not. Each is named as <c>check_in</c> takes it.</summary>
    public static string? Refusal(CapacityLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        if (limits.Sessions < 1) return $"maxSessions must be at least 1, not {limits.Sessions.ToString(CultureInfo.InvariantCulture)}.";

        if (limits.UsagePercent is not (> 0 and <= 100))
        {
            return $"maxUsagePercent must be above 0 and at most 100, not {limits.UsagePercent.ToString(CultureInfo.InvariantCulture)}.";
        }

        if (limits.CpuPercent is not (> 0 and <= 100))
        {
            return $"maxCpuPercent must be above 0 and at most 100, not {limits.CpuPercent.ToString(CultureInfo.InvariantCulture)}.";
        }

        return limits.MinFreeGb is >= 0
            ? null
            : $"minFreeMemoryGb cannot be negative, not {limits.MinFreeGb.ToString(CultureInfo.InvariantCulture)}.";
    }

    /// <summary>Why a check-in of <paramref name="kind"/> naming <paramref name="repository"/>
    /// is refused, or null when it is not: a project manager checks in for one repository, in
    /// <c>owner/name</c> form (local ADR 0094 §16); the dispatcher and the Brain tender name none.</summary>
    public static string? RepositoryRefusal(LoopKind kind, string? repository)
    {
        var named = repository?.Trim();

        if (kind != LoopKind.ProjectManager)
        {
            return string.IsNullOrEmpty(named) ? null : "Only a project manager checks in with a repository.";
        }

        if (string.IsNullOrEmpty(named)) return "A project manager checks in with its repository, in owner/name form.";

        var slash = named.IndexOf('/', StringComparison.Ordinal);

        return slash > 0 && slash < named.Length - 1 && named.IndexOf('/', slash + 1) < 0 && !named.Any(char.IsWhiteSpace)
            ? null
            : $"repository must be in owner/name form, not '{named}'.";
    }

    /// <summary>Why a check-in of <paramref name="kind"/> that says whether it answers questions
    /// or decides gates is refused, or null when it is not. Null says nothing, which every kind may.</summary>
    /// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-only-a-project-manager-says-which-work-it-takes</remarks>
    public static string? DutyRefusal(LoopKind kind, bool? answersQuestions, bool? decidesGates) =>
        kind == LoopKind.ProjectManager || (answersQuestions is null && decidesGates is null)
            ? null
            : "Only a project manager says whether it answers questions or decides gates.";

    /// <summary>A check-in as it arrives, its session id trimmed.</summary>
    /// <exception cref="ArgumentException">When <see cref="Refusal"/> refuses it.</exception>
    public static LoopCheckIn CheckIn(
        string sessionId,
        LoopKind kind,
        LoopActivity activity,
        int heartbeatMinutes,
        LoopHeldWork held,
        DateTimeOffset at)
    {
        if (Refusal(sessionId, heartbeatMinutes, held) is { } refusal) throw new ArgumentException(refusal);

        return new LoopCheckIn(sessionId.Trim(), kind, activity, heartbeatMinutes, held, at);
    }

    /// <summary><paramref name="checkIn"/> recorded over <paramref name="earlier"/>: the new
    /// check-in, the person's command kept.</summary>
    public static LoopSession Record(LoopSession? earlier, LoopCheckIn checkIn)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        return earlier is null
            ? new LoopSession(checkIn, LoopCommand.None, CommandSetAt: null)
            : earlier with { CheckIn = checkIn };
    }

    /// <summary>A dispatch wait at <paramref name="at"/> recorded over <paramref name="loop"/>
    /// (local ADR 0094 §12): a check-in with only the session and the time, so only the
    /// check-in time moves — and never backwards, so a wait that arrives late changes nothing.
    /// The last full check-in's own time is kept in <see cref="LoopCheckIn.ReportedAt"/>.</summary>
    public static LoopSession RecordWait(LoopSession loop, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(loop);

        var checkIn = loop.CheckIn;

        return at > checkIn.At
            ? loop with { CheckIn = checkIn with { At = at, ReportedAt = checkIn.ReportedAt ?? checkIn.At } }
            : loop;
    }

    /// <summary><paramref name="command"/> set on <paramref name="loop"/> at <paramref name="now"/>.
    /// Setting None clears what the person set.</summary>
    public static LoopSession Command(LoopSession loop, LoopCommand command, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(loop);

        return command == LoopCommand.None
            ? loop with { Command = LoopCommand.None, CommandSetAt = null }
            : loop with { Command = command, CommandSetAt = now };
    }
}

/// <summary>
/// PORT — this machine's Loop Register (local ADR 0094 §12): the latest check-in of every
/// loop session and the command the person last set on it. One row per session in the
/// app's local database; it does not replicate.
/// </summary>
public interface ILoopRegister
{
    /// <summary>Records <paramref name="checkIn"/> as its session's latest, keeping the
    /// command set on it, and answers the session as it now stands.</summary>
    Task<LoopSession> CheckInAsync(LoopCheckIn checkIn, CancellationToken cancellationToken = default);

    /// <summary>Records a dispatch wait at <paramref name="at"/> — the Manager's call to
    /// <c>GET /session-requests/wait</c>, which local ADR 0094 §12 counts as a check-in with
    /// only the session and the time — and answers the session as it now stands.</summary>
    /// <remarks>Only the check-in time moves, and never backwards (<see cref="LoopSessions.RecordWait"/>):
    /// what the last full check-in said, its own time, and the person's command are kept. Null, and nothing
    /// written, when <paramref name="sessionId"/> is blank or no loop session has it.</remarks>
    Task<LoopSession?> RecordWaitAsync(string sessionId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>The loop session with <paramref name="sessionId"/>, or null when it never checked in.</summary>
    Task<LoopSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>Every loop session that has checked in, most recent check-in first.</summary>
    Task<IReadOnlyList<LoopSession>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the person's <paramref name="command"/> on a loop session; the next
    /// check-in's answer carries it. Null when no loop session has that id.</summary>
    Task<LoopSession?> SetCommandAsync(string sessionId, LoopCommand command, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a screen reads the loop sessions through, and how it sets a command on one: the
/// register's records read against the session list's liveness and the clock.
/// </summary>
/// <param name="register">This machine's Loop Register.</param>
/// <param name="sessions">The session list, read for each loop's process; null where the
/// host composed none, and then every loop reads by its check-ins alone.</param>
/// <param name="clock">What "now" is; the system clock when null.</param>
public sealed class LoopSessionMonitor(ILoopRegister register, IAgentSessionSource? sessions = null, TimeProvider? clock = null)
{
    private readonly ILoopRegister _register = register ?? throw new ArgumentNullException(nameof(register));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>Every loop session that has checked in, with its state now.</summary>
    public async Task<IReadOnlyList<LoopSessionReading>> ReadAsync(CancellationToken cancellationToken = default)
    {
        var loops = await _register.ListAsync(cancellationToken).ConfigureAwait(false);

        if (loops.Count == 0) return [];

        var listed = sessions is null
            ? []
            : (await sessions.GetSessionsAsync(cancellationToken).ConfigureAwait(false)).Sessions;
        var byId = new Dictionary<string, AgentSession>(StringComparer.Ordinal);

        foreach (var session in listed) byId.TryAdd(session.Id, session);

        var now = _clock.GetUtcNow();

        return
        [
            .. loops.Select(loop =>
            {
                var process = LoopSessions.ProcessOf(byId.GetValueOrDefault(loop.SessionId));

                return new LoopSessionReading(loop, LoopSessions.StateAt(loop.CheckIn, process, now), process);
            })
        ];
    }

    /// <summary>Sets <paramref name="command"/> on the loop session with
    /// <paramref name="sessionId"/>; null when none has checked in with that id.</summary>
    public Task<LoopSession?> SetCommandAsync(string sessionId, LoopCommand command, CancellationToken cancellationToken = default) =>
        _register.SetCommandAsync(sessionId, command, cancellationToken);
}
