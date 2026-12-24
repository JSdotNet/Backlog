using System.ComponentModel;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>set_kill_switch</c>: the person's stop or release of every orchestrating agent (local ADR
/// 0094 §20), through the herdr mods' grant. No dispatcher tool sets it.
/// </summary>
public static class SetKillSwitch
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(bool On, string? SessionId = null);

    /// <summary>Writes the kill switch and reads the limits back.</summary>
    /// <param name="store">What the person set.</param>
    /// <param name="reader">The limits as they stand.</param>
    public sealed class Handler(IAgentLimitStore store, IAgentLimitsReader reader) : ICommandHandler<Command, AgentLimitsPayload>
    {
        public async Task<AgentLimitsPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            await store.SetKillSwitchAsync(command.On, cancellationToken).ConfigureAwait(false);

            return AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, AgentLimitsPayload> handler)
    {
        public const string Name = "set_kill_switch";

        [McpServerTool(Name = Name, Title = "Stop or release every orchestrating agent", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Turns the kill switch on (on: true) or off (on: false). While it is on, the orchestrator and every project "
            + "manager stop at their next check-in and no session request can be claimed; running sessions finish their "
            + "turn. Answers the limits read back after the write. Idempotent.")]
        public Task<AgentLimitsPayload> SetKillSwitchAsync(
            [Description("true to stop every orchestrating agent, false to release them.")]
            bool on,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(on, sessionId), cancellationToken);
    }
}
