using Backlog.SharedKernel.Domain;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// What <see cref="TaskChangePrecedence.LaterStampWins"/> decides on: the device stamp of a
/// pushed copy and of the stored one, and whether each is a tombstone. A pair rather than the
/// change records, because the task and annotation records share this shape and not a type.
/// </summary>
/// <param name="InboundStamp">The pushed copy's device stamp.</param>
/// <param name="InboundIsTombstone">Whether the pushed copy is a deletion.</param>
/// <param name="StoredStamp">The stored copy's device stamp.</param>
/// <param name="StoredIsTombstone">Whether the stored copy is a deletion.</param>
public readonly record struct ReplicaVersion(
    DateTimeOffset InboundStamp,
    bool InboundIsTombstone,
    DateTimeOffset StoredStamp,
    bool StoredIsTombstone) : IValueObject;
