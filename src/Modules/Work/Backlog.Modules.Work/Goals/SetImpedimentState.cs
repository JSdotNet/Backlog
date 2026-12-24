using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>set_impediment_state</c>: a session moves an impediment through the screens'
/// <see cref="MoveImpediment"/>. A state that is not a token is refused as
/// <c>work.impediment_state_unknown</c> before the impediment is asked.
/// </summary>
public static class SetImpedimentState
{
    [OutsideUnitOfWork("Moves the impediment through the MoveImpediment handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string State, string? With = null);

    public sealed class Handler(ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>> move)
        : ICommandHandler<Command, ImpedimentPayload>
    {
        public async Task<ImpedimentPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (string.IsNullOrWhiteSpace(command.State) || !GoalWire.States.TryGetValue(command.State.Trim(), out var target))
            {
                throw McpFailure.From(JSdotNet.Results.Error.Validation(
                    "work.impediment_state_unknown",
                    $"'{command.State}' is not an impediment state. Use reported, escalated, being-handled or resolved."));
            }

            var moved = await move.Handle(new MoveImpediment.Command(command.Id, target, command.With), cancellationToken).ConfigureAwait(false);

            return ImpedimentPayload.From(moved.ValueOrThrow().Impediment);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ImpedimentPayload> handler)
    {
        public const string Name = "set_impediment_state";

        [McpServerTool(Name = Name, Title = "Move an impediment to another state", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Moves an impediment to reported, escalated, being-handled or resolved, as of today, and records who it is "
            + "with at that step. It moves forward only: new to reported, reported to escalated or being-handled, "
            + "escalated to being-handled; any open state may move to resolved. Every other move is refused, and a "
            + "resolved impediment stays resolved.")]
        public Task<ImpedimentPayload> SetStateAsync(
            [Description("The impediment's id, as a GUID.")]
            Guid id,
            [Description("The state to move to: reported, escalated, being-handled or resolved.")]
            string state,
            [Description("Who it is with at this step, in words, e.g. \"bank support\". Optional.")]
            string? with = null,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, state, with), cancellationToken);
    }
}
