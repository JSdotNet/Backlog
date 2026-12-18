namespace Backlog.UI.Components.Badges;

/// <summary>
/// The content kinds <see cref="CaptureKindMarker"/> can draw, as slugs because the library
/// depends on no module; a consumer maps its own enum onto them, and tests on each side
/// name the same values. An unrecognised value draws no glyph, so the caller shows the word.
/// </summary>
public static class CaptureKinds
{
    /// <summary>Every kind the marker draws, in the order a reader meets them:
    /// the plain thought first and the note and meeting kept beside it, then the
    /// things a link can turn out to be, then the things that arrive as files or
    /// from a machine.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "text",
        "note",
        "meeting",
        "article",
        "link",
        "youtube",
        "image",
        "document",
        "email",
        "code",
        "voice",
        "claude-artifact"
    ];

    private static readonly HashSet<string> Known = new(All, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the marker has a glyph for this value. Nothing in,
    /// false — a missing kind is not a kind nobody drew.</summary>
    public static bool IsRecognised(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Known.Contains(value.Trim());

    /// <summary>The value as the lookup and the class modifier spell it.</summary>
    public static string Normalise(string value) => value.Trim().ToLowerInvariant();

    /// <summary>The kind as a reader reads it. The library keeps a label beside
    /// each slug so a caller that has nothing else to print — a storybook, a
    /// tooltip — never has to invent one.</summary>
    public static string Label(string value) => Normalise(value) switch
    {
        "text" => "Text",
        "note" => "Note",
        "meeting" => "Meeting",
        "article" => "Article",
        "link" => "Link",
        "youtube" => "YouTube",
        "image" => "Image",
        "document" => "Document",
        "email" => "Email",
        "code" => "Code",
        "voice" => "Voice memo",
        "claude-artifact" => "Claude artifact",
        _ => value.Trim()
    };
}
