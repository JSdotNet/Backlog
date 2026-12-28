using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Chapters;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Mcp;

/// <summary>
/// What the chapter reads share — <see cref="ListContexts"/>, <see cref="ListChapters"/>,
/// <see cref="ReadChapter"/>, <see cref="ListAnnotations"/> and <see cref="ResolveAnnotation"/>:
/// the Brain answered unavailable in words where the host composed no
/// <see cref="IDevbookPersonalSource"/>, a chapter file read and answered, and the scope a call
/// names. No chapter file is opened but to read (local ADR 0093 §6).
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/context.md#over-mcp</remarks>
internal static class ChapterAnswers
{
    /// <summary>The code <c>resolve_annotation</c>'s refusal for an archived
    /// repository carries (local ADR 0102 §2).</summary>
    internal const string ArchivedCode = "repository.archived";

    /// <summary>The <c>repository</c> parameter every scoped chapter tool takes,
    /// described once so the four cannot say four things.</summary>
    internal const string RepositoryDescription =
        "The repository in owner/name form, e.g. JSdotNet/Backlog — or " + PersonalScope.Value
        + " for the Brain, the person's own notes outside every repository.";

    /// <summary>What a Brain answer says when this host composed no Brain.</summary>
    internal const string NoBrainHere = "The Brain is not available in this host.";

    /// <summary>The personal folder's key when no personal source is composed to name it:
    /// the value the Brain's folder source answers for <see cref="IDevbookPersonalSource.FolderKey"/>,
    /// spelt here because the Devbook references no Brain project (local ADR 0092 §8).</summary>
    internal const string PersonalFolderKey = "brain";

    /// <summary>The personal folder's display name, for the same answer.</summary>
    internal const string PersonalFolderLabel = "Brain";

    /// <summary>The Brain's folder as a catalog names it, for the answer given
    /// when no source is there to name it. The same value the Brain's folder
    /// source answers, spelt here because this project references no Brain
    /// project.</summary>
    internal static DevbookFolderSetting BrainFolder { get; } =
        new(PersonalFolderKey, PersonalFolderLabel, string.Empty, SupportsPathOverride: false);

