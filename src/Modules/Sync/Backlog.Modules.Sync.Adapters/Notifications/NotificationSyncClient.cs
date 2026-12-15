using System.Net.Http.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.Notifications;

/// <summary>
/// The notification exchange as a device calls it (local ADR 0039): push this owner
/// instance's notifications, pull the owner's notification feed, post a reply, list the replies
/// addressed to this instance, and delete one once processed. Transport and nothing else, on
/// <see cref="Annotations.AnnotationSyncClient"/>'s terms and its failure convention.
/// </summary>
public sealed class NotificationSyncClient
{
    /// <summary>What a feed pull asks for when the caller does not say.</summary>
    public const int DefaultMaxItems = 100;

    /// <summary>How many replies one listing asks for.</summary>
    public const int DefaultMaxReplies = 50;

    private readonly HttpClient _http;

    public NotificationSyncClient(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
    }

    /// <summary>Writes a batch of this instance's notifications into the owner's replica.
    /// Safe to send twice: the same document lands in the same state.</summary>
    public Task<Result<PushNotificationsResponse>> PushAsync(IReadOnlyList<NotificationChange> changes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);

        return SyncHttp.SendAsync<PushNotificationsResponse>(
            () => _http.PostAsJsonAsync(SyncRoutes.Absolute(SyncRoutes.Notifications), new PushNotificationsRequest(changes), cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Uploads one screenshot's bytes to the owner's attachment store (local ADR 0014, ADR 0039
    /// §7) under <paramref name="attachment"/>'s id, declaring its type and digest. Safe to send
    /// twice: the same bytes under the same id are answered as stored and written once. A refusal
    /// comes back with the service's code — <see cref="SyncErrorCodes.AttachmentTooLarge"/>,
    /// <see cref="SyncErrorCodes.AttachmentTypeNotAllowed"/>,
    /// <see cref="SyncErrorCodes.AttachmentConflict"/> and so on.
    /// </summary>
    public Task<Result<StoredAttachment>> PutAttachmentAsync(AttachmentMetadata attachment, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        return SyncHttp.SendAsync<StoredAttachment>(
            () =>
            {
                var body = new ReadOnlyMemoryContent(content);
                body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(attachment.ContentType);

                var request = new HttpRequestMessage(HttpMethod.Put, SyncRoutes.AttachmentFor(attachment.Id)) { Content = body };
                request.Headers.Add(SyncRoutes.AttachmentSha256Header, attachment.Sha256);

                return _http.SendAsync(request, cancellationToken);
            },
            cancellationToken);
    }

    /// <summary>Reads one page of the owner's notification feed — what a viewer shows.</summary>
    public Task<Result<PullNotificationsResponse>> PullAsync(string? since, int maxItems = DefaultMaxItems, CancellationToken cancellationToken = default) =>
        SyncHttp.SendAsync<PullNotificationsResponse>(
            () => _http.GetAsync(ReplicaRoutes.PullRoute(SyncRoutes.Notifications, since, maxItems), cancellationToken),
            cancellationToken);

    /// <summary>The replies addressed to <paramref name="ownerInstanceId"/> — this desktop's
    /// installation identity — oldest first.</summary>
    public Task<Result<PullNotificationRepliesResponse>> ListRepliesAsync(Guid ownerInstanceId, int maxItems = DefaultMaxReplies, CancellationToken cancellationToken = default) =>
        SyncHttp.SendAsync<PullNotificationRepliesResponse>(
            () => _http.GetAsync(
                FormattableString.Invariant($"{SyncRoutes.Absolute(SyncRoutes.NotificationReplies)}?instance={ownerInstanceId:D}&maxItems={maxItems}"),
                cancellationToken),
            cancellationToken);

    /// <summary>Asks for the Web PubSub URL this device's nudge socket opens on (local ADR 0039
    /// §4). A success with no URL means the service runs without a hub, and the desktop keeps
    /// polling.</summary>
    public Task<Result<NotificationNudgeNegotiateResponse>> NegotiateNudgeAsync(CancellationToken cancellationToken = default) =>
        SyncHttp.SendAsync<NotificationNudgeNegotiateResponse>(
            () => _http.GetAsync(SyncRoutes.Absolute(SyncRoutes.NotificationNudge), cancellationToken),
            cancellationToken);

    /// <summary>Deletes a reply this instance has processed.</summary>
    public async Task<Result> DeleteReplyAsync(Guid replyId, CancellationToken cancellationToken = default)
    {
        var deleted = await SyncHttp.SendAsync(
            () => _http.DeleteAsync(SyncRoutes.NotificationReplyFor(replyId), cancellationToken),
            (_, _) => Task.FromResult(true),
            cancellationToken).ConfigureAwait(false);

        return deleted switch
        {
            Ok<bool> => Result.Success(),
            Error error => error,
            Failure failure => failure,
        };
    }
}
