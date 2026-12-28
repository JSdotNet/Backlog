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
/// <c>list_annotations</c>: the reader's own private notes on one chapter, on the branch the repository is read from.
/// </summary>
public static class ListAnnotations
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, string ChapterPath);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookFolderSource folders, IDevbookAnnotationStore annotations, IRepositoryDirectory repositories) : IQueryHandler<Query, AnnotationsPayload>
    {
        public Task<AnnotationsPayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer(query));

        private AnnotationsPayload Answer(Query query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;
            var chapterPath = query.ChapterPath;

            // The Brain needs no source here: its remarks are the store's, under the
            // empty alias, and a Brain nobody can open right now still has them.
            var scope = ChapterAnswers.ScopeOf(repositories, repository);

            var normalized = ChapterPaths.Normalize(chapterPath);

            if (normalized.Length == 0)
            {
                throw McpFailure.From(Error.Validation(
                    "chapter.required",
                    "A chapter path is required, repository-relative — e.g. .devbook/architecture/05-building-block-view.md."));
            }

            // One question, and the store canonicalizes it. No file is touched here
            // and no folder is resolved: an unavailable or switched-off area still has
            // notes, and a note about a chapter somebody has stopped showing is still
            // what somebody said. The branch the notes are kept under is the registry's
            // answer, not a resolution's, so this path still starts no fetch: the
            // repository's named branch when it is read from that branch's snapshot,
            // the default branch otherwise — the notes its panel shows. The Brain is a
            // folder, never a branch.
            var branch = PersonalScope.Is(repository) ? null : folders.RemarkBranch(scope.Alias);
            var notes = ChapterReading
                .Notes(annotations, scope.Alias, normalized, branch)
                .Select(Projections.Note)
                .ToList();

            return new AnnotationsPayload(scope.Id, scope.Alias, normalized, notes.Count, notes, scope.Archived);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, AnnotationsPayload> handler)
    {
        public const string Name = "list_annotations";

        // Closed, and the one tool here that is: the notes are Backlog's own store and
        // the folder settings are read without resolving anything, so nothing on this
        // path can reach GitHub.
        [McpServerTool(Name = Name, Title = "List the private notes on a chapter", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The reader's own private notes on one devbook chapter — Backlog's remarks, not the devbook `annotation` "
            + "fences in the file. Drafts nobody has typed into and deleted notes are left out. The notes are the ones "
            + "left on the branch the repository is read from — its configured branch when the app reads a branch "
            + "snapshot, else the default branch — the same ones the app's chapter view shows and `devbook_read_chapter` "
            + "returns with `review`. For " + PersonalScope.Value
            + ", the notes on one Brain note. `archived` is true when the repository is archived: its devbook is "
            + "read-only, so do not answer or resolve its notes. Read-only.")]
        public Task<AnnotationsPayload> ListAnnotationsOn(
            [Description(ChapterAnswers.RepositoryDescription)]
            string repository,
            [Description(
                "The chapter, repository-relative and with its area folder on the front. For " + PersonalScope.Value
                + ", the note's path from the Brain's root.")]
            string chapterPath,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, chapterPath), cancellationToken);
    }
}
