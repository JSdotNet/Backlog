using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>attach_to_goal</c>: an agent attaches one plan, task or pull request through the screens'
/// <see cref="AttachToGoal"/>. A repository the registry does not know is refused before the goal is
/// asked (<see cref="ItemSelector"/>).
/// </summary>
public static class AttachToGoalForAgent
{
    [OutsideUnitOfWork("Attaches through the AttachToGoal handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid GoalId, string? PlanTag, Guid? TaskId, string? Repository, int? Number, bool MoveFromOtherGoal);

    /// <param name="repositories">Resolves a pull request's repository, never registers one.</param>
    public sealed class Handler(
        IRepositoryDirectory repositories,
        ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>> attach)
        : ICommandHandler<Command, GoalPayload>
    {
        public async Task<GoalPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var item = GoalWire.GoalItem(repositories, command.PlanTag, command.TaskId, command.Repository, command.Number, registeredOnly: true);

            var attached = await attach.Handle(new AttachToGoal.Command(command.GoalId, item, command.MoveFromOtherGoal), cancellationToken).ConfigureAwait(false);

            return GoalPayload.From(attached.ValueOrThrow().Goal);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, GoalPayload> handler)
    {
        public const string Name = "attach_to_goal";

        [McpServerTool(Name = Name, Title = "Attach work to a goal", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Attaches one plan, task or pull request to a goal. Name exactly one: planTag, or taskId, or repository and "
            + "number together. Attaching what the goal already holds changes nothing. An item another goal holds is "
            + "refused, naming that goal (work.goal.item-belongs-to-one-goal), unless moveFromOtherGoal is true: then it leaves "
            + "that goal and joins this one. The task, plan or pull request itself is never changed.")]
        public Task<GoalPayload> AttachAsync(
            [Description("The goal's id, as a GUID.")]
            Guid goalId,
            [Description(GoalWire.GoalPlanTagDescription)]
            string? planTag = null,
            [Description(GoalWire.TaskIdDescription)]
            Guid? taskId = null,
            [Description(GoalWire.GoalRepositoryDescription)]
            string? repository = null,
            [Description(GoalWire.NumberDescription)]
            int? number = null,
            [Description("Move the item from the goal that holds it now. Without it, an item in another goal is refused.")]
            bool moveFromOtherGoal = false,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(goalId, planTag, taskId, repository, number, moveFromOtherGoal), cancellationToken);
    }
}
