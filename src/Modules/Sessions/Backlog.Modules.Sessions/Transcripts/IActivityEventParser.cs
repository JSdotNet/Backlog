using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// One agent's event file, folded a line at a time into the <see cref="ActivityEvent"/>s it
/// records, so <see cref="ResumableFileMemory{TFold, TValue}"/> can resume a growing file.
/// Events are kept, not runs: a later line can carry an earlier timestamp, so
/// <see cref="AgentActivityRuns.Fold"/> folds the whole list again rather than continuing.
/// </summary>
internal interface IActivityEventParser : ILineFold<IActivityEventParser>
{
    /// <summary>Every event the lines folded so far record, in the order the file holds
    /// them.</summary>
    IReadOnlyList<ActivityEvent> Events { get; }
}
