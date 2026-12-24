namespace Backlog.Modules.Notifications.Contracts;

/// <summary>The id of every notification in any state but Open, last written at or after
/// <see cref="Query.SettledSince"/>, in no set order; empty for none. The exchange pushes the settled
/// state of one it does not track, which the replica may still hold open.</summary>
public static class ListSettledNotificationIds
{
    public sealed record Query(DateTimeOffset SettledSince);
}
