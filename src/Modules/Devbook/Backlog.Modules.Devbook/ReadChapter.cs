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
                    "A chapter path is required, repository-relative — e.g. .devbook/architecture/05-building-block-view.md."));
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

            var history = ChapterPaths.HistoryOf(folder, relative);

            // Prepared and not resolved, and named down to the chapter's files: for a branch
            // snapshot this is the moment that chapter is fetched, and asking for the
            // whole area would download a folder to read a page of it. A history file the
            // branch does not have is not selected.
            var location = await folders
                .PrepareContentAsync(folder.Key, scope.Alias, history is null ? [relative] : [relative, history], cancellationToken)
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

            // The path the repository has, which is not the one asked for when the folder's
            // other name was used. A review folder and Instructions have one spelling.
            var actual = folder.LegacyRelativePath.Length == 0
                ? normalized
                : $"{DecisionNotes.RepositoryFolder(location.FullPath, location.RootPath)}/{relative}";

            var answer = await ChapterAnswers.BuildChapterAsync(
                annotations,
                scope.Id, scope.Alias, folder.Key, actual, fullPath, ChapterAnswers.DemoFiles(folders, location), location.Branch, review, cancellationToken).ConfigureAwait(false);

            return history is null
                ? answer
                : answer with
                {
                    History = await ChapterAnswers.ReadHistoryAsync(
                        folders.FileTree(location), location.FullPath, history, actual[..^relative.Length] + history, cancellationToken).ConfigureAwait(false)
                };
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
            + "`history` is a decision record's history file — its path and its Date, Change and Why rows, newest first — "
            + "and null when the record has none, its rows then being its own `## History` section; a `message` in it says "
            + "why the file could not be read. "
            + "For " + PersonalScope.Value + ", one Brain note by its path from the Brain's root. Read-only. "
            + "Formerly read_knowledge_chapter.")]
        public Task<ChapterPayload> ReadChapterAsync(
            [Description(ChapterAnswers.RepositoryDescription)]
            string repository,
            [Description(
                "The chapter, repository-relative and with its area folder on the front, e.g. "
                + ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md. For " + PersonalScope.Value
                + ", the note's path from the Brain's root, e.g. projects/plan.md.")]
            string chapterPath,
            [Description("Read it as a reviewer: keep the meta and annotation fences, and interleave the reader's private notes. Defaults to false.")]
            bool review = false,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository, chapterPath, review), cancellationToken);
    }
}
