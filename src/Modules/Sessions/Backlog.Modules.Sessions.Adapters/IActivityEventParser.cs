namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// One agent's event file, folded a line at a time into the <see cref="ActivityEvent"/>s
/// it records.
/// <para>
/// A fold, as <see cref="Backlog.Infrastructure.Claude.Transcripts.ClaudeTranscriptFactsParser"/>
/// is, so <see cref="ResumableFileMemory{TFold, TValue}"/> can resume a growing file;
/// <see cref="ILineFold{TSelf}.Clone"/> makes that safe.
/// </para>
/// <para>
/// Events are kept, not runs: a later line can carry an earlier timestamp, so
/// <see cref="AgentActivityRuns.Fold"/> folds the whole list again rather than continuing.
/// </para>
/// </summary>
internal interface IActivityEventParser : ILineFold<IActivityEventParser>
{
    /// <summary>Every event the lines folded so far record, in the order the file holds
    /// them.</summary>
    IReadOnlyList<ActivityEvent> Events { get; }
}
