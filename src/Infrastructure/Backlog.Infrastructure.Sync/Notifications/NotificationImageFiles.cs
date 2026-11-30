using Backlog.Modules.Notifications.Abstractions;

namespace Backlog.Infrastructure.Sync.Notifications;

/// <summary>
/// The <see cref="INotificationImageFiles"/> over this desktop's disk: what the owner's centre
/// draws a screenshot from, and what <see cref="NotificationSyncSession"/> reads to upload one —
/// one rule for both, so the owner never shows a picture the other devices could not get.
/// </summary>
public sealed class NotificationImageFiles : INotificationImageFiles
{
    public Task<byte[]?> ReadAsync(NotificationImage image, CancellationToken cancellationToken = default) =>
        Read(image, cancellationToken);

    /// <inheritdoc cref="INotificationImageFiles.ReadAsync"/>
    internal static async Task<byte[]?> Read(NotificationImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (!NotificationImage.IsAllowedType(image.ContentType) || string.IsNullOrWhiteSpace(image.Name)) return null;

        try
        {
            var file = new FileInfo(image.Path);
            if (!file.Exists || file.Length is <= 0 or > NotificationImage.MaxBytes) return null;

            var bytes = await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false);
            return bytes.Length is > 0 and <= (int)NotificationImage.MaxBytes ? bytes : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
