using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// <c>raise_impediment</c>: a session raises an impediment beside <c>set_blocked</c>
/// (.devbook/domain/work/features.goals.md#impediments-for-agents, local ADR 0097 §5), through the
/// screens' <see cref="RaiseImpediment"/>.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.goals.md#requirement-a-tasks-blocked-mark-changes-no-impediment</remarks>
public static class RaiseImpedimentForAgent
{
    [OutsideUnitOfWork("Raises the impediment through the RaiseImpediment handler, whose command runs in its own unit of work.")]
    public sealed record Command(
        string Title,
        IReadOnlyList<Guid>? HoldsBack = null,
        IReadOnlyList<ImpedimentPullRequestArgument>? PullRequests = null,
        IReadOnlyList<string>? PlanTags = null,
        string? Note = null);

    /// <param name="repositories">Resolves a pull request's repository, never registers one.</param>
    public sealed class Handler(
        IRepositoryDirectory repositories,
        ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>> raise)
        : ICommandHandler<Command, ImpedimentPayload>
    {
        public async Task<ImpedimentPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Resolved before the impediment is raised, so a repository nobody registered raises nothing.
            List<HeldBackItemDto> items =
            [
                .. (command.HoldsBack ?? []).Select(HeldBackItemDto.ForTask),
                .. (command.PullRequests ?? []).Select(pull => HeldBackItemDto.ForPullRequest(
                    ItemSelector.Repository(repositories, pull.Repository ?? string.Empty, registeredOnly: true),
                    pull.Number)),
                .. (command.PlanTags ?? []).Select(tag => HeldBackItemDto.ForPlan(tag?.Trim() ?? string.Empty)),
            ];

            var raised = await raise.Handle(new RaiseImpediment.Command(command.Title, items, command.Note), cancellationToken).ConfigureAwait(false);

            return ImpedimentPayload.From(raised.ValueOrThrow().Impediment);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ImpedimentPayload> handler)
    {
        public const string Name = "raise_impediment";

        [McpServerTool(Name = Name, Title = "Raise an impediment", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Raises a New impediment: something outside the backlog that holds work back, tracked until it is resolved. "
            + "Name what it holds back: tasks by id, pull requests by repository and number, plans by tag. Marking a task "
            + "blocked with set_blocked raises no impediment, so raise one here whenever something outside the backlog is "
            + "in the way. Calling it twice raises two.")]
        public Task<ImpedimentPayload> RaiseAsync(
            [Description("What is in the way, e.g. \"Bank sample files missing\".")]
            string title,
            [Description("The ids of the backlog entries it holds back, as GUIDs. May be empty.")]
            Guid[]? holdsBack = null,
            [Description("The pull requests it holds back, each by its repository in owner/name form and its number. May be empty.")]
            ImpedimentPullRequestArgument[]? pullRequests = null,
            [Description("The plans it holds back, each by its tag, with or without its + sigil. May be empty.")]
            string[]? planTags = null,
            [Description("An optional note.")]
            string? note = null,
            [Description(GoalWire.SessionIdDescription)]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(title, holdsBack, pullRequests, planTags, note), cancellationToken);
    }
}
