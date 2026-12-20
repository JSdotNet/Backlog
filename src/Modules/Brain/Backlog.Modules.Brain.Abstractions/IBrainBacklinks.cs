namespace Backlog.Modules.Brain.Abstractions;

/// <summary>The Brain notes that link to one repository chapter: the reverse of a <see cref="BrainRepoLink"/>, read from the Brain's own database
/// and never written anywhere. With no Brain set, or no database built yet, the answer is empty.</summary>
/// <remarks>Rule: .devbook/domain/brain/requirements.md#requirement-backlinks-reach-only-the-owner-and-write-nothing, local ADR 0092 §10.
/// A port of its own because the database is the Brain's, kept by the infrastructure that builds it; the Devbook pane only asks.</remarks>
public interface IBrainBacklinks
{
    /// <summary>
    /// The notes linking to the chapter file at <paramref name="chapterPath"/> of
    /// the repository <paramref name="repositoryAlias"/>, one per note, in title
    /// order. The path is repository-relative, in either devbook layout's
    /// spelling; a link to any heading of the file counts.
    /// </summary>
    Task<IReadOnlyList<BrainBacklink>> LinksToAsync(string repositoryAlias, string chapterPath, CancellationToken cancellationToken = default);

    /// <summary>Every link the Brain holds into the repository <paramref name="repositoryAlias"/>, one per note, chapter file and heading,
    /// the path as the note writes it, in either devbook layout's spelling.</summary>
    /// <remarks>Read once by the Domain view for every unit and badge, rather than once per chapter.
    /// None by default, so a double that answers <see cref="LinksToAsync"/> alone still composes.</remarks>
    Task<IReadOnlyList<BrainChapterBacklink>> ChapterLinksAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<BrainChapterBacklink>>([]);
}

/// <summary>One Brain note's link to one heading of a repository chapter file.</summary>
/// <param name="ChapterPath">The chapter file's repository-relative path, as the
/// note writes it.</param>
/// <param name="Slug">The heading's slug, or null for a link to the whole file.</param>
/// <param name="Note">The note, and the chapter of the note the link sits in.</param>
public sealed record BrainChapterBacklink(string ChapterPath, string? Slug, BrainBacklink Note);

/// <summary>One Brain note linking to a repository chapter.</summary>
/// <param name="NotePath">The note's path in the Brain, as the menu names it —
/// <c>projects/plan.md</c>.</param>
/// <param name="Title">The note's title.</param>
/// <param name="Heading">The chapter the link sits in — a heading carrying a
/// <c>meta</c> block, since only those are nodes of the Brain's graph — when the
/// note links from no place outside every chapter: not from its own
/// <c>related</c>, and not from prose under a plain heading or none.</param>
public sealed record BrainBacklink(string NotePath, string Title, string? Heading);
