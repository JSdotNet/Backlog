using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>link_to_impediment</c>: a session links one item an impediment holds back through the screens'
/// <see cref="HoldBackItem"/>. A repository the registry does not know is refused before the
/// impediment is asked (<see cref="ItemSelector"/>).
/// </summary>
public static class LinkToImpediment
{
    [OutsideUnitOfWork("Links through the HoldBackItem handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string? PlanTag, Guid? TaskId, string? Repository, int? Number);

    /// <param name="repositories">Resolves a pull request's repository, never registers one.</param>
    public sealed class Handler(
        IRepositoryDirectory repositories,
        ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>> holdBack)
        : ICommandHandler<Command, ImpedimentPayload>
    {
        public async Task<ImpedimentPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var item = GoalWire.HeldBackItem(repositories, command.PlanTag, command.TaskId, command.Repository, command.Number, registeredOnly: true);

            var linked = await holdBack.Handle(new HoldBackItem.Command(command.Id, item), cancellationToken).ConfigureAwait(false);

            return ImpedimentPayload.From(linked.ValueOrThrow().Impediment);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ImpedimentPayload> handler)
    {
        public const string Name = "link_to_impediment";

        [McpServerTool(Name = Name, Title = "Link work an impediment holds back", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Links one task, pull request or plan an impediment holds back. Name exactly one: taskId, or planTag, or "
            + "repository and number together; a number without its repository is refused (selector.incomplete). "
            + "Linking what it already holds back changes nothing, and neither the state nor the history moves. The "
            + "task, plan or pull request itself is never changed.")]
        public Task<ImpedimentPayload> LinkAsync(
            [Description("The impediment's id, as a GUID.")]
            Guid id,
            [Description(GoalWire.ImpedimentPlanTagDescription)]
            string? planTag = null,
            [Description(GoalWire.TaskIdDescription)]
            Guid? taskId = null,
            [Description(GoalWire.ImpedimentRepositoryDescription)]
            string? repository = null,
            [Description(GoalWire.NumberDescription)]
            int? number = null,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, planTag, taskId, repository, number), cancellationToken);
    }
}
