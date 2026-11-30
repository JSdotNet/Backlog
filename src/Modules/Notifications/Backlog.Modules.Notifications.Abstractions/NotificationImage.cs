namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// One screenshot a notification's body opens with (local ADR 0039 §7,
/// <c>.devbook/domain/notifications/domain.md#notification</c>): a file on the owner's disk,
/// named by the source and never read by it. The owner's exchange hashes and uploads the bytes
/// as they are, and only then names the image in the body it pushes; the owner's own centre
/// draws it from <see cref="Path"/>. The path never leaves this desktop.
/// </summary>
/// <param name="Name">The file name a viewer shows when it cannot show the picture.</param>
/// <param name="ContentType">One of <see cref="ContentTypes"/>, from the file's extension.</param>
/// <param name="SizeBytes">How many bytes the file held when the source looked, at most
/// <see cref="MaxBytes"/>.</param>
/// <param name="Path">Where the file is on this desktop: a fully qualified path.</param>
public sealed record NotificationImage(string Name, string ContentType, long SizeBytes, string Path)
{
    /// <summary>The most screenshots one notification opens with.</summary>
    public const int MaxImages = 6;

    /// <summary>The most bytes one screenshot may weigh: 5 MB.</summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>The most characters a file name holds.</summary>
    public const int MaxNameLength = 255;

    /// <summary>The image types a notification may open with.</summary>
    public static IReadOnlyList<string> ContentTypes { get; } = ["image/png", "image/jpeg", "image/webp"];

    /// <summary>The type a file named <paramref name="fileName"/> is sent as, by its extension
    /// alone; null for a file that is no png, jpeg or webp.</summary>
    public static string? ContentTypeFor(string? fileName) =>
        System.IO.Path.GetExtension(fileName ?? string.Empty).ToUpperInvariant() switch
        {
            ".PNG" => "image/png",
            ".JPG" or ".JPEG" => "image/jpeg",
            ".WEBP" => "image/webp",
            _ => null,
        };

    /// <summary>
    /// <paramref name="name"/> as the alt text of an image reference: every <c>]</c> made a
    /// <c>)</c> and every line break a space, and nothing escaped. The Markdown parser keeps an
    /// image's alt text as written and ends it at the first <c>]</c> or line break, so a name is
    /// made safe by replacing what would end it; an escape would stop it parsing as an image.
    /// </summary>
    public static string AltText(string? name) =>
        (name ?? string.Empty).Replace(']', ')').Replace('\r', ' ').Replace('\n', ' ');

    /// <summary>The scheme of an image reference to a screenshot on the attachment store, as the
    /// body the other devices read names it.</summary>
    public const string AttachmentScheme = "backlog-attachment:";

    /// <summary>One image reference line of a pushed body:
    /// <c>![alt](backlog-attachment:&lt;id&gt;)</c> and a line break.</summary>
    public static string ReferenceLine(string? name, Guid id) =>
        "![" + AltText(name) + "](" + AttachmentScheme + id.ToString("D") + ")\n";

    /// <summary>
    /// How many bytes of UTF-8 the image reference lines for <paramref name="images"/> take ahead
    /// of the handoff in a pushed body, with the blank line after them; zero for none. A source
    /// cuts its own text to the body's bound less this, so the exchange never cuts it again and
    /// whatever line the source ends it with stays the last.
    /// </summary>
    public static int ReferenceBytes(IReadOnlyList<NotificationImage>? images) =>
        images is not { Count: > 0 }
            ? 0
            : images.Sum(image => System.Text.Encoding.UTF8.GetByteCount(ReferenceLine(image.Name, Guid.Empty))) + 1;

    /// <summary>Whether <paramref name="name"/> is a name a notification takes: trimmed, one line
    /// (<see cref="NotificationText.IsOneLine"/>) of 1 to <see cref="MaxNameLength"/> characters.
    /// A file system takes more — a line separator (U+2028) is legal on NTFS — so a source checks
    /// a file's name with this before it names the file.</summary>
    public static bool IsAllowedName(string? name) =>
        name?.Trim() is { Length: > 0 and <= MaxNameLength } trimmed && NotificationText.IsOneLine(trimmed);

    /// <summary>Whether <paramref name="contentType"/> is one of <see cref="ContentTypes"/>.</summary>
    public static bool IsAllowedType(string? contentType) =>
        contentType is not null && ContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase);
}
