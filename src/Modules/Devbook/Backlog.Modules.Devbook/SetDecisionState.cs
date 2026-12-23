using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Devbook;

/// <summary>
/// <c>devbook_set_state</c> (<c>devbook.decision@1</c>): a change proposal set back to draft, the one state set over MCP; every other state is refused (local ADR 0093 §18).
/// </summary>
public static class SetDecisionState
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string Repository, DevbookSubjectArgument Subject, string State, string? SessionId = null);

    /// <summary>Answers the command as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookSubjectStateStore subjects, IRepositoryDirectory repositories, IDevbookFolderSource folders) : ICommandHandler<Command, DevbookStatePayload>
    {
        public Task<DevbookStatePayload> Handle(Command command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(command));

        private DevbookStatePayload Answer(Command command)
        {
            ArgumentNullException.ThrowIfNull(command);

            var repository = command.Repository;
            var subject = command.Subject;
            var state = command.State;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: true);

            if (!notes.TryName(scope, subject, out var named, out var refused)) return refused;

            // Ordinal, as the rules compare a state: "DecisionNotes.Draft" is no state in any row.
            return string.Equals(state, DecisionNotes.Draft, StringComparison.Ordinal)
                ? DevbookStatePayload.Of(named, subjects.SetState(scope.Alias, named, state, DevbookLocalAuthor.AgentViaMcp))
                : DevbookStatePayload.Refusal(DevbookSubjectRefusal.BadState, DecisionNotes.DecisionsInTheAppMessage);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DevbookStatePayload> handler)
    {
        public const string Name = "devbook_set_state";

        // Idempotent: setting draft on a draft leaves it as it was — the stamp moves,
        // the state does not. Not destructive by this assembly's line, which only a
        // delete crosses, though draft withdraws a proposal's decisions: the
        // description says so, and the person can decide again in the app.
        [McpServerTool(
            Name = Name,
            Title = "Set a devbook subject's workflow state",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Sets a change proposal back to draft (devbook.decision@1), which withdraws its approval and acceptance. "
            + "Decisions are made in the Backlog app: every other state, and every state of a decision or debt record, "
            + "answers { refused: bad-state, message }. Answers the state as devbook_get_state does; a refusal writes "
            + "nothing. Recorded by Backlog as agent via MCP, at its own clock. Refused for an archived repository.")]
        public Task<DevbookStatePayload> SetStateOf(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description(DecisionNotes.SubjectDescription)]
            DevbookSubjectArgument subject,
            [Description("draft, the one state set over MCP.")]
            string state,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, subject, state, sessionId), cancellationToken);
    }
}
