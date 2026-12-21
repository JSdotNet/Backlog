using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>unlink_from_impediment</c>: a session unlinks one item from an impediment through the screens'
/// <see cref="ReleaseItem"/>. The repository is passed on as given.
/// </summary>
public static class UnlinkFromImpediment
{
    [OutsideUnitOfWork("Unlinks through the ReleaseItem handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, string? PlanTag, Guid? TaskId, string? Repository, int? Number);

    /// <param name="repositories">Resolves a pull request's repository, never registers one.</param>
    public sealed class Handler(
        IRepositoryDirectory repositories,
        ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>> release)
        : ICommandHandler<Command, ImpedimentPayload>
    {
        public async Task<ImpedimentPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var item = GoalWire.HeldBackItem(repositories, command.PlanTag, command.TaskId, command.Repository, command.Number, registeredOnly: false);

            var unlinked = await release.Handle(new ReleaseItem.Command(command.Id, item), cancellationToken).ConfigureAwait(false);

            return ImpedimentPayload.From(unlinked.ValueOrThrow().Impediment);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ImpedimentPayload> handler)
    {
        public const string Name = "unlink_from_impediment";

        [McpServerTool(Name = Name, Title = "Unlink work from an impediment", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Unlinks one task, pull request or plan from an impediment. Name exactly one: taskId, or planTag, or "
            + "repository and number together. Unlinking what it does not hold back changes nothing and is answered "
            + "as the error work.impediment.release-of-nothing-changes-nothing; neither the state nor the history moves. The task, plan or pull request itself is never changed.")]
        public Task<ImpedimentPayload> UnlinkAsync(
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
