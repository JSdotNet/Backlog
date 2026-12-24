using Backlog.Modules.Capture.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Capture.Contracts;

/// <summary>
/// Look at every enabled source now, or at one import (local ADR 0085 §6, §7): the one use case a
/// host, the shell's Capture button and the Sources panel send. The module's
/// <c>RunCaptureHandler</c> runs it; a caller injects
/// <c>ICommandHandler&lt;RunCapture.Command, Result&lt;RunCapture.Response&gt;&gt;</c>.
/// </summary>
/// <remarks>Feature: .devbook/domain/capture/features.md#run-capture-now</remarks>
public static class RunCapture
{
    /// <summary>Look at every enabled source now — or, with <paramref name="Only"/>,
    /// at that one source and nothing else.</summary>
    /// <param name="Only">A source to run on its own, whatever the settings say:
    /// an import, which is run with a file rather than switched on and polled
    /// (local ADR 0100). Null for the Capture button's run, where which sources and
    /// what they point at is the settings port's answer at the moment the run
    /// starts.</param>
    [OutsideUnitOfWork("A run reads each source between the captures it files.")]
    public sealed record Command(MonitoredSource? Only = null)
    {
        /// <summary>Imports one manifest file (local ADR 0100) through the same run:
        /// one <see cref="CaptureSourceKind.Import"/> line in the result, written to
        /// the run log like any source's.</summary>
        public static Command Import(string manifestPath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
            return new Command(new MonitoredSource(CaptureSourceKind.Import, Enabled: true, Targets: [manifestPath]));
        }
    }

    /// <summary>
    /// What a run produced, per source and in total. The run always succeeds: a source that
    /// failed or has no adapter says so on its own line.
    /// </summary>
    /// <param name="Sources">One result per source the run looked at, in the order
    /// it looked. Empty when nothing was enabled.</param>
    /// <param name="RanAt">When the run happened.</param>
    public sealed record Response(IReadOnlyList<CaptureRunSourceResult> Sources, DateTimeOffset RanAt)
    {
        /// <summary>No source was switched on, so there was nothing to run. The
        /// shell reads this to point the reader at the settings rather than report
        /// an empty result as if it were one.</summary>
        public bool NothingEnabled => Sources.Count == 0;

        public int TotalNewItems => Sources.Sum(source => source.NewItems);
    }
}
