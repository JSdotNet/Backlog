namespace Backlog.UI.Components.Inputs;

/// <summary>One file on an <see cref="AttachmentStrip"/>, already described by the host.</summary>
/// <param name="Key">Stable across renders — the attachment's id.</param>
/// <param name="TypeLabel">What it is, as a person reads it: "PDF", "JPEG image".</param>
/// <param name="SizeLabel">How big: "2.4 MB".</param>
/// <param name="IsPicture">Drawn with a picture glyph rather than a page.</param>
/// <param name="Refusal">Why it will not be sent, in words, or null.</param>
/// <param name="IsAudio">A recording: drawn with a sound glyph even where it cannot play.</param>
/// <param name="Audio">Where to read it to play on the tile; null when not on this device.</param>
public sealed record AttachmentTile(
    string Key,
    string Name,
    string TypeLabel,
    string SizeLabel,
    bool IsPicture = false,
    string? Refusal = null,
    bool IsAudio = false,
    AudioSource? Audio = null);
