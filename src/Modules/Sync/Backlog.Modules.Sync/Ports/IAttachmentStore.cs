using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where the bytes of an owner's attachments wait between the device that
/// uploaded them and the desktop that fetches them (local ADR 0014 §Lifecycle).
/// Implemented outside, beside <see cref="ITaskReplica"/>, so the module names no storage.
/// <para>
/// Every method takes the owner, from the caller's validated token, and the store keys each
/// attachment under it, so another owner's id reads as never uploaded. These parameters are
/// the boundary (local ADR 0005 §Identity).
/// </para>
/// <para>
/// A store that cannot be reached throws <see cref="SyncReplicaException"/>
/// with <c>SyncErrorCodes.AttachmentStoreUnavailable</c>, which the host
/// renders as a 503 in the one place it renders the replica's.
/// </para>
/// </summary>
public interface IAttachmentStore
{
    /// <summary>What is stored under this owner and id, or null when nothing
    /// is. Reads the metadata only, never the bytes.</summary>
    Task<StoredAttachment?> Find(OwnerId owner, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads <paramref name="content"/> to its end into the store without
    /// making it visible, and hands back what can commit it.
    /// <para>
    /// Staged because the digest is known only after the last byte; bytes never committed
    /// are never served, so a refused upload leaves nothing <see cref="Find"/> or
    /// <see cref="Open"/> could see.
    /// </para>
    /// <para>
    /// Exceptions thrown by <paramref name="content"/> propagate unchanged, so a
    /// caller that bounds the stream sees its own refusal rather than a store
    /// failure.
    /// </para>
    /// </summary>
    Task<IStagedAttachment> Stage(OwnerId owner, Guid id, Stream content, CancellationToken cancellationToken = default);

    /// <summary>The stored bytes and their metadata, or null when nothing is
    /// stored under this owner and id. The caller owns the stream and disposes
    /// it.</summary>
    Task<AttachmentContent?> Open(OwnerId owner, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Removes the attachment if it is there. Deleting one that is not
    /// is not an error: a release that ran twice, or ran after the lifecycle rule,
    /// has nothing left to do.</summary>
    Task Delete(OwnerId owner, Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Bytes read into the store and not yet visible. Committing makes
/// them the attachment, with the metadata the caller has checked; dropping it
/// without committing leaves nothing behind that anything reads.</summary>
public interface IStagedAttachment
{
    /// <summary>Makes the staged bytes the attachment, replacing whatever the id
    /// held, served from then on with <paramref name="attachment"/>'s content
    /// type and digest.</summary>
    Task Commit(StoredAttachment attachment, CancellationToken cancellationToken = default);
}

/// <summary>An attachment being read back: what it is, and its bytes.</summary>
public sealed record AttachmentContent(StoredAttachment Attachment, Stream Content);
