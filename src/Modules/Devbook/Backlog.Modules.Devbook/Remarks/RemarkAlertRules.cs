using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Remarks;

/// <summary>
/// When a remark raises an alert and when the alerts about it end
/// (<c>.devbook/domain/notifications/context.md</c>, local ADR 0074 §3). Devbook's
/// decisions, kept apart from the decorator in <c>Backlog.Modules.Devbook.Adapters</c>
/// that carries them to Notifications, so the rule reads the same wherever a remark
/// is written from:
/// <list type="bullet">
/// <item>A remark <see cref="Arrived"/> when it was unknown here, or known only as an empty
/// draft, and is now an open remark with words in it made within <see cref="AlertWindow"/>.
/// A device pulling every remark for the first time, or after its store was cleared,
/// would otherwise raise one alert per remark.</item>
/// <item>A remark <see cref="Ended"/> only on the step out of open: re-applying a resolved
/// remark ends nothing, and a remark reopened later reopens no notification.</item>
/// <item>A remark a notification is about <see cref="IsLive"/> while the store holds it,
/// not deleted and not resolved.</item>
/// </list>
/// </summary>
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
