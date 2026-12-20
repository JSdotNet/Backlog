using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Remarks;

/// <summary>
/// When a remark raises an alert and when the alerts about it end, kept apart from the
/// decorator in <c>Backlog.Modules.Devbook.Adapters</c> that carries them to
/// Notifications (local ADR 0085 §10): <see cref="Arrived"/>, <see cref="Ended"/> only on
/// the step out of open, and <see cref="IsLive"/> while held, not deleted, not resolved.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-remark-left-elsewhere-raises-an-alert</remarks>
public static class RemarkAlertRules
{
    /// <summary>How recently a remark arriving from another device must have been made to
    /// raise an alert.</summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromDays(1);

    /// <summary>Whether a remark synced in, read before and after the write, raises an alert.</summary>
    public static bool Arrived(DevbookAnnotation? before, DevbookAnnotation? after, DateTimeOffset now) =>
        (before is null || before.IsDraft)
        && after is { IsDraft: false }
        && DevbookNotificationSubjects.IsOpen(after)
        && after.CreatedAt > now - AlertWindow;

    /// <summary>Whether a write, read before and after, ended the remark.</summary>
    public static bool Ended(DevbookAnnotation? before, DevbookAnnotation? after) =>
        DevbookNotificationSubjects.IsOpen(before) && !DevbookNotificationSubjects.IsOpen(after);

    /// <summary>Whether the remark a notification is about still lives.</summary>
    public static bool IsLive(DevbookAnnotation? remark) => DevbookNotificationSubjects.IsOpen(remark);
}
