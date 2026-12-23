using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>update_goal</c>: an agent changes the fields it gives and keeps the rest.
/// <see cref="EditGoal"/> replaces all three, so the stored goal is read first and an omitted
/// field is sent back as it was; an empty outcome is a field given, and clears it.
/// </summary>
public static class UpdateGoal
{
    [OutsideUnitOfWork("Edits the goal through the EditGoal handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string? Title = null, string? Outcome = null, DateOnly? DueDate = null);

    public sealed class Handler(
        IQueryHandler<GetGoal.Query, Result<GoalDto>> get,
        ICommandHandler<EditGoal.Command, Result<EditGoal.Response>> edit)
        : ICommandHandler<Command, GoalPayload>
    {
        public async Task<GoalPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var stored = (await get.Handle(new GetGoal.Query(command.Id), cancellationToken).ConfigureAwait(false)).ValueOrThrow();

            var edited = await edit
                .Handle(new EditGoal.Command(command.Id, command.Title ?? stored.Title, command.Outcome ?? stored.Outcome, command.DueDate ?? stored.DueDate), cancellationToken)
                .ConfigureAwait(false);

            return GoalPayload.From(edited.ValueOrThrow().Goal);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, GoalPayload> handler)
    {
        public const string Name = "update_goal";

        [McpServerTool(Name = Name, Title = "Edit a goal", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Changes a goal's title, outcome or due date. Only the fields given change; an outcome given as an empty "
            + "string clears it. What the goal holds is unchanged. Refused for an unknown goal (work.goal_not_found), "
            + "a blank title (work.goal.has-a-title) or an outcome of more than one line "
            + "(work.goal.outcome-is-one-line).")]
        public Task<GoalPayload> UpdateAsync(
            [Description("The goal's id, as a GUID.")]
            Guid id,
            [Description("Optional. The new title.")]
            string? title = null,
            [Description("Optional. The new one-line outcome; an empty string clears it.")]
            string? outcome = null,
            [Description("Optional. The new due date, as yyyy-MM-dd.")]
            DateOnly? dueDate = null,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, title, outcome, dueDate), cancellationToken);
    }
}
