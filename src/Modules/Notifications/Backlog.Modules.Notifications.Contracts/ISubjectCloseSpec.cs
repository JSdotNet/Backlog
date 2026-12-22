namespace Backlog.Modules.Notifications.Contracts;

/// <summary>What closing a notification because its subject ended takes: the subject that ended, and the
/// reason it closes with.</summary>
public interface ISubjectCloseSpec
{
    NotificationSubject Subject { get; }

    string Reason { get; }
}
