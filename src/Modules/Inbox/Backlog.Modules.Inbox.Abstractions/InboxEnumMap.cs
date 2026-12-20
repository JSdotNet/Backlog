using Backlog.SharedKernel;

namespace Backlog.Modules.Inbox.Abstractions;

/// <summary>
/// Maps the Inbox enums to and from the tokens the store and the wire carry (<c>unprocessed</c>,
/// <c>claude-artifact</c>, <c>web_clipper</c>), as Work's <c>EnumMap</c> does, through <see cref="WireTokenMap{TEnum}"/>.
/// An unknown status throws, as a status is a decision with no honest default; an unknown <em>kind</em> reads as
/// <see cref="ContentKind.Text"/> with the slug kept beside it (<see cref="ParseKind"/>), as a kind is only a reading.
/// </summary>
public static class InboxEnumMap
{
    /// <summary>The one channel a desktop-typed capture arrives through, and the
    /// value that says an item has no replica behind it.</summary>
    public const string ManualChannel = "manual";

    /// <summary>The slug of <see cref="ContentKind.Note"/>, which is also the kind
    /// token a note document carries on the task feed
    /// (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>).</summary>
    public const string NoteKind = "note";

    /// <summary>The slug of <see cref="ContentKind.Meeting"/>. A meeting's document
    /// carries the <see cref="NoteKind"/> type with this kind beside it
    /// (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>).</summary>
    public const string MeetingKind = "meeting";

    /// <summary>The slug of <see cref="ContentKind.Journal"/>. A journal's document
    /// carries the <see cref="NoteKind"/> type with this kind beside it, as a
    /// meeting's does (local ADR 0092 §15).</summary>
    public const string JournalKind = "journal";

    private static readonly WireTokenMap<InboxStatus> Statuses = new("inbox status", new Dictionary<InboxStatus, string>
    {
        [InboxStatus.Unprocessed] = "unprocessed",
        [InboxStatus.Triaged] = "triaged",
        [InboxStatus.Deferred] = "deferred",
        [InboxStatus.Archived] = "archived"
    });

    private static readonly WireTokenMap<ContentKind> Kinds = new("content kind", new Dictionary<ContentKind, string>
    {
        [ContentKind.Text] = "text",
        [ContentKind.Article] = "article",
        [ContentKind.Link] = "link",
        [ContentKind.YouTube] = "youtube",
        [ContentKind.Image] = "image",
        [ContentKind.Document] = "document",
        [ContentKind.Email] = "email",
        [ContentKind.Code] = "code",
        [ContentKind.Voice] = "voice",
        [ContentKind.ClaudeArtifact] = "claude-artifact",
        [ContentKind.Note] = NoteKind,
        [ContentKind.Meeting] = MeetingKind,
        [ContentKind.Journal] = JournalKind
    });

    private static readonly WireTokenMap<RoutingDomain> RoutingDomains = new(
        "routing domain",
        new Dictionary<RoutingDomain, string>
        {
            [RoutingDomain.Tasks] = "tasks",
            [RoutingDomain.Devbook] = "devbook",
            [RoutingDomain.Archive] = "archive",
            [RoutingDomain.Events] = "events"
        },
        // "secondbrain" reads as Devbook, so a stored row carrying that token is
        // read rather than thrown on.
        aliases: new Dictionary<string, RoutingDomain> { ["secondbrain"] = RoutingDomain.Devbook });

    public static string ToWire(InboxStatus value) => Statuses.ToWire(value);

    /// <summary>The slug a kind is stored and drawn as — identical to the
    /// shared component library's <c>CaptureKinds.All</c>, restated here because
    /// the module may not reference the library.</summary>
    public static string ToWire(ContentKind value) => Kinds.ToWire(value);

    public static string ToWire(RoutingDomain value) => RoutingDomains.ToWire(value);

    public static InboxStatus ParseStatus(string value) => Statuses.Parse(value);

    /// <summary>The kind a slug names, or <see cref="ContentKind.Text"/> when
    /// this build has no member for it. The caller keeps the raw slug beside the
    /// answer — see the class remarks for why an unknown kind is not an error.</summary>
    public static ContentKind ParseKind(string? value) => Kinds.Parse(value, fallback: ContentKind.Text);

    public static RoutingDomain ParseRoutingDomain(string value) => RoutingDomains.Parse(value);

    /// <summary>Whether a kind slug names a note, a meeting or a journal: the kinds that change
    /// after they are captured and travel as a <see cref="NoteKind"/> document,
    /// their tombstones included. Ordinal, as every token on the feed is compared.</summary>
    public static bool IsNoteKind(string? slug) =>
        string.Equals(slug, NoteKind, StringComparison.Ordinal)
        || string.Equals(slug, MeetingKind, StringComparison.Ordinal)
        || string.Equals(slug, JournalKind, StringComparison.Ordinal);

    /// <summary>
    /// The channel token an item is filed under, from whatever a client wrote as
    /// its capture source. The editor extension calls itself <c>vscode</c> and
    /// the domain calls that channel <c>ide</c>; every other known token is
    /// already the domain's word, and one nobody recognises is kept as written
    /// rather than folded into "unknown" — the raw value is the most honest
    /// thing the pane can show for it.
    /// </summary>
    public static string NormalizeChannel(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "unknown";

        return trimmed.ToLowerInvariant() switch
        {
            "vscode" => "ide",
            var known and ("mobile" or "youtube" or "website" or "event_page" or "email" or "web_clipper" or "ide" or "import" or ManualChannel) => known,
            _ => trimmed
        };
    }
}
