using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.Sync.Adapters.Notifications;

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
    /// where it did when the source named it. That is asked twice. Before the open, the path must
    /// lead to itself (<see cref="LocalPaths.RealPath"/>), so a path that now leads to a share or
    /// through a link is never opened. Once the bytes are read, the opened file must really be the
    /// stored path itself (<see cref="LocalPaths.OpenedFile.RealPath"/>) — a producer stores it in
    /// <see cref="LocalPaths.CanonicalPath"/>'s spelling (local ADR 0039 §8). On Windows that is
    /// the handle's own answer, so a folder on the way swapped for a link between the two asks gives
    /// no bytes; elsewhere, where no handle answers it, the path is asked again, so a link swapped
    /// in and back out while the bytes were read is not seen. A link swapped in between the first
    /// ask and the open is followed by the open itself, a share included, before the second ask
    /// can refuse it. Busy when reading it failed in any other way — another program holds it
    /// open — which may pass.
    /// </summary>
    internal static async Task<ImageFileRead> Read(NotificationImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (!NotificationImage.IsAllowedType(image.ContentType) || string.IsNullOrWhiteSpace(image.Name)) return ImageFileRead.Gone;

        try
        {
            if (!string.Equals(LocalPaths.RealPath(image.Path), image.Path, LocalPaths.Comparison)) return ImageFileRead.Gone;

            byte[] bytes;
            string? real;
            var opened = LocalPaths.OpenReal(image.Path, useAsync: true);
            if (opened is null) return ImageFileRead.Gone;

            await using (opened.ConfigureAwait(false))
            {
                if (opened.Stream.Length is <= 0 or > NotificationImage.MaxBytes) return ImageFileRead.Gone;

                bytes = new byte[opened.Stream.Length];
                await opened.Stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
                real = opened.RealPath();
            }

            return string.Equals(real, image.Path, LocalPaths.Comparison) ? new ImageFileRead(bytes, Busy: false) : ImageFileRead.Gone;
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
