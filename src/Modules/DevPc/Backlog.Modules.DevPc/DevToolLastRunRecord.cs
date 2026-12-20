using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc;

/// <summary>
/// What a kept last tool run has to be: whole enough to show, and masked before
/// it reaches a folder that may be synced.
///
/// <para>The adapter's store reads and writes the file; whether a record read
/// back counts and what it hides on the way out are this context's rules
/// (local ADR 0085 §10).</para>
/// </summary>
public static class DevToolLastRunRecord
{
    /// <summary>
    /// <paramref name="run"/> with its transcript redacted by
    /// <see cref="DevToolOutput.RedactTranscript"/>: every value in
    /// <paramref name="secrets"/> and every secret shape a CLI is known to print.
    /// </summary>
    /// <param name="run">The run about to be kept.</param>
    /// <param name="secrets">Values to mask by value — this machine's MCP token
    /// when it has one.</param>
    public static DevToolLastRun Redacted(DevToolLastRun run, IEnumerable<string?> secrets)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(secrets);

        return run with { Transcript = DevToolOutput.RedactTranscript(run.Transcript, secrets) };
    }

    /// <summary>Whether a deserialized record carries everything a run has. A
    /// positional record fills a missing property with its default rather than
    /// refusing, so the parts nothing could stand in for are checked here.</summary>
    public static bool IsWhole(DevToolLastRun? run) =>
        run is { Steps: not null, Transcript: not null }
        && run.Steps.All(step => step is { Name: not null })
        && Enum.IsDefined(run.Kind)
        && Enum.IsDefined(run.Outcome);
}
