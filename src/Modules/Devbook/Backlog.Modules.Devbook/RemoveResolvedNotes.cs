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
/// <c>devbook_remove_resolved_notes</c>: every resolved review note at one chapter address on the default branch removed, each a tombstone.
/// </summary>
public static class RemoveResolvedNotes
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string Repository, string Address, string? SessionId = null);

    /// <summary>Answers the command as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IRepositoryDirectory repositories, IDevbookFolderSource folders, IDevbookAnnotationStore annotations) : ICommandHandler<Command, DevbookRemovedNotesPayload>
    {
        public Task<DevbookRemovedNotesPayload> Handle(Command command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(command));

        private DevbookRemovedNotesPayload Answer(Command command)
        {
            ArgumentNullException.ThrowIfNull(command);

            var repository = command.Repository;
            var address = command.Address;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: true);
            var held = notes.NotesAt(annotations, scope, address).Select(note => note.Note).ToList();

            return new DevbookRemovedNotesPayload(
                [.. DevbookResolvedRemarks.Remove(annotations, held).Select(id => id.ToString())]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DevbookRemovedNotesPayload> handler)
    {
        public const string Name = "devbook_remove_resolved_notes";

        // Destructive: a removed note is a tombstone, gone from every panel. Idempotent:
        // a second call finds nothing resolved left and answers no ids. Only resolved
        // notes go, and the removal joins the caller's change set, so a restore brings
        // them back (local ADR 0086 §7).
        [McpServerTool(
            Name = Name,
            Title = "Remove the resolved review notes at a devbook address",
            ReadOnly = false,
            Idempotent = true,
            Destructive = true,
            OpenWorld = false)]
        [Description(
            "Removes every resolved review note Backlog keeps at one chapter address on the default branch and "
            + "answers { removed }, the removed notes' ids; [] when none is resolved. A <path> "
            + "removes the chapter's resolved notes, a <path>#<slug> only those in that section, as devbook_list_notes "
            + "filters them. An open note, a draft and a note on a named branch are never removed. Refused for an "
            + "archived repository.")]
        public Task<DevbookRemovedNotesPayload> RemoveResolvedNotesOn(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description(DecisionNotes.AddressDescription)]
            string address,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, address, sessionId), cancellationToken);
    }
}
