using System.Collections.Concurrent;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// In-memory stand-in that the blob-backed store replaces, for a bare <c>dotnet run</c>
/// and the endpoint tests with no Azurite. Everything is lost on restart: a capture
/// naming a lost attachment arrives on the desktop without its file.
/// <para>
/// Keyed by owner and id together, which is the whole of the owner scope here.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0087 §9</remarks>
public sealed class InMemoryAttachmentStore : IAttachmentStore
{
    private readonly ConcurrentDictionary<(OwnerId Owner, Guid Id), (StoredAttachment Attachment, byte[] Bytes)> _blobs = new();

    public Task<StoredAttachment?> Find(OwnerId owner, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_blobs.TryGetValue((owner, id), out var blob) ? blob.Attachment : null);

    public async Task<IStagedAttachment> Stage(
        OwnerId owner,
        Guid id,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);

        return new Staged(this, owner, id, buffer.ToArray());
    }

    public Task<AttachmentContent?> Open(OwnerId owner, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_blobs.TryGetValue((owner, id), out var blob)
            ? new AttachmentContent(blob.Attachment, new MemoryStream(blob.Bytes, writable: false))
            : null);

    public Task Delete(OwnerId owner, Guid id, CancellationToken cancellationToken = default)
    {
        _blobs.TryRemove((owner, id), out _);
        return Task.CompletedTask;
    }

    private sealed class Staged(InMemoryAttachmentStore store, OwnerId owner, Guid id, byte[] bytes) : IStagedAttachment
    {
        public Task Commit(StoredAttachment attachment, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(attachment);

            store._blobs[(owner, id)] = (attachment, bytes);
            return Task.CompletedTask;
        }
    }
}
