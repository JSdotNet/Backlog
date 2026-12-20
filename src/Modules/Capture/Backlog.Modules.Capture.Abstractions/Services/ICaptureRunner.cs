using Backlog.Modules.Capture.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Capture.Abstractions.Services;

/// <summary>
/// The one thing a host may ask Capture to do: look at every enabled source now. It never throws for
/// a source that could not be read; each source answers for itself in the result.
/// </summary>
/// <remarks>Feature: .devbook/domain/capture/features.md#run-capture-now</remarks>
public interface ICaptureRunner
{
    Task<CaptureRunResultDto> RunAsync(CancellationToken cancellationToken = default);

    /// <summary>Imports one manifest file (local ADR 0100) through the same run:
    /// one <see cref="CaptureSourceKind.Import"/> line in the result, written to
    /// the run log like any source's. A file that cannot be read, or items that
    /// cannot, are that line's notes — never a throw.</summary>
    Task<CaptureRunResultDto> ImportAsync(string manifestPath, CancellationToken cancellationToken = default);
}
