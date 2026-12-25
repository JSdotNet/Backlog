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
/// <c>devbook_list_chapters</c>: every chapter in one repository's devbook folders, each with its unresolved notes on the default branch.
/// </summary>
public static class ListChapters
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository);

    /// <summary>Answers the query as the tool publishes it, or throws the failure the tool reports.</summary>
    public sealed class Handler(IDevbookFolderSource folders, IDevbookAnnotationStore annotations, IRepositoryDirectory repositories) : IQueryHandler<Query, KnowledgeChaptersPayload>
    {
        public async Task<KnowledgeChaptersPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var repository = query.Repository;

            if (PersonalScope.Is(repository))
            {
                throw McpFailure.From(Error.Validation(
                    "chapter.brain_not_listed",
                    $"{ListChapters.Tool.Name} lists a repository's devbook; the Brain is not one."));
            }

            var scope = RepositoryScope.Resolve(repositories, repository, acceptsBrain: true).ValueOrThrow();
            var contexts = new List<KnowledgeChapterFolderPayload>();

            foreach (var folder in folders.Folders(scope.Alias))
            {
                // The Instructions folder is the whole clone: its documents are the
                // instruction files, not devbook chapters, and walking it would walk
                // every source folder to find them.
                if (!folder.Enabled || string.IsNullOrWhiteSpace(folder.DefaultRelativePath)) continue;

                var location = await folders.PrepareListingAsync(folder.Key, scope.Alias, cancellationToken).ConfigureAwait(false);
                var context = Projections.KnowledgeContext(folder, location);

                if (!location.Available || location.FullPath is not { } root)
                {
                    contexts.Add(new KnowledgeChapterFolderPayload(context, []));
                    continue;
                }

                // The folder as it resolved — a legacy root folder, an override — spelt
                // the way the note tools spell a chapter, never the setting's path.
                var prefix = DecisionNotes.RepositoryFolder(root, location.RootPath);
                context = context with { Path = prefix };

                List<string> files;
                try
                {
                    var tree = folders.FileTree(location);
                    files = tree.DirectoryExists(root) ? [.. ChapterAnswers.MarkdownBelow(tree, root)] : [];
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    contexts.Add(new KnowledgeChapterFolderPayload(
                        context with { Available = false, Message = $"The '{folder.DisplayName}' folder could not be listed: {failure.Message}" },
                        []));
                    continue;
                }

                // The default branch's notes: the ones devbook_post_note adds and
                // devbook_list_notes lists, so a note posted from a chapter counts on it.
                var chapters = files
                    .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
                    .Where(relative => ChapterPaths.IsReadableChapter(folder, relative) && !ChapterPaths.IsHistoryFile(folder, relative))
                    .Select(relative => prefix.Length == 0 ? relative : $"{prefix}/{relative}")
                    .Order(StringComparer.Ordinal)
                    .Select(path => new KnowledgeChapterPayload(
                        path,
                        ChapterReading.Notes(annotations, scope.Alias, path, branch: null).Count(note => note is { IsLive: true, Resolved: false })))
                    .ToList();

                contexts.Add(new KnowledgeChapterFolderPayload(context, chapters));
            }

            return new KnowledgeChaptersPayload(scope.Id, scope.Alias, contexts, scope.IsArchived);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, KnowledgeChaptersPayload> handler)
    {
        public const string Name = "devbook_list_chapters";

        // OpenWorld for the reason devbook_list_contexts is: a branch snapshot's
        // listing is fetched the first time it is asked for. Only the listing — no
        // chapter is downloaded to draw a tree.
        [McpServerTool(Name = Name, Title = "List a repository's devbook chapters", ReadOnly = true, Idempotent = true, OpenWorld = true)]
        [Description(
            "Every chapter in one repository's devbook folders, folder by folder — the Markdown files the app's Devbook "
            + "panels list, each by its repository-relative path, in ordinal path order — with the number of unresolved "
            + "notes on it on the default branch, the notes devbook_list_notes lists and devbook_post_note adds to. The "
            + "Instructions folder, whose root is the repository itself, is left out; a folder that cannot be read now is "
            + "listed with its message and no chapters. A decision record's history file under `adr/history/` is left out: "
            + ReadChapter.Tool.Name + " answers its rows with the record. `archived` is true when the repository is archived and its notes "
            + "read-only. Not for " + PersonalScope.Value + ". Read-only. Formerly list_knowledge_chapters.")]
        public Task<KnowledgeChaptersPayload> ListChaptersAsync(
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
            string repository,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository), cancellationToken);
    }
}
