namespace Backlog.Modules.Capture.Abstractions.Services;

/// <summary>
/// What the run remembers per monitored target: that it has had its first look, and the capture ids
/// of the entries passed over there. It does not hold what was delivered; delivery decides by id
/// what is already known.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/context.md#capture-sources</remarks>
public interface ICaptureTargetLedger
{
    /// <summary>The capture ids passed over at this target, or null when the
    /// run has never had an entry from it — which is what makes the next run
    /// its first look.</summary>
    IReadOnlySet<Guid>? PassedOverAt(CaptureSourceKind kind, string target);

    /// <summary>Replaces what is kept for this target with the whole set the
    /// run hands over. Never throws: a ledger that could not be saved costs a
    /// second first look, not the run.</summary>
    void Record(CaptureSourceKind kind, string target, IReadOnlyCollection<Guid> passedOver);
}
