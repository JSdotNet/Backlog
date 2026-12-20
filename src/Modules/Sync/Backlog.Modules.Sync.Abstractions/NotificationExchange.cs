namespace Backlog.Modules.Sync.Abstractions;

/// <summary>The gate the notification exchange answers to (local ADR 0039, local ADR 0085 §11).</summary>
public static class NotificationExchange
{
    /// <summary>The feature key the exchange needs on beside <see cref="SyncFeatures.Sync"/> — the
    /// Notifications context's own <c>notifications</c> key, a stored value, copied here so the
    /// loop gates without the owner (pinned equal by the owner's adapters' tests).</summary>
    public const string FeatureKey = "notifications";
}
