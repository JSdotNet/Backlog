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
/// <c>devbook_resolve_note</c> (<c>devbook.decision@1</c>): a review note marked resolved.
/// </summary>
public static class ResolveNote
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string Repository, string Id, string? SessionId = null);

    /// <summary>Answers the command as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IRepositoryDirectory repositories, IDevbookFolderSource folders, IDevbookAnnotationStore annotations) : ICommandHandler<Command, DevbookNoteAnswer>
    {
        public Task<DevbookNoteAnswer> Handle(Command command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(command));

        private DevbookNoteAnswer Answer(Command command)
        {
            ArgumentNullException.ThrowIfNull(command);

            var repository = command.Repository;
            var id = command.Id;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: true);

            if (notes.Held(annotations, scope, id) is not { } note) return DevbookNoteAnswer.Unknown(id);

            if (!note.Resolved) annotations.SetResolved(note.Id, resolved: true);

            return notes.Answer(scope, annotations.Find(note.Id) ?? note with { Resolved = true });
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DevbookNoteAnswer> handler)
    {
        public const string Name = "devbook_resolve_note";

        // Idempotent, as resolve_annotation is: resolving a resolved note is the state
        // it is already in. Not destructive: a resolved note stays and can be reopened
        // in the app.
        [McpServerTool(
            Name = Name,
            Title = "Resolve a review note",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Marks a review note resolved (devbook.decision@1) and answers it with status resolved. A note this "
            + "repository does not keep on the default branch answers { refused: unknown-note, message } and writes "
            + "nothing. Resolving a resolved note changes nothing. Refused for an archived repository.")]
        public Task<DevbookNoteAnswer> ResolveNoteFor(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description("The note's id, as devbook_list_notes or devbook_post_note reports it.")]
            string id,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, id, sessionId), cancellationToken);
    }
}
