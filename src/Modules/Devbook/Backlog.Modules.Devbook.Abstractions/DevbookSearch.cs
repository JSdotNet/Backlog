namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Where a result came from: a repository-relative path and the heading slug beneath it.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/features.md#devbook-retrieval</remarks>
/// <param name="Path">Repository-relative, <c>/</c>-separated, as the generator spells it.</param>
/// <param name="Slug">The heading's slug, or empty for a chapter that is the file itself.</param>
/// <param name="Title">The heading as authored, when there is one.</param>
/// <param name="Folder">The devbook folder kind — <c>domain</c>, <c>arc42</c>.</param>
public sealed record DevbookChapterAddress(string Path, string Slug, string? Title, string? Folder)
{
    /// <summary>The address as one string, which is exactly the form a
    /// <c>related</c> entry, a graph node id and a reference in prose already
    /// carry.</summary>
    public string Reference => string.IsNullOrEmpty(Slug) ? Path : $"{Path}#{Slug}";
}

/// <summary>
/// One result: the chapter, why it matched, and how well.
/// </summary>
/// <param name="Chapter">The address. This is the result.</param>
/// <param name="Excerpt">A few words around the match, to show a reader why this
/// chapter is in the list. It is context for the address and never a substitute
/// for it — nothing links by an excerpt, and no caller should try.</param>
/// <param name="Score">Higher is better. The scale is the retrieval tier's own
/// and is comparable only within one answer, which is why nothing outside this
/// record interprets it.</param>
public sealed record DevbookSearchHit(DevbookChapterAddress Chapter, string Excerpt, double Score);

/// <summary>
/// What a search surface gets back, including the one case where the honest
/// answer is a sentence rather than a list: a repository with no generated index has
/// no search, and <see cref="UnavailableMessage"/> names what is missing — never an
/// empty list, which reads as "nothing matched" (local ADR 0089 §8).
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-source-with-no-database-is-named</remarks>
public sealed record DevbookSearchAnswer(IReadOnlyList<DevbookSearchHit> Hits, string? UnavailableMessage)
{
    /// <summary>Nothing matched, which is a real and ordinary answer.</summary>
    public static DevbookSearchAnswer None { get; } = new([], null);

    /// <summary>There was nothing to search, which is not.</summary>
    public static DevbookSearchAnswer Unavailable(string message) => new([], message);

    public static DevbookSearchAnswer For(IReadOnlyList<DevbookSearchHit> hits) => new(hits, null);

    /// <summary>Whether this answer is "there is no index" rather than "no chapter
    /// says that".</summary>
    public bool IsUnavailable => UnavailableMessage is not null;
}

/// <summary>
/// Retrieval by the words a chapter uses, behind a port so the tier (FTS5 inside the
/// generated database today) can change without moving its callers. Synchronous on
/// purpose: one query reads a bounded number of rows from a local file.
/// </summary>
public interface IDevbookSearch
{
    /// <summary>
    /// The chapters whose words match <paramref name="query"/>, best first.
    /// </summary>
    /// <param name="query">What the reader typed, free text; the adapter turns it into
    /// its tier's query language and never hands punctuation to a parser.</param>
    /// <param name="repositoryAlias">Which repository's knowledge to search, or
    /// <see langword="null"/> for the storage-folder scope.</param>
    /// <param name="scope">One devbook folder — <c>.domain</c> — or
    /// <see langword="null"/> for every area at once, the default.</param>
    /// <param name="limit">How many hits to return at most.</param>
    DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30);
}
