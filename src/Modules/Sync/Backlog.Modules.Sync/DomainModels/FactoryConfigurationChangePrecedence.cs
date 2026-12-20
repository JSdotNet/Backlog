using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of a repository's factory record may replace the one the replica
/// holds — <see cref="DevbookSubjectChangePrecedence"/>'s rule, for its reason: a push may
/// never move a document backwards, and an echo carries the device stamp unchanged. A
/// record is never deleted, so a tie is the same version twice, or two devices that saved in
/// one tick, and changes nothing (local ADR 0094 §22). Shared by both adapters, so the
/// in-memory store the endpoint tests run against and the Cosmos store cannot disagree.
/// </summary>
public static class FactoryConfigurationChangePrecedence
{
    /// <summary>True when <paramref name="inbound"/> is a later version than
    /// <paramref name="stored"/> and should be written over it, whole.</summary>
    public static bool Supersedes(FactoryConfigurationChange inbound, FactoryConfigurationChange stored)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(stored);

        return inbound.UpdatedAt > stored.UpdatedAt;
    }
}
