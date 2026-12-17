namespace Backlog.Modules.Capture.Ports;

/// <summary>
/// What an adapter has to say after looking at one source's targets: the
/// entries it found, and the remarks the reader should see beside them.
/// </summary>
/// <param name="Entries">Every entry currently at every target, new or not; the run decides what is new, by id.</param>
/// <param name="Notes">Per-target remarks worth a line on screen (no feed, a timed-out fetch); a target
/// that went fine says nothing.</param>
public sealed record CaptureSourceFindings(IReadOnlyList<CapturedEntry> Entries, IReadOnlyList<string> Notes)
{
    /// <summary>What the source's line opens with, when the kind's own label
    /// says too little — an import names the tool its manifest came from,
    /// <c>Import (microsoft-todo)</c>. Null for the kind's label.</summary>
    public string? Label { get; init; }

    /// <summary>Nothing found and nothing to say.</summary>
    public static CaptureSourceFindings Empty { get; } = new([], []);
}
