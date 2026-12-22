using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions.DeliveryRuns;

/// <summary>
/// Closes an open Personal Validation question once the run it waits on ended while the app
/// runs: every <see cref="Interval"/> it asks <see cref="SessionSubjectProbe"/> about each open
/// question's run, and reads nothing while none is open. A failed or empty reading leaves the
/// question open, and one past <see cref="ReadBound"/> is abandoned for the tick. An
/// overlapping tick is skipped. A plain singleton the head resolves once, because neither
/// desktop head has a generic host.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.md#subject</remarks>
public sealed partial class RunSubjectWatch : IDisposable
{
    /// <summary>How often it looks: a question about a run that ended is moot, not urgent.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>How long one tick waits on its readings, all of them together.</summary>
    public static readonly TimeSpan ReadBound = TimeSpan.FromMinutes(1);

    private readonly Func<NotificationSnapshotReads?> _open;
    private readonly INotificationSubjectProbe _probe;
    private readonly Func<NotificationPublishing?> _notifications;
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly Lock _gate = new();
    private Task _running = Task.CompletedTask;

    /// <param name="open">The owner's open notifications; null on a host that owns none.</param>
    /// <param name="probe">The Sessions context's subject probe.</param>
    /// <param name="notifications">Where a moot question is closed; null on a host with none.</param>
    public RunSubjectWatch(
        Func<NotificationSnapshotReads?> open,
        INotificationSubjectProbe probe,
        Func<NotificationPublishing?> notifications,
        TimeProvider? clock = null,
        ILogger<RunSubjectWatch>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(notifications);

        _open = open;
        _probe = probe;
        _notifications = notifications;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _clock = clock ?? TimeProvider.System;
        _timer = _clock.CreateTimer(_ => Tick(), null, Interval, Interval);
    }

    /// <summary>The tick under way, or the last one — for a test to await.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate) return _running;
        }
    }

    public void Dispose() => _timer.Dispose();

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
        using var bound = new CancellationTokenSource(ReadBound, _clock);

        try
        {
            if (_open() is not { } open) return;

            var runs = (await open.ListOpen.Handle(new ListOpenNotifications.Query(), bound.Token).ConfigureAwait(false))
                .Where(IsValidationQuestion)
                .Select(notification => notification.Subject!)
                .Distinct()
                .ToList();

            foreach (var run in runs)
            {
                await CloseWhenEndedAsync(run, bound.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            EndedRunSweepFailed(_logger, exception);
        }
    }

    /// <summary>One run's question closes when the probe says the run ended, with the reason
    /// it names. A probe that fails leaves it open for the next tick.</summary>
    private async Task CloseWhenEndedAsync(NotificationSubject run, CancellationToken bound)
    {
        string? reason;

        try
        {
            if (await _probe.IsLiveAsync(run, bound).ConfigureAwait(false)) return;

            reason = await _probe.EndReasonAsync(run, bound).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (bound.IsCancellationRequested)
        {
            RunEndReadTimedOut(_logger, exception, run.Id, ReadBound);
            return;
        }
        catch (Exception exception)
        {
            RunEndReadFailed(_logger, exception, run.Id);
            return;
        }

        await SessionSubjectEnds.CloseAsync(
            _notifications,
            run,
            string.IsNullOrWhiteSpace(reason) ? SessionNotificationSubjects.RunEndedReason : reason,
            _logger,
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>A run's Personal Validation question, as <see cref="ValidationQuestions"/>
    /// publishes it: a question from Sessions about a run, its source keyed by run and
    /// worktree — not a relayed session question, nor an alert about the run.</summary>
    private static bool IsValidationQuestion(NotificationSnapshot notification) =>
        notification.Kind is NotificationKind.Question
        && notification.Subject is { Context: SessionNotificationSubjects.Context, Type: SessionNotificationSubjects.Run }
        && string.Equals(notification.Source.Context, SessionNotificationSubjects.Context, StringComparison.Ordinal)
        && SessionNotificationSubjects.ParseValidationSourceKey(notification.Source.Key) is not null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking for validation questions whose run ended failed; the next tick tries again.")]
    private static partial void EndedRunSweepFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Whether run {Run} ended was not read within {Bound}; its validation question stays open until the next tick.")]
    private static partial void RunEndReadTimedOut(ILogger logger, Exception exception, string run, TimeSpan bound);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Whether run {Run} ended could not be read; its validation question stays open.")]
    private static partial void RunEndReadFailed(ILogger logger, Exception exception, string run);
}
