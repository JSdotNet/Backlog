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

namespace Backlog.Modules.Sessions.Subjects;

/// <summary>
/// Tells Notifications that a session or a delivery run ended, from where this context
/// notices it; <see cref="SessionSubjectProbe"/> catches what was missed while the app was
/// closed. A close never fails the reading or the write that noticed the end: any failure is
/// logged and dropped, and the next start's probe asks again.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.md#subject</remarks>
internal static partial class SessionSubjectEnds
{
    internal static NotificationSubject Session(string id) =>
        new(SessionNotificationSubjects.Context, SessionNotificationSubjects.Session, id);

    internal static NotificationSubject Run(string runId) =>
        new(SessionNotificationSubjects.Context, SessionNotificationSubjects.Run, runId);

    internal static async Task CloseAsync(
        Func<NotificationPublishing?>? notifications,
        NotificationSubject subject,
        string reason,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (notifications is null) return;

        try
        {
            if (notifications() is not { } port) return;

            var closed = await port.CloseForSubject.Handle(new CloseNotificationsForSubject.Command(subject, reason), cancellationToken).ToCountAsync().ConfigureAwait(false);

            if (closed is Failure { Error: var firstError })
            {
                NotificationsNotClosed(logger, subject.Type, subject.Id, firstError.Message);
            }
        }
        catch (Exception exception)
        {
            ClosingNotificationsFailed(logger, exception, subject.Type, subject.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about {Type} {Id} were not closed: {Error}")]
    private static partial void NotificationsNotClosed(ILogger logger, string type, string id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the notifications about {Type} {Id} failed; the next start's probe asks again.")]
    private static partial void ClosingNotificationsFailed(ILogger logger, Exception exception, string type, string id);
}
