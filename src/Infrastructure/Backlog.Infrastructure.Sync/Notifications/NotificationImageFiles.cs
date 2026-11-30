using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Storage;

namespace Backlog.Infrastructure.Sync.Notifications;

/// <summary>
/// The <see cref="INotificationImageFiles"/> over this desktop's disk: what the owner's centre
/// draws a screenshot from, and what <see cref="NotificationSyncSession"/> reads to upload one —
/// one rule for both, so the owner never shows a picture the other devices could not get.
/// </summary>
public sealed class NotificationImageFiles : INotificationImageFiles
{
    /// <inheritdoc/>
    /// <remarks>A file held open by another program answers null too: the centre draws its name,
    /// and reads it again on the next change it hears of.</remarks>
    public async Task<byte[]?> ReadAsync(NotificationImage image, CancellationToken cancellationToken = default) =>
        (await Read(image, cancellationToken).ConfigureAwait(false)).Bytes;

    /// <summary>
    /// The bytes of <paramref name="image"/> as they are on disk now, or why there are none. Gone
    /// — for good, as far as this notification is concerned — when the file or a folder on its way
    /// is missing, it is empty, past <see cref="NotificationImage.MaxBytes"/> or not an image type
    /// a notification may name, access is denied, the path is not one, or the path no longer leads
    /// where it did when the source named it (<see cref="LocalPaths.RealPath"/>). That is asked
    /// before the file is opened and again once its bytes are read, so a folder on the way swapped
    /// for a link that is still in place when the read ends gives no bytes: the read through it is
    /// dropped. One swapped and swapped back within the read is not seen. Busy when reading it failed in any other way — another program holds it open —
    /// which may pass.
    /// </summary>
    internal static async Task<ImageFileRead> Read(NotificationImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (!NotificationImage.IsAllowedType(image.ContentType) || string.IsNullOrWhiteSpace(image.Name)) return ImageFileRead.Gone;

        try
        {
            if (LocalPaths.RealPath(image.Path) is not { } real || !string.Equals(real, image.Path, LocalPaths.Comparison)) return ImageFileRead.Gone;

            byte[] bytes;
            var stream = new FileStream(real, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                if (stream.Length is <= 0 or > NotificationImage.MaxBytes) return ImageFileRead.Gone;

                bytes = new byte[stream.Length];
                await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            }

            // Asked again after the read: a folder swapped for a link between the first answer and
            // the open would have led the read elsewhere.
            return LocalPaths.RealPath(image.Path) is { } after && string.Equals(after, image.Path, LocalPaths.Comparison)
                ? new ImageFileRead(bytes, Busy: false)
                : ImageFileRead.Gone;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or PathTooLongException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ImageFileRead.Gone;
        }
        catch (IOException)
        {
            return ImageFileRead.BusyNow;
        }
    }
}

/// <summary>What reading a screenshot off disk gave: its bytes; or none, and whether that may
/// pass (<see cref="Busy"/>) or the file is gone for good.</summary>
/// <param name="Bytes">The file's bytes, or null.</param>
/// <param name="Busy">Whether the file is there but could not be read now — another program
/// holds it open.</param>
internal readonly record struct ImageFileRead(byte[]? Bytes, bool Busy)
{
    /// <summary>No bytes, for good.</summary>
    internal static ImageFileRead Gone => new(null, Busy: false);

    /// <summary>No bytes now; a later read may get them.</summary>
    internal static ImageFileRead BusyNow => new(null, Busy: true);
}
