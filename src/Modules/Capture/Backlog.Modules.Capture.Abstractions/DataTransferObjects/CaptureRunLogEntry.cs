namespace Backlog.Modules.Capture.Abstractions.DataTransferObjects;

/// <summary>
/// One source's line from one past run, as the log keeps it: <see cref="CaptureRunSourceResult"/> with
/// the run's time in place of the kind, since the log is read per source.
/// </summary>
/// <param name="RanAt">When the run happened.</param>
/// <param name="NewItems">How many captures the source produced in that run.</param>
/// <param name="Message">The source's line from that run, per-target remarks
/// included.</param>
public sealed record CaptureRunLogEntry(DateTimeOffset RanAt, int NewItems, string Message);
