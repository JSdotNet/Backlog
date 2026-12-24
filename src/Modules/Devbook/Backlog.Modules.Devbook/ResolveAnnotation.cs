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
/// <c>resolve_annotation</c>: one of the reader's private notes marked dealt with, over <see cref="IDevbookAnnotationStore.SetResolved"/>.
/// </summary>
public static class ResolveAnnotation
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string Repository, Guid Note, string? SessionId = null);

    /// <summary>Answers the command as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookAnnotationStore annotations, IRepositoryDirectory repositories) : ICommandHandler<Command, ChapterNotePayload>
    {
        public Task<ChapterNotePayload> Handle(Command command, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(command));

        private ChapterNotePayload Answer(Command command)
        {
            ArgumentNullException.ThrowIfNull(command);

            var repository = command.Repository;
            var note = command.Note;

            var scope = ChapterAnswers.ScopeOf(repositories, repository);

            // Local ADR 0102 §2: an archived repository's devbook is read-only, so no
            // reply answering a note can have been posted there — and resolving a
            // note with no answer loses the only record of the remark. Asked
            // before the note, so the refusal is the same whichever id was sent.
            if (scope.Archived)
            {
                throw McpFailure.From(Error.Validation(
                    ChapterAnswers.ArchivedCode,
                    $"{scope.Id} is archived, so its devbook is read-only and its notes are not resolved. "
                    + "Unarchive it in Backlog's Settings first."));
            }

            if (annotations.Find(note) is not { IsLive: true } existing)
            {
                throw McpFailure.From(Error.NotFound(
                    "annotation.notFound",
                    $"No live note with id {note}. Ask list_annotations for the chapter's notes and use an id from there."));
            }

            // A draft is a remark nobody has typed into yet — it is on the person's
            // screen, has never been replicated, and there is nothing to have
            // answered. Resolving one would quietly retire an empty note.
            if (existing.IsDraft)
            {
                throw McpFailure.From(Error.Validation(
                    "annotation.draft",
                    $"Note {note} is an empty draft the reader has not written yet, so there is nothing to resolve."));
            }

            // The repository is named on the call and checked against the note rather
            // than taken from it. A session works in one checkout, and resolving
            // another repository's note from it is a mistake worth refusing rather
            // than a shortcut worth honouring. The Brain is one more scope to this
            // comparison: its remarks are stored under the empty alias, which no
            // repository's is, so a Brain note asked under a repository and a
            // repository's asked under #brain are both refused here.
            if (!string.Equals(existing.RepositoryAlias, scope.Alias, StringComparison.OrdinalIgnoreCase))
            {
                throw McpFailure.From(Error.Validation(
                    "annotation.otherRepository",
                    $"Note {note} belongs to {PersonalScope.Display(existing.RepositoryAlias)}, "
                    + $"not {PersonalScope.Display(scope.Alias)}."));
            }

            if (!existing.Resolved)
            {
                annotations.SetResolved(note, resolved: true);
            }

            // Read back rather than returned from the record above, so the caller is
            // told what the store now holds — the stamp the write moved included.
            return Projections.Note(annotations.Find(note) ?? existing with { Resolved = true });
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ChapterNotePayload> handler)
    {
        public const string Name = "resolve_annotation";

        // Not read-only, and one of the two tools here that are not. Idempotent because
        // resolving an already-resolved note is the state it is already in, and not
        // destructive because nothing is lost: a resolved remark stays visible and
        // quiet, and the person can reopen it in the app. Closed, like
        // ListAnnotations and for the same reason — the notes are Backlog's own
        // store and nothing on this path can reach GitHub.
        [McpServerTool(
            Name = Name,
            Title = "Mark a private note answered",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Marks one of the reader's own private notes on a devbook chapter as dealt with. Answer it first. A "
            + "repository's note on its default branch: reply with devbook_post_note, replyTo the note's id, and resolve "
            + "it with devbook_resolve_note. A note those refuse — unknown-note, a note left on a branch snapshot, a "
            + "Brain note — has no reply here: give the answer in your own report, then call this. Never write an "
            + "`annotation` fence into the chapter; devbook retired it and its checker rejects one. That order matters: "
            + "an answered note still open can be found, while a note resolved without its answer has lost it. "
            + "Resolving a note that is already resolved "
            + "changes nothing. A note left on a Brain note is resolved under " + PersonalScope.Value + ". Refused for an "
            + "archived repository, whose devbook is read-only.")]
        public Task<ChapterNotePayload> ResolveAnnotationFor(
            [Description(ChapterAnswers.RepositoryDescription)]
            string repository,
            [Description("The note's id, exactly as list_annotations reports it.")]
            Guid note,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(repository, note, sessionId), cancellationToken);
    }
}
