namespace Backlog.Modules.Notifications.Contracts;

/// <summary>Every open notification this instance owns, oldest first, whole: what the owner's adapters
/// carry to the other devices (local ADR 0039, local ADR 0085 §11).</summary>
public static class ListOpenNotifications
{
    public sealed record Query;
}
