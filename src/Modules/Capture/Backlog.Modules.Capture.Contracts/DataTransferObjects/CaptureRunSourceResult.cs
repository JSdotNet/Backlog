namespace Backlog.Modules.Capture.Contracts.DataTransferObjects;

/// <summary>What one source had to say for itself after a run, one line of
/// <see cref="RunCapture.Response"/>.</summary>
/// <param name="Kind">Which source.</param>
/// <param name="NewItems">How many captures it produced. Zero is an ordinary
/// answer, not a failure.</param>
/// <param name="Message">One line for the reader — what happened, or why
/// nothing did. Always written, because a source that says nothing is one the
/// reader cannot tell from one that was skipped.</param>
public sealed record CaptureRunSourceResult(CaptureSourceKind Kind, int NewItems, string Message);
