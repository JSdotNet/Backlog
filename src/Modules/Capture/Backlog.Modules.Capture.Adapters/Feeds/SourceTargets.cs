using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.Feeds;

/// <summary>
/// The loop both adapters share: every target of a source in turn, what each found gathered up, and a
/// target's failure written as a note on the source's line rather than thrown. Only the reader's own
/// cancellation leaves this loop as an exception, so one dead target never hides the others.
/// </summary>
internal static class SourceTargets
{
    public static async Task<CaptureSourceFindings> ReadAllAsync(
        MonitoredSource source,
        Func<string, CancellationToken, Task<TargetReading>> readTarget,
        CancellationToken cancellationToken)
    {
        var entries = new List<CapturedEntry>();
        var notes = new List<string>();

        foreach (var target in source.Targets)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(target)) continue;

            var trimmed = target.Trim();

            try
            {
                var reading = await readTarget(trimmed, cancellationToken).ConfigureAwait(false);

                entries.AddRange(reading.Entries.Select(entry => entry with { Target = trimmed }));
                if (reading.Note is { } note) notes.Add($"{trimmed}: {note}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The same rule the run applies one level up, per target
                // instead of per source: written down, not thrown.
                notes.Add($"{trimmed}: {ex.Message.TrimEnd('.')}");
            }
        }

        return new CaptureSourceFindings(entries, notes);
    }

}

/// <summary>What one target gave: its entries, and a remark when there is
/// one — a page with no feed, a channel with no id, or a feed that broke off
/// after the entries it did give.</summary>
internal sealed record TargetReading(IReadOnlyList<CapturedEntry> Entries, string? Note = null)
{
    public static TargetReading Remark(string note) => new([], note);
}
