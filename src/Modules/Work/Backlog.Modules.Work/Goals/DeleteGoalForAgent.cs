using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>delete_goal</c>: an agent deletes a goal through the screens' <see cref="DeleteGoal"/>. The
/// plans, tasks and pull requests it held are unchanged.
/// </summary>
public static class DeleteGoalForAgent
{
    [OutsideUnitOfWork("Deletes the goal through the DeleteGoal handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id);

    /// <summary>The goal <c>delete_goal</c> deleted.</summary>
    public sealed record Response(Guid Id);

    public sealed class Handler(ICommandHandler<DeleteGoal.Command, Result> delete)
        : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var deleted = await delete.Handle(new DeleteGoal.Command(command.Id), cancellationToken).ConfigureAwait(false);

            if (deleted is Failure { Error: var failed }) throw McpFailure.From(failed);

            return new Response(command.Id);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "delete_goal";

        [McpServerTool(Name = Name, Title = "Delete a goal", ReadOnly = false, Idempotent = false, Destructive = true, OpenWorld = false)]
        [Description(
            "Deletes a goal and its attachments. The plans, tasks and pull requests it held are unchanged and belong to "
            + "no goal from then on. Refused for an unknown goal (work.goal_not_found).")]
        public Task<Response> DeleteAsync(
            [Description("The goal's id, as a GUID.")]
            Guid id,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id), cancellationToken);
    }
}
