using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Capture.Ports;

/// <summary>
/// One source's monitor, one adapter per <see cref="Kind"/> in <c>Backlog.Modules.Capture.Adapters</c>:
/// it only fetches and normalises; deciding what is new and delivering are the run's.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/domain.md#source-adapter</remarks>
public interface ICaptureSourceAdapter
{
    /// <summary>Which source this adapter answers for.</summary>
    CaptureSourceKind Kind { get; }

    /// <summary>Looks at every one of the source's targets and reports what it
    /// found and what went wrong per target. One target failing is a note, not
    /// a throw; a throw is the adapter as a whole failing, and the run turns it
    /// into that source's message rather than letting it end the run.</summary>
    Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default);
}
