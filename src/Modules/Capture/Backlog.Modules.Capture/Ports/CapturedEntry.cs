namespace Backlog.Modules.Capture.Ports;

/// <summary>
/// One entry an adapter found at a source, fetched and normalised; the run decides what to do with it.
/// </summary>
/// <param name="ExternalId">The entry's stable identity at the source (an Atom <c>&lt;id&gt;</c>, an RSS
/// <c>&lt;guid&gt;</c>, else the link), never the title; the capture id is derived from it.</param>
/// <param name="Title">The Inbox row's title; an entry with none is dropped by the run.</param>
/// <param name="Url">Where the entry lives, for the item's source link.</param>
/// <param name="BodyMd">What the source offered beneath the title, or null.</param>
/// <param name="PublishedAt">When the source says the entry appeared; null stamps the capture with now.</param>
/// <param name="Facts">What the source said beyond the text; null for a feed.</param>
public sealed record CapturedEntry(
    string ExternalId,
    string Title,
    string? Url,
    string? BodyMd,
    DateTimeOffset? PublishedAt,
    CaptureFacts? Facts = null)
{
    /// <summary>The monitored target the entry was read from, as the reader
    /// typed it. What the run's first look and its per-run limit count by;
    /// null for an import, which is taken whole because it was asked for.</summary>
    public string? Target { get; init; }
}

/// <summary>
/// The capture facts a source states beside an item's text (an import manifest, local ADR 0100, or an
/// event page on <see cref="Event"/>), carried through the run untouched.
/// </summary>
/// <param name="ContentKind">The content kind's slug, or null to let the receiving side read it off the capture.</param>
/// <param name="Tags">Tag names, bare. Empty for none.</param>
/// <param name="Person">Who shared it, bare or with its <c>@</c>, or null.</param>
/// <param name="List">The name (not id) of the list to file it in, or null for unfiled; an unknown name lands unfiled.</param>
public sealed record CaptureFacts(
    string? ContentKind,
    IReadOnlyList<string> Tags,
    string? Person,
    string? List)
{
    /// <summary>What an event page read about the edition; null for every other source.</summary>
    public CaptureEventFacts? Event { get; init; }
}
