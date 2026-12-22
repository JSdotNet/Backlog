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
/// <c>devbook_read_chapter</c>: one devbook chapter as the author wrote it, with its block index, or one Brain note; with review, the reader's private notes spliced in.
/// </summary>
public static class ReadChapter
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository, string ChapterPath, bool Review = false);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookFolderSource folders, IDevbookAnnotationStore annotations, IRepositoryDirectory repositories, IDevbookPersonalSource? brain = null) : IQueryHandler<Query, ChapterPayload>
    {
        public async Task<ChapterPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;
            var chapterPath = query.ChapterPath;
            var review = query.Review;

            if (PersonalScope.Is(repository))
            {
                return await ChapterAnswers.ReadBrainNoteAsync(brain, annotations, chapterPath, review, cancellationToken).ConfigureAwait(false);
            }

            var scope = RepositoryScope.Resolve(repositories, repository, acceptsBrain: true).ValueOrThrow();

            var normalized = ChapterPaths.Normalize(chapterPath);

            if (normalized.Length == 0)
            {
                throw McpFailure.From(Error.Validation(
                    "chapter.required",
                    "A chapter path is required, repository-relative — e.g. .devbook/arc42/05-building-block-view.md."));
            }

            // Every configured folder and not only the enabled ones, so a path under
            // a switched-off area is refused as switched off rather than falling
            // through to the folder whose root is the repository itself — which would
            // find the file and answer for an area somebody turned off.
            var configured = folders.Folders(scope.Alias);

            if (ChapterPaths.Split(configured, normalized, folders.ReviewFolders(scope.Alias)) is not { } split)
            {
                throw McpFailure.From(Error.NotFound(
                    "chapter.no_context",
                    $"No devbook folder configured for '{scope.Id}' claims '{normalized}'. "
                    + $"Call {ListContexts.Tool.Name} to see which are configured."));
            }

            var (folder, relative) = split;

            if (!folder.Enabled)
            {
                throw McpFailure.From(Error.NotFound(
                    "chapter.context_disabled",
                    $"The '{folder.DisplayName}' folder is switched off for '{scope.Id}'."));
            }

            // Before anything is fetched or opened, because this is the check that
            // keeps the tool from being a file read over the whole clone: the
            // Instructions folder's root is the repository itself, so containment
            // alone admits `.git/config`, a `.env` and every build output beside
            // them. See ChapterPaths.IsReadableChapter.
            if (!ChapterPaths.IsReadableChapter(folder, relative))
            {
                throw McpFailure.From(Error.Validation(
                    "chapter.not_a_chapter",
                    $"'{normalized}' is not a devbook chapter. A chapter is a Markdown file inside a configured "
                    + "devbook folder — or, for the Instructions folder whose area is the repository itself, one of "
                    + "the instruction documents the product recognises: CLAUDE.md or AGENTS.md at any depth, Markdown "
                    + "under .claude/, .github/copilot-instructions.md, .github/instructions/*.instructions.md, or a "
                    + "SKILL.md under .github/skills/ or .agents/skills/. "
                    + $"Call {ListContexts.Tool.Name} to see which folders are configured."));
            }

            // Prepared and not resolved, and named down to the one file: for a branch
            // snapshot this is the moment that chapter is fetched, and asking for the
            // whole area would download a folder to read a page of it.
            var location = await folders
                .PrepareContentAsync(folder.Key, scope.Alias, [relative], cancellationToken)
                .ConfigureAwait(false);

            if (!location.Available || location.FullPath is null)
            {
                throw McpFailure.From(Error.NotFound(
                    "chapter.unavailable",
                    location.Message ?? $"The '{folder.DisplayName}' folder of '{scope.Id}' is not available."));
            }

            var fullPath = ChapterPaths.ResolveWithin(location.FullPath, relative);

            if (fullPath is null || !File.Exists(fullPath))
            {
                throw McpFailure.From(Error.NotFound(
                    "chapter.not_found",
                    $"No chapter at '{normalized}' in '{scope.Id}'."));
            }

            // A clone can be listed and asked about any file in it. A branch snapshot
            // fetched this one chapter and nothing beside it, so a listing there would
            // report the demos as missing when what is missing is the fetch: it pairs
            // nothing by name and says nothing about whether a named demo is there.
            var clone = location.Source is DevbookSourceKind.LocalFolder ? location.RootPath : null;

            return await ChapterAnswers.BuildChapterAsync(
                    annotations, 
                scope.Id, scope.Alias, folder.Key, normalized, fullPath, clone, location.Branch, review, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, ChapterPayload> handler)
    {
        public const string Name = "devbook_read_chapter";

        // OpenWorld for the reason the tool below is not: PrepareContentAsync fetches
        // the named file from GitHub when the folder is a branch snapshot, and writes
        // it into the snapshot cache on the way past. ReadOnly still holds — that
        // cache is this product's copy of somebody else's commit, not a change to
        // anything a caller reasons about, and nothing in this assembly writes a
        // chapter, an entry or a note — but "does not talk to the outside world" was
        // never true of it, and a client acts on these hints.
        [McpServerTool(Name = Name, Title = "Read a devbook chapter", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "One devbook chapter, as the author wrote it — the file's own text, never reformatted — plus an index of "
            + "its blocks. Ordinarily the file without the lines of its `meta` record or any `annotation` fence, and with "
            + "no private notes. With review set, the file unmodified, with the reader's private notes spliced in after "
            + "the block each one is anchored to, between `<!-- backlog:private-note ... -->` comment markers. Block "
            + "indices are the same in both modes. `demos` lists the page's click demos by path — the `*.demo.html` "
            + "beside it whose name pairs it with the page, and every address a `demo` field names — never their HTML. "
            + "For " + PersonalScope.Value + ", one Brain note by its path from the Brain's root. Read-only. "
            + "Formerly read_knowledge_chapter.")]
        public Task<ChapterPayload> ReadChapterAsync(
            [Description(ChapterAnswers.RepositoryDescription)]
            string repository,
            [Description(
                "The chapter, repository-relative and with its area folder on the front, e.g. "
                + ".devbook/arc42/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md. For " + PersonalScope.Value
                + ", the note's path from the Brain's root, e.g. projects/plan.md.")]
            string chapterPath,
            [Description("Read it as a reviewer: keep the meta and annotation fences, and interleave the reader's private notes. Defaults to false.")]
            bool review = false,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, chapterPath, review), cancellationToken);
    }
}
