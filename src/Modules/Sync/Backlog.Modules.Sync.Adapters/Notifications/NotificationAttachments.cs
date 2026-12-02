using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.Notifications;

/// <summary>
/// How a notification names the screenshots it opens with (local ADR 0039 §7): an id derived
/// from the notification and the bytes, a <c>backlog-attachment:&lt;id&gt;</c> image reference per
/// screenshot, and the body those references open, ahead of the handoff.
/// <para>
/// The scheme is no link anywhere: <c>LinkSchemes</c> does not navigate to it and a Markdown view
/// shows its alt text — the file name — unless its host supplies an image hook that fetches the
/// bytes with the device's own credential. Only the phone's notification card does.
/// </para>
/// </summary>
public static class NotificationAttachments
{
    /// <summary>The scheme an image reference to a notification's attachment carries.</summary>
    public const string Scheme = NotificationImage.AttachmentScheme;

    /// <summary>The most bytes of UTF-8 Markdown a pushed body holds — the notification's own
    /// 32 KB bound (<c>domain.invariants.md</c>).</summary>
    public const int BodyBytes = NotificationText.MaxBodyBytes;

    private const string Ellipsis = "…";

    private static readonly byte[] IdNamespace = Encoding.UTF8.GetBytes("backlog.notification-attachment/1");

    /// <summary>
    /// The attachment id for the bytes whose SHA-256 is <paramref name="sha256"/> in the
    /// notification <paramref name="notificationId"/>. The same pair always names the same id, so
    /// asking at the same gate twice, or retrying an upload, writes nothing new; other bytes, or
    /// another notification, name another. A version-8 GUID, so it never collides with a minted
    /// one.
    /// </summary>
    public static Guid IdFor(Guid notificationId, string sha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        var digest = Encoding.ASCII.GetBytes(sha256.Trim().ToLowerInvariant());
        var input = new byte[IdNamespace.Length + 16 + digest.Length];
        IdNamespace.CopyTo(input, 0);
        notificationId.TryWriteBytes(input.AsSpan(IdNamespace.Length), bigEndian: true, out _);
        digest.CopyTo(input, IdNamespace.Length + 16);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);

        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>The image reference's target for <paramref name="id"/>.</summary>
    public static string LinkFor(Guid id) => Scheme + id.ToString("D");

    /// <summary>Whether <paramref name="target"/> is an image reference to an attachment, and
    /// which.</summary>
    public static bool TryParse([NotNullWhen(true)] string? target, out Guid id)
    {
        id = Guid.Empty;

        return target is not null
            && target.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(target.AsSpan(Scheme.Length), out id);
    }

    /// <summary>
    /// The body a viewer reads: one <c>![name](backlog-attachment:&lt;id&gt;)</c> line per image, in
    /// order, a blank line, then <paramref name="handoff"/> — cut at its end, never the images,
    /// when the whole would pass <see cref="BodyBytes"/>. The handoff alone when there are no
    /// images. A source that left room for the lines (<see cref="NotificationImage.ReferenceBytes"/>)
    /// is never cut here, so the line it ends a cut handoff with stays the last.
    /// </summary>
    public static string Compose(IReadOnlyList<AttachmentMetadata>? images, string handoff)
    {
        handoff ??= string.Empty;

        if (images is not { Count: > 0 }) return handoff;

        var head = new StringBuilder();
        foreach (var image in images)
        {
            head.Append(NotificationImage.ReferenceLine(image.Name, image.Id));
        }

        if (handoff.Length == 0) return head.ToString().TrimEnd('\n');

        head.Append('\n');

        var room = BodyBytes - Encoding.UTF8.GetByteCount(head.ToString());
        return head + CutToBytes(handoff, room);
    }

    /// <summary><paramref name="text"/> when it fits <paramref name="room"/> bytes of UTF-8, else
    /// its start and an ellipsis within them, never splitting a surrogate pair.</summary>
    private static string CutToBytes(string text, int room)
    {
        if (Encoding.UTF8.GetByteCount(text) <= room) return text;

        var budget = room - Encoding.UTF8.GetByteCount(Ellipsis);
        if (budget <= 0) return string.Empty;

        var used = 0;
        var end = 0;
        while (end < text.Length)
        {
            var width = char.IsHighSurrogate(text[end]) && end + 1 < text.Length ? 2 : 1;
            var bytes = Encoding.UTF8.GetByteCount(text.AsSpan(end, width));
            if (used + bytes > budget) break;
            used += bytes;
            end += width;
        }

        return text[..end] + Ellipsis;
    }
}
