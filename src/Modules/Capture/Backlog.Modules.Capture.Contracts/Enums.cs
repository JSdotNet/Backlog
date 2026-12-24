namespace Backlog.Modules.Capture.Contracts;

/// <summary>
/// Where a capture came from, every value of the domain's enum; which ones can be monitored is
/// <see cref="CaptureSourceKinds.Monitorable"/>'s answer.
/// </summary>
/// <remarks>
/// A kind is appended, never slotted in, so no member's number moves.
/// Term: .devbook/domain/capture/domain.md#capture-source
/// </remarks>
public enum CaptureSourceKind
{
    /// <summary>Quick entry from the mobile app.</summary>
    Mobile,

    /// <summary>A new video on a channel the reader watches.</summary>
    YouTube,

    /// <summary>A change on a page the reader watches.</summary>
    Website,

    /// <summary>A newsletter or summary from a mailbox.</summary>
    Email,

    /// <summary>Content clipped from the browser.</summary>
    WebClipper,

    /// <summary>Content captured from an agent's coding session.</summary>
    Ide,

    /// <summary>Typed straight into the Inbox.</summary>
    Manual,

    /// <summary>Brought in from another tool through an import manifest
    /// (local ADR 0100). Run on demand with a file, never polled, so it is not
    /// <see cref="CaptureSourceKinds.Monitorable"/>.</summary>
    Import,

    /// <summary>A new edition read off an event page the reader watches. Offered
    /// only while the Events area is on — whether it is, is
    /// <c>ICaptureSourceAvailability</c>'s answer.</summary>
    EventPage
}

/// <summary>
/// The spellings the vocabulary is written in, and the subset a person can switch on.
/// </summary>
/// <remarks>
/// The slugs are also the raw strings the Inbox's <c>InboxSource.Channel</c> carries; Inbox may not
/// reference this project, so a test, not a type, keeps the two the same.
/// </remarks>
public static class CaptureSourceKinds
{
    /// <summary>The sources that poll: something the reader points at and
    /// waits on. The rest arrive on their own — a share sheet, a clipper, an
    /// agent session — and have nothing to watch. The event page sits beside the website
    /// it is a kind of. Whether one of these is offered on this device right
    /// now is a separate question, <c>ICaptureSourceAvailability</c>'s.</summary>
    public static IReadOnlyList<CaptureSourceKind> Monitorable { get; } =
        [CaptureSourceKind.YouTube, CaptureSourceKind.Website, CaptureSourceKind.EventPage, CaptureSourceKind.Email];

    /// <summary>The kind in the domain's own lower-case spelling — what the
    /// settings file and the Inbox badge both carry.</summary>
    public static string Slug(CaptureSourceKind kind) => kind switch
    {
        CaptureSourceKind.Mobile => "mobile",
        CaptureSourceKind.YouTube => "youtube",
        CaptureSourceKind.Website => "website",
        CaptureSourceKind.Email => "email",
        CaptureSourceKind.WebClipper => "web_clipper",
        CaptureSourceKind.Ide => "ide",
        CaptureSourceKind.Manual => "manual",
        CaptureSourceKind.Import => "import",
        CaptureSourceKind.EventPage => "event_page",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a capture source.")
    };

    /// <summary>The kind as a reader reads it — the same words the Inbox prints
    /// beside its source badge.</summary>
    public static string Label(CaptureSourceKind kind) => kind switch
    {
        CaptureSourceKind.Mobile => "Mobile",
        CaptureSourceKind.YouTube => "YouTube",
        CaptureSourceKind.Website => "Website",
        CaptureSourceKind.Email => "Email",
        CaptureSourceKind.WebClipper => "Web clipper",
        CaptureSourceKind.Ide => "IDE",
        CaptureSourceKind.Manual => "Manual",
        CaptureSourceKind.Import => "Import",
        CaptureSourceKind.EventPage => "Event page",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a capture source.")
    };

    /// <summary>Reads a slug back. False for anything that is not one, so a
    /// hand-edited file can be dropped rather than guessed at.</summary>
    public static bool TryParse(string? slug, out CaptureSourceKind kind)
    {
        foreach (var candidate in Enum.GetValues<CaptureSourceKind>())
        {
            if (string.Equals(Slug(candidate), slug, StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }
}
