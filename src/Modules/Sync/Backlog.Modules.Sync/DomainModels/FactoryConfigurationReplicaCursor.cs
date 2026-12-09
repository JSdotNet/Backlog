using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Domain;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// A verified position in one owner's factory configuration feed. Its own type, as
/// <see cref="DevbookSubjectReplicaCursor"/> is, so a continuation for one feed cannot be
/// handed to another feed's replica; the owner is part of the value for the reason
/// <see cref="TaskReplicaCursor"/> documents.
/// </summary>
public readonly record struct FactoryConfigurationReplicaCursor(OwnerId Owner, string Continuation) : IValueObject
{
    /// <summary>The only way to get one from something a client sent: through a
    /// <see cref="SyncCursor"/>, which cannot be built without the signature having verified
    /// against the caller.</summary>
    public FactoryConfigurationReplicaCursor(SyncCursor verified)
        : this(verified.Owner, verified.Continuation)
    {
    }
}

/// <summary>
/// One page of an owner's factory configuration feed, under <see cref="TaskReplicaPage"/>'s
/// contract: <see cref="Cursor"/> is always the position after this page, and
/// <see cref="HasMore"/> is false only when the store has said the feed is drained.
/// </summary>
public sealed record FactoryConfigurationReplicaPage(IReadOnlyList<FactoryConfigurationChangeRecord> Changes, FactoryConfigurationReplicaCursor Cursor, bool HasMore);
