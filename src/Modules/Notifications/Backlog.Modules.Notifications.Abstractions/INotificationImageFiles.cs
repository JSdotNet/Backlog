namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// Reads the screenshots a notification opens with off this desktop's disk (local ADR 0039 §7),
/// for the owner's centre to draw them. A port, so the screen opens no file; answered in
/// <c>src/Infrastructure</c>, beside the exchange that reads the same files to upload them.
/// </summary>
public interface INotificationImageFiles
{
    /// <summary>The bytes of <paramref name="image"/> as they are on disk now, or null when the
    /// file is gone, unreadable, empty, past <see cref="NotificationImage.MaxBytes"/>, or not an
    /// image type a notification may name.</summary>
    Task<byte[]?> ReadAsync(NotificationImage image, CancellationToken cancellationToken = default);
}
