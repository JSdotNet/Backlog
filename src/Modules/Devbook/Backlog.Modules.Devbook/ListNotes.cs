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
/// <c>devbook_list_notes</c> (<c>devbook.decision@1</c>): the review notes kept at one chapter address on the default branch.
/// </summary>
public static class ListNotes
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, string Address);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IRepositoryDirectory repositories, IDevbookFolderSource folders, IDevbookAnnotationStore annotations) : IQueryHandler<Query, DevbookNotesPayload>
    {
        public Task<DevbookNotesPayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(query));

        private DevbookNotesPayload Answer(Query query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;
            var address = query.Address;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: false);

            return new DevbookNotesPayload([.. notes.NotesAt(annotations, scope, address).Select(held => DevbookNotePayload.Of(held.Note, held.Address))]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, DevbookNotesPayload> handler)
    {
        public const string Name = "devbook_list_notes";

        // Closed: the notes are Backlog's own store, and the chapter is read only from
        // what this machine already holds.
        [McpServerTool(Name = Name, Title = "List the review notes at a devbook address", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The review notes Backlog keeps at one chapter address on the default branch (devbook.decision@1): { notes }, "
            + "each { id, address, kind, status, body, by, at, replies }. A <path> answers every note on the chapter, a "
            + "<path>#<slug> the notes in that section. kind is comment, question, suggestion or flag; status open or "
            + "resolved; at ISO 8601 UTC. Each reply is { by, at, body } in replies, oldest first. Deleted notes and notes "
            + "nobody has typed into are left out. Read-only.")]
        public Task<DevbookNotesPayload> ListNotesOn(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description(DecisionNotes.AddressDescription)]
            string address,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, address), cancellationToken);
    }
}
