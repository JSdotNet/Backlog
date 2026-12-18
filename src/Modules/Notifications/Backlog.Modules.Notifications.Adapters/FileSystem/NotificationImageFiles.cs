using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.Notifications.Adapters.FileSystem;

/// <summary>
/// The <see cref="INotificationImageFiles"/> over this desktop's disk: what the owner's centre
/// draws a screenshot from, and what the sync exchange uploads one from (<c>Sync/NotificationReplication</c>) —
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
    /// The bytes of <paramref name="image"/> as they are on disk now, or why there are none: Gone
    /// for good when the file is missing, empty, too large, not an allowed type, denied, or its
    /// path stops leading where the source named it; Busy when another program holds it open.
    /// </summary>
    /// <remarks>
    /// The path is checked before the open (<see cref="LocalPaths.RealPath"/>) and the opened file
    /// after the read (<see cref="LocalPaths.OpenedFile.RealPath"/>), so a link or share swapped in
    /// gives no bytes (local ADR 0039 §8). Both checks are needed; neither alone closes the race.
    /// </remarks>
    internal static async Task<ScreenshotRead> Read(NotificationImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (!NotificationImage.IsAllowedType(image.ContentType) || string.IsNullOrWhiteSpace(image.Name)) return ScreenshotRead.Gone;

        try
        {
            if (!string.Equals(LocalPaths.RealPath(image.Path), image.Path, LocalPaths.Comparison)) return ScreenshotRead.Gone;

            byte[] bytes;
            string? real;
            var opened = LocalPaths.OpenReal(image.Path, useAsync: true);
            if (opened is null) return ScreenshotRead.Gone;

            await using (opened.ConfigureAwait(false))
            {
                if (opened.Stream.Length is <= 0 or > NotificationImage.MaxBytes) return ScreenshotRead.Gone;

                bytes = new byte[opened.Stream.Length];
                await opened.Stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
                real = opened.RealPath();
            }

            return string.Equals(real, image.Path, LocalPaths.Comparison) ? new ScreenshotRead(bytes, Busy: false) : ScreenshotRead.Gone;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or PathTooLongException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ScreenshotRead.Gone;
        }
        catch (IOException)
        {
            return ScreenshotRead.BusyNow;
        }
    }
}
