using Backlog.Modules.Capture.Contracts;

namespace Backlog.Modules.Capture.Ports;

/// <summary>What the receiving side did with one capture. Three answers
/// rather than a bool, because the run counts only the first as new, and a
/// person reading the run's line deserves "already had it" to be different from
/// "nothing to keep".</summary>
public enum CaptureDeliveryOutcome
{
    /// <summary>A new item was made of it.</summary>
    Delivered,

    /// <summary>The id was already there. A re-run over the same feed, which
    /// is the ordinary case and costs nothing.</summary>
    AlreadyKnown,

    /// <summary>Nothing to make an item of — a capture with no title.</summary>
    Ignored,

    /// <summary>A new item was made of it, but the list its facts named does
    /// not exist, so it landed unfiled. Counted as new; the run's line says
    /// which list was missing, because the reader asked for it by name.</summary>
    DeliveredUnfiled
}

/// <summary>One capture as the run hands it over, with nothing about the source it was read from.</summary>
/// <param name="Id">Deterministic, from the source kind and the entry's own id
/// (<see cref="Features.RunCapture.CaptureIds"/>), so a re-read entry arrives under the same id.</param>
/// <param name="Kind">Where it came from.</param>
/// <param name="Title">The Inbox row's title.</param>
/// <param name="SourceUrl">Where it lives, when the source said.</param>
/// <param name="BodyMd">What the source offered beneath the title, or null.</param>
/// <param name="CapturedAt">When the entry appeared at the source, else when the run saw it.</param>
/// <param name="Facts">What the source said beyond the text, or null (every feed).</param>
public sealed record CaptureItem(
    Guid Id,
    CaptureSourceKind Kind,
    string Title,
    string? SourceUrl,
    string? BodyMd,
    DateTimeOffset CapturedAt,
    CaptureFacts? Facts = null);

/// <summary>
/// Where a capture goes once the run has made one.
/// <para>
/// A port declared here and answered in the module's <c>Inbox/</c> folder by an adapter
/// over the Inbox's published intake — Capture sees only the Inbox's contracts, and the Inbox
/// does not know Capture exists, so the join between them is an adapter's, owned by the
/// context that declares the port (local ADR 0085 §8). The run sees only the outcome.
/// </para>
/// </summary>
public interface ICaptureDelivery
{
    Task<CaptureDeliveryOutcome> DeliverAsync(CaptureItem item, CancellationToken cancellationToken = default);
}
