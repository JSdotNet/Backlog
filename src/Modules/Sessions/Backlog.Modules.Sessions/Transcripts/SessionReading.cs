using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// One reader's answer: the sessions it will describe, and how many it found.
/// <para>
/// The count is separate from the list because the two differ by design — a reader
/// stops at <see cref="AgentSessionLimits.PerAgent"/> — and a reader that returned
/// only the list would leave the surface unable to say what it dropped.
/// </para>
/// </summary>
internal sealed record SessionReading(IReadOnlyList<AgentSession> Sessions, int Discovered)
{
    internal static SessionReading None { get; } = new([], 0);

    /// <summary>How many of the sessions are open ones listed past the cap; see
    /// <see cref="AgentSessionCatalog.OpenBeyondCap"/>.</summary>
    internal int OpenBeyondCap { get; init; }
}
