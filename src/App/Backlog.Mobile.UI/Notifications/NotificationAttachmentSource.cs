using System.Collections.Concurrent;
using System.Security.Cryptography;

using Backlog.Mobile.UI.Services;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.UI.Components.Markdown;

namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// Where the phone's notification card gets the screenshots a question opens with (local ADR
/// 0039 §7): fetched from the attachment store with the device's own credential — an
/// <c>&lt;img&gt;</c> cannot carry it — checked against the size and SHA-256 the notification
/// lists, and kept in memory for the session so paging back and forth fetches nothing again.
/// </summary>
public interface INotificationAttachmentSource
{
    /// <summary>The picture <paramref name="attachment"/> names, or null when it could not be
    /// fetched or is not the bytes the notification listed.</summary>
    Task<HostedImageContent?> LoadAsync(AttachmentMetadata attachment, CancellationToken cancellationToken = default);
}

/// <summary>
/// The <see cref="INotificationAttachmentSource"/> over the sync service. A fetch that fails is
/// not remembered, so the next look tries again; bytes that do not match the listed digest are
/// never shown. The cache holds at most <see cref="MaxCached"/> pictures — one notification's
/// six, several times over — and drops the oldest past that.
/// </summary>
public sealed class NotificationAttachmentSource : INotificationAttachmentSource
{
    /// <summary>How many pictures the session keeps in memory.</summary>
    internal const int MaxCached = 24;

    private readonly Func<Guid, long, CancellationToken, Task<byte[]?>> _fetch;
    private readonly ConcurrentDictionary<Guid, HostedImageContent> _cache = new();
    private readonly ConcurrentQueue<Guid> _order = new();

    public NotificationAttachmentSource(CloudSyncClient sync)
        : this((sync ?? throw new ArgumentNullException(nameof(sync))).GetAttachmentAsync)
    {
    }

    internal NotificationAttachmentSource(Func<Guid, long, CancellationToken, Task<byte[]?>> fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);

        _fetch = fetch;
    }

    public async Task<HostedImageContent?> LoadAsync(AttachmentMetadata attachment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        if (_cache.TryGetValue(attachment.Id, out var cached)) return cached;
        if (!NotificationImage.IsAllowedType(attachment.ContentType) || attachment.SizeBytes is <= 0 or > NotificationImage.MaxBytes) return null;

        // The listed size bounds the fetch: a body past it is never read whole.
        var bytes = await _fetch(attachment.Id, attachment.SizeBytes, cancellationToken).ConfigureAwait(false);

        if (bytes is null
            || bytes.Length != attachment.SizeBytes
            || !string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), attachment.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var content = new HostedImageContent(attachment.ContentType.ToLowerInvariant(), bytes);

        if (_cache.TryAdd(attachment.Id, content))
        {
            _order.Enqueue(attachment.Id);
            while (_order.Count > MaxCached && _order.TryDequeue(out var oldest)) _cache.TryRemove(oldest, out _);
        }

        return content;
    }
}
