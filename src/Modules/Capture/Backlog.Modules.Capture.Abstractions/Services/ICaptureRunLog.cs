using Backlog.Modules.Capture.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Capture.Abstractions.Services;

/// <summary>
/// What past runs said, per source: when each source was last looked at, what that run found, and
/// the runs before it. The run writes it and the Sources panel reads it; the run never reads it back.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/context.md#capture-sources</remarks>
public interface ICaptureRunLog
{
    /// <summary>Raised after a run is written down, so a panel showing the
    /// sources can redraw its last-run lines.</summary>
    event Action? Changed;

    /// <summary>The most recent run that looked at this source, or null when
    /// none has. A source switched off for a run is not in that run, so its
    /// last line stays the one from when it was on.</summary>
    CaptureRunLogEntry? LastRunFor(CaptureSourceKind kind);

    /// <summary>Every kept run that looked at this source, newest first. Empty
    /// when none has. How many are kept is the adapter's bound.</summary>
    IReadOnlyList<CaptureRunLogEntry> EntriesFor(CaptureSourceKind kind);

    /// <summary>Writes a run down, one entry per source it looked at. Never
    /// throws: a run that happened is a run that happened, and a log that
    /// could not be saved for next time is not a reason to report the run as
    /// failed.</summary>
    void Record(CaptureRunResultDto run);
}
