using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions;

/// <summary>
/// Raises the schedule and loop alerts of local ADR 0051 §5 in the notification centre and
/// closes them when their cause clears. Every <see cref="Interval"/> it reads the schedules and
/// the loop sessions as <see cref="SessionAlerts"/> reads them, then:
/// <list type="bullet">
/// <item>publishes each alert that holds under an id derived from its key
/// (<see cref="IdFor(string, int)"/>), so the owner stores it once whatever number of readings hold
/// it — a later publish of a held id publishes nothing, the person's Acknowledge included — except
/// that one the Sessions area's switch-off closed is raised again under the next generation's id
/// once the area is back and its cause still holds;</item>
/// <item>closes every open <c>sessions</c> / <c>alert</c> notification whose key no reading holds
/// any more, with <see cref="SessionAlerts.ClosedReason"/> — or, for a Failed alert a later run
/// of its schedule recovered, the <see cref="SessionAlerts.Recoveries"/> reason naming that run.</item>
/// </list>
/// What is open is read back from the centre on every sweep, so a restart neither raises an alert
/// twice nor leaves one open whose cause cleared meanwhile.
/// <para>
/// A plain singleton the head resolves once at startup, as <see cref="QuestionRelayEscalation"/>
/// is. Nothing is raised while <paramref name="enabled"/> answers false — the <c>sessions</c> flag
/// off (§6) — and the alerts still open close, since they leave with the Sessions area. A sweep
/// that finds the previous one still running is skipped, one that fails is logged and never stops
/// the timer, and the one under way at <see cref="Dispose"/> is cancelled.
/// </para>
/// <para>
/// The session reading is dated back only as far as an alert can still change
/// (<see cref="SessionAlerts.Horizon"/>) — the latest check-in of each loop kind, each schedule's
/// latest run, and the runs not yet seen archived whose archiving raises or clears one — rather
/// than the inventory's newest hundred, so an archived loop still reads as having no process.
/// The one thing it keeps in memory is the runs it has seen archived: one leaves the window after
/// the sweep that saw it, and still reads archived. After a restart the first sweep reads back
/// as far as it must, once; the registers' rows are never pruned.
/// </para>
/// </summary>
/// <param name="schedules">The Schedule Register; null where the host composed none.</param>
/// <param name="loops">The Loop Register; null where the host composed none.</param>
/// <param name="sessions">The session list, read for archived runs and live loop processes.</param>
/// <param name="notifications">The port alerts are published and closed through, resolved per sweep.</param>
/// <param name="centre">The owner's centre, read for the alerts still open; resolved per sweep.</param>
/// <param name="enabled">Whether the Sessions area is on.</param>
/// <param name="requests">The session request queue, counted as work waiting for a dispatcher
/// while it is not paused.</param>
/// <param name="questions">The waiting questions, whose pending deliveries are work waiting for a dispatcher.</param>
/// <param name="clock">What "now" is; optional so a test can pin it.</param>
/// <param name="logger">Where a refused publish or close is logged.</param>
/// <param name="store">The owner's store, read whole for an alert id the centre no longer lists —
/// it lists the settled for a week only — so a switch-off's closing is found however long ago it
/// was; resolved per sweep, and null where the host composed none.</param>
public sealed partial class SessionAlertPublisher(
    IScheduleRegister? schedules,
    ILoopRegister? loops,
    IAgentSessionSource? sessions,
    Func<INotifications?> notifications,
    Func<INotificationCentre?> centre,
    Func<bool> enabled,
    ISessionRequestStore? requests = null,
    IWaitingQuestionStore? questions = null,
    TimeProvider? clock = null,
    ILogger<SessionAlertPublisher>? logger = null,
    Func<INotificationSnapshots?>? store = null) : IDisposable
{
    /// <summary>How often the causes are read: well under the shortest grace, Stalled's 10 minutes.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly Func<INotifications?> _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
    private readonly Func<INotificationCentre?> _centre = centre ?? throw new ArgumentNullException(nameof(centre));
    private readonly Func<bool> _enabled = enabled ?? throw new ArgumentNullException(nameof(enabled));
    private readonly Func<INotificationSnapshots?> _store = store ?? (() => null);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly HashSet<string> _archivedRuns = new(StringComparer.Ordinal);
    private ITimer? _timer;
    private Task _running = Task.CompletedTask;

    /// <summary>The zone the times in an alert's words are written in: this machine's. Settable by
    /// a test.</summary>
    internal TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    /// <summary>The sweep under way, or the last one — for a test to await.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate) return _running;
        }
    }

    /// <summary>Starts the timer; the first sweep runs one <see cref="Interval"/> from now. Safe to
    /// call twice.</summary>
    public SessionAlertPublisher Start()
    {
        lock (_gate)
        {
            _timer ??= _clock.CreateTimer(_ => Tick(), null, Interval, Interval);
        }

        return this;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }

        _stopping.Cancel();
        _stopping.Dispose();
    }

    /// <summary>Why an open alert closes when the Sessions area is turned off.</summary>
    public const string TurnedOffReason = "Sessions turned off";

    /// <summary>The notification id an alert is stored under: the same for the same key on every
    /// desktop and every start, so publishing it again publishes nothing.</summary>
    public static Guid IdFor(string key) => IdFor(key, 1);

    /// <summary>The id of the <paramref name="generation"/>th raising of the alert for
    /// <paramref name="key"/>: the first is <see cref="IdFor(string)"/>; a later one is raised only
    /// after turning the Sessions area off closed the one before while its cause still held.</summary>
    public static Guid IdFor(string key, int generation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfLessThan(generation, 1);

        var name = generation == 1 ? key : key + "\n#" + generation.ToString(CultureInfo.InvariantCulture);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("backlog.sessions.alert\n" + name));
        var bytes = hash.AsSpan(0, 16).ToArray();

        // A name-based (version 5 shaped) id, so it reads as a well-formed UUID.
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>The draft an alert is published with.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="sessionIdOf">The id the Sessions list knows a run's or a loop's session by,
    /// for the id a report named it by — the desktop app's <c>local_</c> id read back to its own;
    /// the id as named when null.</param>
    public static NotificationDraft Draft(SessionAlert alert, Func<string, string>? sessionIdOf = null)
    {
        ArgumentNullException.ThrowIfNull(alert);

        return new NotificationDraft(
            new NotificationSource(SessionNotificationSubjects.Context, alert.Key),
            Subject(alert.Key),
            NotificationKind.Alert,
            alert.IsCritical ? NotificationSeverity.Critical : NotificationSeverity.Warning,
            alert.Title,
            alert.Summary,
            alert.Body,
            Origin: NotificationOrigin.Fit(NotificationOrigins.Backlog, alert.Place),
            Id: IdFor(alert.Key),
            Actions: [.. alert.Actions.Select(action => Action(action, sessionIdOf))]);
    }

    /// <summary>The <c>backlog://window/sessions…</c> link an action opens.</summary>
    public static NotificationAction Action(SessionAlertAction action, Func<string, string>? sessionIdOf = null)
    {
        ArgumentNullException.ThrowIfNull(action);

        var query = new List<KeyValuePair<string, string>>();

        switch (action.Target)
        {
            case SessionAlertTarget.Schedules:
                query.Add(new(PageKey, SchedulesPage));
                if (action.ScheduleId is { Length: > 0 } schedule) query.Add(new(ScheduleKey, schedule));
                break;
            case SessionAlertTarget.Run or SessionAlertTarget.Sessions when action.SessionId is { Length: > 0 } session:
                query.Add(new(SessionKey, sessionIdOf?.Invoke(session) ?? session));
                break;
        }

        return new NotificationAction(action.Label, SurfaceLink.Protocol(SurfaceId, query));
    }

    /// <summary>The Sessions takeover's surface id, as <c>SessionsSurfaceRegistration</c> names
    /// it — its screen project, which this one may not reference.</summary>
    internal const string SurfaceId = "sessions";

    /// <summary>The query key naming the session the Sessions list opens on.</summary>
    internal const string SessionKey = "session";

    /// <summary>The query key naming the page inside the Sessions takeover.</summary>
    internal const string PageKey = "page";

    /// <summary>The Schedules page's value of <see cref="PageKey"/>.</summary>
    internal const string SchedulesPage = "schedules";

    /// <summary>The query key naming the schedule the Schedules page opens on.</summary>
    internal const string ScheduleKey = "schedule";

    /// <summary>One sweep: publish what holds, close what cleared. Answers how many it published
    /// and closed; what the timer runs, and what a test calls.</summary>
    public async Task<(int Published, int Closed)> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (_notifications() is not { } port || _centre() is not { } owner) return (0, 0);

        var enabled = _enabled();
        AlertReading reading = enabled
            ? await ReadAsync(cancellationToken).ConfigureAwait(false)
            : AlertReading.None;
        var (alerts, sessionIdOf, recoveries) = reading;
        var holding = alerts.Select(alert => alert.Key).ToHashSet(StringComparer.Ordinal);

        var closed = 0;
        var listed = await owner.ListAsync(cancellationToken).ConfigureAwait(false);
        var open = listed
            .Where(notification => notification.IsOpen && IsAlert(notification.Subject))
            .ToList();

        foreach (var stale in open.Where(notification => !holding.Contains(notification.Subject!.Id)))
        {
            var subject = stale.Subject!;
            var reason = !enabled ? TurnedOffReason
                : recoveries.TryGetValue(subject.Id, out var recovered) ? recovered
                : SessionAlerts.ClosedReason(subject.Id);
            var result = await port.CloseForSubjectAsync(subject, reason, cancellationToken).ConfigureAwait(false);

            closed += result switch
            {
                Ok<int>(var count) => count,
                Error error => NotClosed(error),
                Failure { Error: var error } => NotClosed(error),
            };

            int NotClosed(Error error)
            {
                AlertNotClosed(_logger, subject.Id, error.Message);
                return 0;
            }
        }

        // Open, acknowledged or closed, an alert the owner holds is not raised again. The one
        // exception is an alert the Sessions area's switch-off closed: its cause never cleared, so
        // with the area back it is raised again, under the next generation's id.
        var published = 0;
        var known = new Dictionary<Guid, NotificationView>();
        foreach (var notification in listed) known.TryAdd(notification.Id, notification);
        var store = _store();

        foreach (var alert in alerts)
        {
            var id = await IdToRaiseAsync(alert.Key, known, store, cancellationToken).ConfigureAwait(false);
            if (id is null) continue;

            var result = await port.PublishAsync(Draft(alert, sessionIdOf) with { Id = id.Value }, cancellationToken).ConfigureAwait(false);

            if (result is Error error) AlertNotRaised(_logger, alert.Key, error.Message);
            else if (result is Failure { Error: var firstError }) AlertNotRaised(_logger, alert.Key, firstError.Message);
            else published++;
        }

        return (published, closed);
    }

    /// <summary>One reading: the alerts that hold now, the id the Sessions list knows each
    /// session by, and why each Failed alert a later run recovered closes.</summary>
    internal sealed record AlertReading(
        IReadOnlyList<SessionAlert> Alerts,
        Func<string, string>? SessionIdOf,
        IReadOnlyDictionary<string, string> Recoveries)
    {
        public static AlertReading None { get; } = new([], null, new Dictionary<string, string>());
    }

    /// <summary>The alerts that hold now, the id the Sessions list knows each session by, and the
    /// recoveries that clear Failed alerts.</summary>
    internal async Task<AlertReading> ReadAsync(CancellationToken cancellationToken)
    {
        var scheduleRecords = schedules is null ? [] : await schedules.ListAsync(cancellationToken).ConfigureAwait(false);
        var loopRecords = loops is null ? [] : await loops.ListAsync(cancellationToken).ConfigureAwait(false);

        // Nothing has reported: no session reading, which is the costly part.
        if (scheduleRecords.Count == 0 && loopRecords.Count == 0) return AlertReading.None;

        var now = _clock.GetUtcNow();
        Func<string, bool> seenArchived;
        lock (_gate)
        {
            var seen = _archivedRuns.ToHashSet(StringComparer.Ordinal);
            seenArchived = seen.Contains;
        }

        var horizon = SessionAlerts.Horizon(scheduleRecords, loopRecords, seenArchived, now, Zone);
        var catalog = sessions is null
            ? null
            : await sessions.GetSessionsAsync(AgentSessionQuery.Since(horizon).TimestampsOnly(), cancellationToken).ConfigureAwait(false);

        // A session is found by its own id or the desktop app's, as a report may name either.
        var byId = new Dictionary<string, AgentSession>(StringComparer.Ordinal);
        foreach (var session in catalog?.Sessions ?? []) byId.TryAdd(session.Id, session);
        foreach (var session in catalog?.Sessions ?? [])
        {
            if (session.DesktopSessionId is { Length: > 0 } desktopId) byId.TryAdd(desktopId, session);
        }

        // A run seen archived stays archived though the window no longer reaches its session.
        var archivedNow = ScheduleReading.ArchivedIn(catalog);
        bool IsArchived(string id) => archivedNow(id) || seenArchived(id);

        Remember(scheduleRecords, archivedNow);

        var scheduleReadings = ScheduleReading.Read(scheduleRecords, IsArchived, now, Zone);
        var loopReadings = loopRecords
            .Select(loop =>
            {
                var process = LoopSessions.ProcessOf(byId.GetValueOrDefault(loop.SessionId));
                return new LoopSessionReading(loop, LoopSessions.StateAt(loop.CheckIn, process, now), process);
            })
            .ToList();

        var dispatcherWork = loopReadings.Any(loop => loop.Loop.CheckIn.Kind == LoopKind.Dispatcher && loop.State == LoopState.NotRunning)
            ? await WaitingAsync(now, cancellationToken).ConfigureAwait(false)
            : LoopWaitingWork.None;

        var alerts = SessionAlerts.Read(
            scheduleReadings,
            loopReadings,
            kind => kind == LoopKind.Dispatcher ? dispatcherWork : LoopWaitingWork.None,
            Zone);

        return new AlertReading(
            alerts,
            id => byId.TryGetValue(id, out var session) ? session.Id : id,
            SessionAlerts.Recoveries(scheduleReadings, Zone));
    }

    /// <summary>Remembers every run, and every session a skip named as its holder, that
    /// <paramref name="archived"/> reads archived. Archiving is how the person marks a run
    /// done, so the set only grows.</summary>
    private void Remember(IReadOnlyList<ScheduleRecord> schedules, Func<string, bool> archived)
    {
        lock (_gate)
        {
            foreach (var run in schedules.SelectMany(schedule => schedule.Runs))
            {
                if (archived(run.SessionId)) _archivedRuns.Add(run.SessionId);
                if (run.HeldBy is { Length: > 0 } holder && archived(holder)) _archivedRuns.Add(holder);
            }
        }
    }

    /// <summary>The work waiting for a dispatcher: the requests a running queue would hand out
    /// (<see cref="SessionRequests.WaitingWork"/>, none while paused) and the pending answer
    /// deliveries, which flow while the queue is paused.</summary>
    private async Task<LoopWaitingWork> WaitingAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var waitingRequests = requests is null
            ? 0
            : SessionRequests.WaitingWork(
                await requests.ListAsync(null, cancellationToken).ConfigureAwait(false),
                await requests.IsPausedAsync(cancellationToken).ConfigureAwait(false),
                now);
        var waitingDeliveries = questions is null
            ? 0
            : (await questions.ListUndeliveredAsync(cancellationToken).ConfigureAwait(false))
                .Count(question => question.DeliveryAt(now) == AnswerDeliveryState.Pending);

        return new LoopWaitingWork(waitingRequests, waitingDeliveries);
    }

    private static NotificationSubject Subject(string key) =>
        new(SessionNotificationSubjects.Context, SessionNotificationSubjects.Alert, key);

    private static bool IsAlert(NotificationSubject? subject) =>
        subject is { Context: SessionNotificationSubjects.Context, Type: SessionNotificationSubjects.Alert };

    /// <summary>
    /// The id to raise the alert for <paramref name="key"/> under, or null when the owner already
    /// holds it. Each generation's id is looked up in the centre's listing, then in the store, which
    /// keeps what the listing has let go of; while that generation was closed by the switch-off, the
    /// next one is tried.
    /// </summary>
    private static async Task<Guid?> IdToRaiseAsync(
        string key,
        IReadOnlyDictionary<Guid, NotificationView> listed,
        INotificationSnapshots? store,
        CancellationToken cancellationToken)
    {
        for (var generation = 1; ; generation++)
        {
            var id = IdFor(key, generation);
            NotificationState state;
            string? reason;

            if (listed.TryGetValue(id, out var view))
            {
                (state, reason) = (view.State, view.CloseReason);
            }
            else if (store is not null
                && await store.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } held)
            {
                (state, reason) = (held.State, held.CloseReason);
            }
            else
            {
                return id;
            }

            var closedByTurningOff = state == NotificationState.Closed
                && string.Equals(reason, TurnedOffReason, StringComparison.Ordinal);

            if (!closedByTurningOff) return null;
        }
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (!_running.IsCompleted) return;

            _running = Task.Run(RunAsync);
        }
    }

    private async Task RunAsync()
    {
        try
        {
            var (published, closed) = await SweepAsync(_stopping.Token).ConfigureAwait(false);

            if (published + closed > 0) AlertsSwept(_logger, published, closed);
        }
        catch (OperationCanceledException)
        {
            // Stopped at Dispose.
        }
        catch (ObjectDisposedException)
        {
            // Stopped at Dispose, before the sweep took its token.
        }
        catch (Exception exception)
        {
            AlertSweepFailed(_logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The alert {Key} was not closed: {Error}")]
    private static partial void AlertNotClosed(ILogger logger, string key, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No alert was raised for {Key}: {Error}")]
    private static partial void AlertNotRaised(ILogger logger, string key, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Raised {Published} schedule or loop alert(s) and closed {Closed}.")]
    private static partial void AlertsSwept(ILogger logger, int published, int closed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the schedule and loop alerts failed; the next sweep tries again.")]
    private static partial void AlertSweepFailed(ILogger logger, Exception exception);
}
