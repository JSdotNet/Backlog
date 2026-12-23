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
/// <c>devbook_post_note</c> (<c>devbook.decision@1</c>): a review note posted at a chapter address on the default branch, or a reply folded into one.
/// </summary>
public static class PostNote
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string Repository, string Address, string Body, string? Kind = null, string? ReplyTo = null, string? SessionId = null);

    /// <summary>Answers the command as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IRepositoryDirectory repositories, IDevbookFolderSource folders, IDevbookAnnotationStore annotations, TimeProvider? clock = null) : ICommandHandler<Command, DevbookNoteAnswer>
    {
        public Task<DevbookNoteAnswer> Handle(Command command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(command));

        private DevbookNoteAnswer Answer(Command command)
        {
            ArgumentNullException.ThrowIfNull(command);

            var repository = command.Repository;
            var address = command.Address;
            var body = command.Body;
            var kind = command.Kind;
            var replyTo = command.ReplyTo;
            var notes = new DecisionNotes(folders, repositories);

            var scope = notes.Scope(repository, writes: true);
            var (path, slug) = DecisionNotes.Address(address);

            if (string.IsNullOrWhiteSpace(body))
            {
                throw McpFailure.From(Error.Validation("note.body_required", "A note has a body."));
            }

            var said = body.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

            if (replyTo is not null)
            {
                if (kind is not null)
                {
                    throw McpFailure.From(Error.Validation(
                        "note.reply_has_kind",
                        "A reply takes its note's kind: send kind for a new note or replyTo for a reply, not both."));
                }

                return notes.Reply(annotations, clock, scope, path, replyTo, said);
            }

            var noteKind = DevbookAnnotationKind.Comment;

            if (kind is not null && !DevbookAnnotationKinds.TryParse(kind, out noteKind))
            {
                throw McpFailure.From(Error.Validation(
                    "note.bad_kind",
                    $"'{kind}' is no note kind; a note is one of {string.Join(", ", DevbookAnnotationKinds.Names)}."));
            }

            var chapter = notes.Chapter(scope.Alias, path);
            var block = slug is null ? DecisionNotes.ChapterBlock : chapter.IndexOf(slug) ?? DecisionNotes.ChapterBlock;

            // No block hash: the digest the panels anchor by is the component
            // library's, which this assembly does not reference, so a note posted here
            // is anchored by index alone — what a host without the parsed chapter
            // already gets (IDevbookAnnotationStore.Add).
            var added = annotations.Add(scope.Alias, chapter.Path, block, DevbookLocalAuthor.AgentViaMcp, blockHash: null, noteKind, branch: null);
            annotations.Edit(added.Id, said);

            return notes.Answer(scope, annotations.Find(added.Id) ?? added with { Body = said });
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DevbookNoteAnswer> handler)
    {
        public const string Name = "devbook_post_note";

        // Not idempotent: each call is a note of its own, or one more reply line in
        // one. Not destructive: nothing that was there is changed but by appending.
        [McpServerTool(
            Name = Name,
            Title = "Post a review note at a devbook address",
            ReadOnly = false,
            Idempotent = false,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Posts a review note at a chapter address on the default branch (devbook.decision@1) and answers it: "
            + "{ id, address, kind, status, body, by, at, replies }. Give kind (comment by default, question, suggestion or "
            + "flag) for a new note, or replyTo with a note's id to reply to it — the note is answered, the reply the last "
            + "of its replies, each { by, at, body }. A reply to a note this repository does not keep answers "
            + "{ refused: unknown-note, message } and writes nothing. An open question under openspec/changes/<name>/ "
            + "blocks the person's approval and acceptance of that change in the app until it is resolved. Recorded by "
            + "Backlog as agent via MCP, at its own clock. Refused for an archived repository.")]
        public Task<DevbookNoteAnswer> PostNoteOn(
            [Description(DecisionNotes.RepositoryDescription)]
            string repository,
            [Description(DecisionNotes.AddressDescription)]
            string address,
            [Description("The note, or the reply, in Markdown.")]
            string body,
            [Description("comment (the default), question, suggestion or flag. A new note only; not with replyTo.")]
            string? kind = null,
            [Description("The id of the note this replies to, as devbook_list_notes reports it. Not with kind.")]
            string? replyTo = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, address, body, kind, replyTo, sessionId), cancellationToken);
    }
}
