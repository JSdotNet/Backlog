using System.ComponentModel;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>set_dispatch_paused</c>: pauses or resumes the session request queue as a whole, the way
/// the app's own Pause and Resume action does (local ADR 0094 §4). For the herdr mods' grant alone
/// (<c>herdr:mods</c>, local ADR 0093 §11) — a dispatcher holding <c>sessions:dispatch</c> still
/// only reads the paused state and is refused a claim while it holds.
/// </summary>
public static class SetDispatchPaused
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(bool Paused, string? SessionId = null);

    /// <summary>Writes the paused state and reads it back.</summary>
    /// <param name="queue">This machine's session request queue.</param>
    public sealed class Handler(ISessionRequestStore queue) : ICommandHandler<Command, DispatchPausedPayload>
    {
        public async Task<DispatchPausedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            await queue.SetPausedAsync(command.Paused, cancellationToken).ConfigureAwait(false);

            return new DispatchPausedPayload(await queue.IsPausedAsync(cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DispatchPausedPayload> handler)
    {
        public const string Name = "set_dispatch_paused";

        [McpServerTool(Name = Name, Title = "Pause or resume the session queue", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Pauses (paused: true) or resumes (paused: false) this machine's session request queue as a whole, as the "
            + "app's own Pause and Resume action does. A pause holds every request where it is, refuses every claim and "
            + "revokes no claim already held. Answers the queue's paused state read back after the write. Idempotent.")]
        public Task<DispatchPausedPayload> SetDispatchPausedAsync(
            [Description("true to pause the queue, false to resume it.")]
            bool paused,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(paused, sessionId), cancellationToken);
    }
}