    /// <summary>
    /// The Brain's one folder, resolved — or, where this host composed no Brain,
    /// that folder answered unavailable.
    /// <para>
    /// Listed even when it cannot be read, as a repository's switched-on folder
    /// is: "no Brain is set" is the answer a session passes on to the person,
    /// and an empty list would say nothing about why.
    /// </para>
    /// </summary>
    internal static KnowledgeContextsPayload BrainContexts(IDevbookPersonalSource? brain)
    {
        IReadOnlyList<KnowledgeContextPayload> contexts = brain is null
            ?
            [
                Projections.KnowledgeContext(
                    BrainFolder,
                    DevbookFolderLocation.Unavailable(
                        PersonalFolderKey, NoBrainHere, folder: BrainFolder, scopeLabel: BrainScope.Name))
            ]
            :
            [
                .. brain.Folders(BrainScope.Value)
                    .Where(folder => folder.Enabled)
                    .Select(folder => Projections.KnowledgeContext(folder, brain.Resolve(folder.Key, BrainScope.Value)))
            ];

        return new KnowledgeContextsPayload(PersonalScope.Value, BrainScope.Value, contexts);
    }
    /// <summary>Every Markdown file below <paramref name="directory"/>, walked a level at a
    /// time so the build, tool and dependency folders a devbook folder never holds chapters in
    /// (<see cref="DevbookInstructionSources.IsExcludedName"/>) are never entered.</summary>
    internal static IEnumerable<string> MarkdownBelow(IDevbookFileTree tree, string directory)
    {
        foreach (var file in tree.EnumerateFiles(directory, "*.md")) yield return file;

        foreach (var child in tree.EnumerateDirectories(directory))
        {
            if (DevbookInstructionSources.IsExcludedName(Path.GetFileName(child))) continue;

            foreach (var file in MarkdownBelow(tree, child)) yield return file;
        }
    }
    /// <summary>
    /// One Brain note, read the way a chapter is, by its path from the Brain's root:
    /// held to <see cref="ChapterPaths.IsReadableBrainNote"/>, not
    /// <see cref="ChapterPaths.IsReadableChapter"/>, which would read the Brain's empty
    /// path as Instructions, and contained by <see cref="ChapterPaths.ResolveWithin"/>.
    /// </summary>
    internal static async Task<ChapterPayload> ReadBrainNoteAsync(
        IDevbookPersonalSource? brain, IDevbookAnnotationStore annotations, string chapterPath, bool review, CancellationToken cancellationToken)
    {
        if (brain is null)
        {
            throw McpFailure.From(Error.NotFound("brain.unavailable", NoBrainHere));
        }

        var normalized = ChapterPaths.Normalize(chapterPath);

        if (normalized.Length == 0)
        {
            throw McpFailure.From(Error.Validation(
                "chapter.required",
                "A note path is required, from the Brain's root — e.g. projects/plan.md."));
        }

        // Before the folder is resolved, for the reason the repository read checks
        // first: this is what keeps the tool from being a file read over the whole
        // Brain folder, a notes app's own state included.
        if (!ChapterPaths.IsReadableBrainNote(normalized))
        {
            throw McpFailure.From(Error.Validation(
                "chapter.not_a_chapter",
                $"'{normalized}' is not a Brain note. A note is a Markdown file inside the Brain folder, named by its "
                + "path from the Brain's root, and never under a folder whose name starts with a dot."));
        }

        var location = brain.Resolve(brain.FolderKey, BrainScope.Value);

        if (!location.Available || location.FullPath is null)
        {
            throw McpFailure.From(Error.NotFound(
                "chapter.unavailable",
                location.Message ?? "The Brain is not available."));
        }

        var fullPath = ChapterPaths.ResolveWithin(location.FullPath, normalized);

        if (fullPath is null || !File.Exists(fullPath))
        {
            throw McpFailure.From(Error.NotFound(
                "chapter.not_found",
                $"No note at '{normalized}' in the Brain."));
        }

        // Containment is decided on the spelling, and a link makes the spelling
        // lie: a folder in the Brain that links to the user profile would pass
        // ResolveWithin and serve whatever is behind it as a note.
        if (LocalPaths.PassesThroughLink(location.FullPath, fullPath))
        {
            throw McpFailure.From(Error.Validation(
                "chapter.not_a_chapter",
                $"'{normalized}' is reached through a link inside the Brain folder, and a link can lead out of it, "
                + "so it is not read."));
        }

        return await BuildChapterAsync(
            annotations,
            PersonalScope.Value, BrainScope.Value, PersonalFolderKey, normalized, fullPath,
            (location.FullPath, DevbookDiskFileTree.Instance), branch: null, review, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A demo path's file under the repository root; a <c>.devbook/…</c> path
    /// only while it stays in <c>.devbook/</c>, as the Domain view reads it.</summary>
    private static string? DemoFile(string root, string demoPath) =>
        ChapterPaths.Normalize(demoPath).StartsWith(DevbookPaths.DevbookRoot + "/", StringComparison.OrdinalIgnoreCase)
            ? DevbookChapterPaths.ResolveUnderDevbook(root, demoPath)
            : ChapterPaths.ResolveWithin(root, demoPath);

    /// <summary>
    /// The repository root a chapter's demos are looked for under, and what lists it:
    /// the disk for a clone, the branch's listing for a snapshot. Null for a snapshot
    /// with no listing on this machine — its disk holds only what was fetched, so it
    /// would report a demo missing when what is missing is the fetch.
    /// </summary>
    internal static (string Root, IDevbookFileTree Files)? DemoFiles(IDevbookFolderSource folders, DevbookFolderLocation location)
    {
        if (location.RootPath is not { } root) return null;
        if (location.Source is DevbookSourceKind.LocalFolder) return (root, DevbookDiskFileTree.Instance);

        return folders.FileTree(location) is var files and not DevbookDiskFileTree ? (root, files) : null;
    }

    /// <summary>
    /// A chapter file already found, read and answered: the step a repository
    /// chapter and a Brain note share once each has decided which file it is.
    /// </summary>
    /// <param name="demoFiles">From <see cref="DemoFiles"/>, or null where nothing
    /// can say which demos are there.</param>
    /// <param name="branch">The branch the chapter was read from, which its notes
    /// are kept under: null for a clone, the default branch and the Brain.</param>
    internal static async Task<ChapterPayload> BuildChapterAsync(
        IDevbookAnnotationStore annotations,
        string repositoryId,
        string repositoryAlias,
        string contextKey,
        string normalized,
        string fullPath,
        (string Root, IDevbookFileTree Files)? demoFiles,
        string? branch,
        bool review,
        CancellationToken cancellationToken)
    {
        string markdown;

        try
        {
            markdown = await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A chapter this can list and cannot read is the habit every panel in
            // the product already has: say so rather than answer with an empty
            // chapter, which a session would read as a chapter with nothing in it.
            throw McpFailure.From(Error.Unexpected(
                "chapter.unreadable",
                $"'{normalized}' could not be read: {ex.Message}"));
        }

        var notes = review
            ? ChapterReading.Notes(annotations, repositoryAlias, normalized, branch)
            : [];

        var besidePage = demoFiles is { } listed ? ChapterDemos.BesidePage(normalized, fullPath, listed.Files) : [];

        return ChapterReading.Build(
            repositoryId, repositoryAlias, contextKey, normalized, markdown, review, notes,
            besidePage,
            demoPath => demoFiles is not { } files ? null : DemoFile(files.Root, demoPath) is { } file && files.Files.FileExists(file));
    }

    /// <summary>
    /// A record's history file as the answer carries it, or null when there is none. The
    /// folder's listing says whether there is: a snapshot's disk holds only what was fetched,
    /// so a file listed and unreadable is answered with the reason.
    /// </summary>
    /// <param name="relativePath">From <see cref="ChapterPaths.HistoryOf"/>.</param>
    /// <param name="spelledPath">The path the answer names it by.</param>
    internal static async Task<ChapterHistoryPayload?> ReadHistoryAsync(
        IDevbookFileTree files,
        string folderPath,
        string relativePath,
        string spelledPath,
        CancellationToken cancellationToken)
    {
        if (ChapterPaths.ResolveWithin(folderPath, relativePath) is not { } fullPath || !files.FileExists(fullPath)) return null;

        try
        {
            var markdown = await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false);

            return new ChapterHistoryPayload(
                spelledPath,
                [.. DevbookHistoryRows.OfFile(markdown).Select(row => new ChapterHistoryRowPayload(row.Date, row.Change, row.Why))]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ChapterHistoryPayload(spelledPath, [], $"'{spelledPath}' could not be read: {ex.Message}");
        }
    }

    /// <summary>
    /// The scope a call names, as the id its answer carries and the alias the
    /// note store keys by: <see cref="PersonalScope.Value"/> and
    /// <see cref="BrainScope.Value"/> for the Brain, matched before the
    /// directory is asked, else the repository the directory resolves, with
    /// whether it is archived — or the refusal it gives.
    /// </summary>
    internal static (string Id, string Alias, bool Archived) ScopeOf(IRepositoryDirectory repositories, string repository)
    {
        if (PersonalScope.Is(repository)) return (PersonalScope.Value, BrainScope.Value, false);

        var resolved = RepositoryScope.Resolve(repositories, repository, acceptsBrain: true).ValueOrThrow();

        return (resolved.Id, resolved.Alias, resolved.IsArchived);
    }
}
