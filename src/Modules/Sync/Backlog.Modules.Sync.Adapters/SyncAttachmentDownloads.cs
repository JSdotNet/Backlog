using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Answers <see cref="ISyncAttachmentDownloads"/> over
/// <c>GET /api/sync/attachments/{id}</c> (local ADR 0087 §9): one typed client on the token
/// pipeline, so a download is read under the owner in this device's token and another owner's
/// id reads as not found. Transport only, with <see cref="SyncHttp"/>'s failure convention; what
/// a failure means to a person is said by the owner that asked (local ADR 0085 §11).
/// </summary>
public sealed class SyncAttachmentDownloads(HttpClient http) : ISyncAttachmentDownloads
{
    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    public Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default) =>
        SyncHttp.SendAsync<byte[]>(
            () => _http.GetAsync(SyncRoutes.AttachmentFor(attachmentId), HttpCompletionOption.ResponseContentRead, cancellationToken),
            async (content, token) => await content.ReadAsByteArrayAsync(token).ConfigureAwait(false),
            cancellationToken);
}
