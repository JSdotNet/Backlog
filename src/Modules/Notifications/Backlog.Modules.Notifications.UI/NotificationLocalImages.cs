using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Notifications.Contracts;
using Backlog.UI.Components.Markdown;

namespace Backlog.Modules.Notifications.UI;

/// <summary>
/// The screenshots a question opens with, as the owner's own centre draws them (local ADR 0039
/// §7): from the files on this desktop, ahead of the handoff, the way the phone draws them from
/// the attachment store. The stored body names no image — the exchange writes the references
/// when it pushes — so the card's body is composed here, each image a
/// <c>backlog-local-image:&lt;n&gt;</c> reference that only <see cref="Target"/> reads. A file gone
/// from disk, or past its bound, shows its name.
/// </summary>
internal static class NotificationLocalImages
{
    /// <summary>The scheme of a reference to the n-th of a notification's own screenshots.</summary>
    internal const string Scheme = "backlog-local-image:";

    /// <summary>
    /// The screenshots as the other devices get them: each file read once, and a file whose bytes
    /// match an earlier one's left out — the exchange names such bytes once, under the first name,
    /// so the phone shows them once. A file that cannot be read stays, without bytes, so the owner
    /// sees its name.
    /// </summary>
    internal static async Task<IReadOnlyList<LocalScreenshot>> ReadAsync(
        IReadOnlyList<NotificationImage> images,
        INotificationImageFiles files,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(files);

        var read = new List<LocalScreenshot>(images.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var image in images)
        {
            // The port may answer without looking at the token.
            cancellationToken.ThrowIfCancellationRequested();

            var bytes = await files.ReadAsync(image, cancellationToken).ConfigureAwait(false);

            if (bytes is not null && !seen.Add(Convert.ToHexStringLower(SHA256.HashData(bytes)))) continue;

            read.Add(new LocalScreenshot(image, bytes));
        }

        return read;
    }

    /// <summary>The body the owner's card draws: one image reference per screenshot — per
    /// <paramref name="read"/> entry once the files are read, per named image until then — then
    /// the body as stored; the body alone without screenshots.</summary>
    internal static string CardBody(NotificationView notification, IReadOnlyList<LocalScreenshot>? read = null)
    {
        ArgumentNullException.ThrowIfNull(notification);

        IReadOnlyList<NotificationImage>? images = read is not null ? [.. read.Select(shot => shot.Image)] : notification.Images;
        if (images is not { Count: > 0 }) return notification.BodyMarkdown;

        var body = new StringBuilder();
        for (var index = 0; index < images.Count; index++)
        {
            body.Append("![").Append(NotificationImage.AltText(images[index].Name)).Append("](")
                .Append(Scheme).Append(index.ToString(CultureInfo.InvariantCulture)).Append(")\n");
        }

        return string.IsNullOrEmpty(notification.BodyMarkdown)
            ? body.ToString().TrimEnd('\n')
            : body.Append('\n').Append(notification.BodyMarkdown).ToString();
    }

    /// <summary>The card's image hook for <paramref name="notification"/>: each
    /// <see cref="Scheme"/> reference drawn from the bytes in <paramref name="read"/> once the
    /// files are read, or until then from its file through <paramref name="files"/>, or its name
    /// without either; null for a notification without screenshots, and for every other target,
    /// which Markdown then draws as it always does.</summary>
    internal static MarkdownRender.MarkdownInlineTarget? Target(NotificationView notification, INotificationImageFiles? files, IReadOnlyList<LocalScreenshot>? read = null)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (read is not null) return ReadTarget(notification, read);
        if (notification.Images is not { Count: > 0 } images) return null;

        return (target, text, kind) =>
        {
            if (kind is not MarkdownInlineKind.Image
                || !target.StartsWith(Scheme, StringComparison.Ordinal)
                || !int.TryParse(target.AsSpan(Scheme.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index >= images.Count)
            {
                return null;
            }

            var image = images[index];
            return HostedImage.For(text, notification.Id.ToString("N", CultureInfo.InvariantCulture) + "/" + target, files is null ? null : cancellationToken => LoadAsync(files, image, cancellationToken));
        };
    }

    private static MarkdownRender.MarkdownInlineTarget? ReadTarget(NotificationView notification, IReadOnlyList<LocalScreenshot> read)
    {
        if (read.Count == 0) return null;

        return (target, text, kind) =>
        {
            if (kind is not MarkdownInlineKind.Image
                || !target.StartsWith(Scheme, StringComparison.Ordinal)
                || !int.TryParse(target.AsSpan(Scheme.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index >= read.Count)
            {
                return null;
            }

            var shot = read[index];
            HostedImageContent? content = shot.Bytes is { } bytes ? new HostedImageContent(shot.Image.ContentType.ToLowerInvariant(), bytes) : null;

            // The picture loads once per source, so a read that got the bytes after one that did
            // not names another source: the name in its place is then replaced by the picture.
            var source = notification.Id.ToString("N", CultureInfo.InvariantCulture) + (content is null ? "/unread/" : "/read/") + target;
            return HostedImage.For(text, source, _ => Task.FromResult(content));
        };
    }

    /// <summary>The file's bytes as a picture, or null when the port answers none.</summary>
    private static async Task<HostedImageContent?> LoadAsync(INotificationImageFiles files, NotificationImage image, CancellationToken cancellationToken) =>
        await files.ReadAsync(image, cancellationToken).ConfigureAwait(false) is { } bytes
            ? new HostedImageContent(image.ContentType.ToLowerInvariant(), bytes)
            : null;
}

/// <summary>One screenshot as the owner's card draws it: the image, and its bytes as read, or
/// null when the file could not be.</summary>
internal sealed record LocalScreenshot(NotificationImage Image, byte[]? Bytes);
