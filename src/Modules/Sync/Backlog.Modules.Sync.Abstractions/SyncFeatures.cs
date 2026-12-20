namespace Backlog.Modules.Sync.Abstractions;

/// <summary>The feature keys the Sync context owns.</summary>
public static class SyncFeatures
{
    /// <summary>Talk to the cloud sync service at all: register this device and
    /// pair a second one to it, push local task changes to the replica and pull
    /// the owner's change feed back, and do the same for this machine's session
    /// records, only their metadata.
    /// <para>
    /// One switch, because the question a person answers on the settings screen is
    /// whether this machine takes part in sync at all.
    /// </para></summary>
    /// <remarks>Decision: local ADR 0087</remarks>
    public const string Sync = "sync";
}
