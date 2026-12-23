using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>detach_from_goal</c>: an agent detaches one plan, task or pull request through the screens'
/// <see cref="DetachFromGoal"/>. The repository is passed on as given, so work filed under one the
/// registry has since forgotten can still be detached.
/// </summary>
public static class DetachFromGoalForAgent
{
    [OutsideUnitOfWork("Detaches through the DetachFromGoal handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid GoalId, string? PlanTag, Guid? TaskId, string? Repository, int? Number);

    /// <param name="repositories">Resolves a pull request's repository, never registers one.</param>
    public sealed class Handler(
        IRepositoryDirectory repositories,
        ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>> detach)
        : ICommandHandler<Command, GoalPayload>
    {
        public async Task<GoalPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var item = GoalWire.GoalItem(repositories, command.PlanTag, command.TaskId, command.Repository, command.Number, registeredOnly: false);

            var detached = await detach.Handle(new DetachFromGoal.Command(command.GoalId, item), cancellationToken).ConfigureAwait(false);

            return GoalPayload.From(detached.ValueOrThrow().Goal);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, GoalPayload> handler)
    {
        public const string Name = "detach_from_goal";

        [McpServerTool(Name = Name, Title = "Detach work from a goal", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Detaches one plan, task or pull request from a goal. Name exactly one: planTag, or taskId, or repository "
            + "and number together. Detaching what the goal does not hold changes nothing and is answered as the error "
            + "work.goal.detach-of-nothing-changes-nothing. The task, plan or pull request itself is never changed.")]
        public Task<GoalPayload> DetachAsync(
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
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(goalId, planTag, taskId, repository, number), cancellationToken);
    }
}
