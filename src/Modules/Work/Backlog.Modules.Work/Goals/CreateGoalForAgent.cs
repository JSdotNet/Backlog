using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>create_goal</c>: an agent sets a goal through the screens' <see cref="CreateGoal"/>
/// (.devbook/domain/work/features.goals.md#setting-a-goal), so no tool changes a task, a plan or a
/// pull request (local ADR 0097 §2). A refusal is an <see cref="ModelContextProtocol.McpException"/>.
/// </summary>
public static class CreateGoalForAgent
{
    [OutsideUnitOfWork("Sets the goal through the CreateGoal handler, whose command runs in its own unit of work.")]
    public sealed record Command(string Title, DateOnly? DueDate = null, string? Outcome = null);

    public sealed class Handler(ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>> create)
        : ICommandHandler<Command, GoalPayload>
    {
        public async Task<GoalPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var created = await create.Handle(new CreateGoal.Command(command.Title, command.Outcome, command.DueDate), cancellationToken).ConfigureAwait(false);

            return GoalPayload.From(created.ValueOrThrow().Goal);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, GoalPayload> handler)
    {
        public const string Name = "create_goal";

        [McpServerTool(Name = Name, Title = "Set a goal", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Sets a new goal, holding nothing yet; attach its work with attach_to_goal. Refused without a title "
            + "(work.goal.has-a-title) or with an outcome of more than one line (work.goal.outcome-is-one-line). "
            + "Calling it twice sets two goals.")]
        public Task<GoalPayload> CreateAsync(
            [Description("What the goal is, e.g. \"Local development\".")]
            string title,
            [Description("Optional. The day it should be reached by, as yyyy-MM-dd; without one the goal is due on "
                + "the last day of the current iteration.")]
            DateOnly? dueDate = null,
            [Description("Optional. One line saying what is true once the goal is reached.")]
            string? outcome = null,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(title, dueDate, outcome), cancellationToken);
    }
}
