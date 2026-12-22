using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.ComponentModel;

using Backlog.Modules.Sessions.Contracts;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// <c>set_dispatch_paused</c>: pauses or resumes the session request queue as a whole, the way
/// the app's own Pause and Resume action does (local ADR 0094 §4). For the herdr mods' grant alone
/// (<c>herdr:mods</c>, local ADR 0093 §11) — a dispatcher holding <c>sessions:dispatch</c> still
/// only reads the paused state and is refused a claim while it holds.
/// <para>
/// Its own group (<see cref="SessionsMcpTools.QueueControl"/>) behind <c>session-requests</c>;
/// an instance per call, holding nothing between calls.
/// </para>
/// </summary>
/// <param name="queue">This machine's session request queue.</param>
[McpServerToolType]
public sealed class QueueControlTools(ISessionRequestStore queue)
{
    internal const string SetDispatchPaused = "set_dispatch_paused";

    [McpServerTool(Name = SetDispatchPaused, Title = "Pause or resume the session queue", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Pauses (paused: true) or resumes (paused: false) this machine's session request queue as a whole, as the "
        + "app's own Pause and Resume action does. A pause holds every request where it is, refuses every claim and "
        + "revokes no claim already held. Answers the queue's paused state read back after the write. Idempotent.")]
    public async Task<DispatchPausedPayload> SetDispatchPausedAsync(
        [Description("true to pause the queue, false to resume it.")]
        bool paused,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        await queue.SetPausedAsync(paused, cancellationToken).ConfigureAwait(false);

        return new DispatchPausedPayload(await queue.IsPausedAsync(cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>What <c>set_dispatch_paused</c> answers.</summary>
/// <param name="Paused">Whether the queue is paused, read back after the write.</param>
public sealed record DispatchPausedPayload(bool Paused);
