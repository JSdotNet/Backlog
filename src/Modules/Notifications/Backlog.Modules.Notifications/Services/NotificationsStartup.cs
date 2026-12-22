using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// What the owner instance does once at startup: closes each open notification whose subject
/// its context's <see cref="INotificationSubjectProbe"/> reports ended, then hands over every
/// stored answer no handler has taken. Each write is a command of its own -
/// <see cref="CloseNotificationsForSubject"/> per ended subject, then <see cref="ReplayNotificationAnswers"/> -
/// so every notification it closes or marks delivered is announced. A subject with no probe, or whose probe throws, stays open.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/notifications/domain.md#subject
/// A plain singleton, not an <c>IHostedService</c>: the MAUI head has no generic host.
/// </remarks>
public sealed partial class NotificationsStartup
{
    /// <summary>The reason a notification whose subject a probe reports ended is closed with,
    /// when the probe names no reason of its own.</summary>
    public const string SubjectEndedReason = "Subject ended";

    private readonly INotificationRepository _repository;
    private readonly ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>> _close;
    private readonly IDeviceIdentitySource _device;
    private readonly ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response> _replay;
    private readonly IReadOnlyList<INotificationSubjectProbe> _probes;
    private readonly ILogger _logger;
    private readonly Lock _startLock = new();
    private Task? _run;

    internal NotificationsStartup(
        INotificationRepository repository,
        ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>> close,
        IDeviceIdentitySource device,
        ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response> replay,
        IEnumerable<INotificationSubjectProbe> probes,
        ILogger<NotificationsStartup>? logger = null)
    {
        _repository = repository;
        _close = close;
        _device = device;
        _replay = replay;
        _probes = [.. probes];
        _logger = logger ?? NullLogger<NotificationsStartup>.Instance;
    }

    /// <summary>Starts the startup pass once, on the thread pool, and answers it; a second call
    /// answers the same pass.</summary>
    public Task Start()
    {
        lock (_startLock)
        {
            return _run ??= Task.Run(() => RunAsync(CancellationToken.None));
        }
    }

    /// <summary>The probe pass, then the replay.</summary>
    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CloseEndedSubjectsAsync(cancellationToken).ConfigureAwait(false);
            await _replay.Handle(new ReplayNotificationAnswers.Command(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStartupPassUnfinished(_logger, exception);
        }
    }

    /// <summary>Closes every open notification this instance owns whose subject its context's
    /// probe reports ended, and answers how many it closed.</summary>
    internal async Task<int> CloseEndedSubjectsAsync(CancellationToken cancellationToken)
    {
        var me = _device.Current.Id;
        var open = await _repository.ListOpenAsync(cancellationToken).ConfigureAwait(false);

        var subjects = open
            .Where(notification => notification.OwnerInstanceId == me && notification.Subject is not null)
            .Select(notification => notification.Subject!)
            .Distinct()
            .ToList();

        var closed = 0;
        foreach (var subject in subjects)
        {
            var probe = _probes.FirstOrDefault(candidate => string.Equals(candidate.Context, subject.Context, StringComparison.Ordinal));
            if (probe is null) continue;

            bool live;
            try
            {
                live = await probe.IsLiveAsync(subject, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSubjectProbeFailed(_logger, exception, subject.Context);
                continue;
            }

            if (live) continue;

            var reason = await EndReasonAsync(probe, subject, cancellationToken).ConfigureAwait(false);
            var result = await _close.Handle(new CloseNotificationsForSubject.Command(subject, reason), cancellationToken).ConfigureAwait(false);
            if (result is Ok<CloseNotificationsForSubject.Response>(var count)) closed += count.Closed;
        }

        return closed;
    }

    /// <summary>The reason the probe names for a subject it reported ended; else, or when asking
    /// fails, <see cref="SubjectEndedReason"/> — the probe already said the subject ended.</summary>
    private async Task<string> EndReasonAsync(INotificationSubjectProbe probe, NotificationSubject subject, CancellationToken cancellationToken)
    {
        try
        {
            var reason = await probe.EndReasonAsync(subject, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(reason) ? SubjectEndedReason : reason;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogEndReasonUnknown(_logger, exception, subject.Context);
            return SubjectEndedReason;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The notifications startup pass did not finish; it runs again on the next start.")]
    private static partial void LogStartupPassUnfinished(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Context} subject probe failed; its notifications stay open.")]
    private static partial void LogSubjectProbeFailed(ILogger logger, Exception exception, string context);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Context} subject probe could not say why a subject ended; it closes as ended.")]
    private static partial void LogEndReasonUnknown(ILogger logger, Exception exception, string context);
}
