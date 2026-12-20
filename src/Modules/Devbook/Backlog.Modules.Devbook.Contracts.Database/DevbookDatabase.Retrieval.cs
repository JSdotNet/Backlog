using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Devbook.Contracts.Database;

/// <summary>
/// The retrieval half of the reader: <c>chapter_fts</c>, the only search tier
/// (local ADR 0089 §6, local ADR 0083). Every row joins back to <c>chapter</c> for its
/// path and slug: the external-content FTS table stores no address of its own.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/features.md#devbook-retrieval</remarks>
public sealed partial class DevbookDatabase
{
    /// <summary>
    /// Weighting for <c>bm25</c>: a hit in a chapter's own heading counts for five of a
    /// hit in its body — the title is the chapter's name, which bm25's length
    /// normalisation cannot tell from a very short document.
    /// </summary>
    private const string Bm25 = "bm25(chapter_fts, 5.0, 1.0)";

    /// <summary>
    /// Chapters matching an FTS5 expression, best first. <paramref name="match"/> is FTS5
    /// syntax from <c>DevbookSearchExpression</c>, never a reader's typing. <c>snippet</c>
    /// reads <c>search_text</c>, which the writer already stripped of fences and diagrams;
    /// the match runs in a subquery so <c>snippet</c> and <c>bm25</c> see the MATCH in scope.
    /// </summary>
    /// <param name="scope">A devbook folder, or <see langword="null"/> for every area at once.</param>
    public IReadOnlyList<DevbookSearchRow> SearchChapters(string? match, string? scope, int limit)
    {
        if (string.IsNullOrWhiteSpace(match) || limit <= 0) return [];

        var sql = $"""
            SELECT chapter.path, chapter.folder, chapter.slug, chapter.title, matched.excerpt, matched.score
            FROM (
                SELECT rowid AS id,
                       snippet(chapter_fts, 1, '', '', '{Ellipsis}', {SnippetTokens}) AS excerpt,
                       -{Bm25} AS score
                FROM chapter_fts
                WHERE chapter_fts MATCH $match
            ) AS matched
            JOIN chapter ON chapter.id = matched.id
            {ScopeClause(scope, "chapter.path", "WHERE")}
            ORDER BY matched.score DESC, chapter.path, chapter.line
            LIMIT $limit
            """;

        return Query(
            sql,
            command =>
            {
                command.Parameters.AddWithValue("$match", match);
                command.Parameters.AddWithValue("$limit", limit);
                BindScope(command, scope);
            },
            reader => new DevbookSearchRow(
                reader.GetString(0),
                Text(reader, 1),
                reader.GetString(2),
                Text(reader, 3),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                reader.GetDouble(5)));
    }

    /// <summary>What <c>snippet</c> puts where it cut the text. Three dots rather
    /// than the ellipsis character, because the excerpt is shown in a proportional
    /// UI font beside Markdown that uses both.</summary>
    private const string Ellipsis = "...";

    /// <summary>Tokens of context around the match. Wide enough to show the
    /// sentence the words are in, short enough that the address stays the thing a
    /// reader's eye lands on.</summary>
    private const int SnippetTokens = 14;

    /// <summary>
    /// The scope filter as a clause fragment, or nothing at all for the
    /// repository scope.
    /// <para>
    /// The same membership rule the writer's own <c>projectScope</c> uses — the
    /// folder itself, or anything beneath it — spelled here as a leading keyword
    /// plus a condition so a caller says whether it opens its WHERE or extends
    /// it.
    /// </para>
    /// </summary>
    private static string ScopeClause(string? scope, string column, string keyword) =>
        IsRepositoryScope(scope)
            ? string.Empty
            : $"{keyword} ({column} = $scope OR {column} LIKE $prefix ESCAPE '\\')";

    private static void BindScope(SqliteCommand command, string? scope)
    {
        if (IsRepositoryScope(scope)) return;

        command.Parameters.AddWithValue("$scope", scope!);
        command.Parameters.AddWithValue("$prefix", Escape(scope! + "/") + "%");
    }
}

/// <summary>
/// One full-text hit: the chapter address, the words around the match, and
/// FTS5's own score for it.
/// </summary>
/// <param name="Excerpt">Raw from <c>snippet</c>, so it still carries the
/// Markdown and the line breaks of the source. Presenting it is the caller's
/// business.</param>
/// <param name="Score">Negated <c>bm25</c>, so larger is better. Comparable
/// within one answer and meaningless across two.</param>
public sealed record DevbookSearchRow(
    string Path,
    string? Folder,
    string Slug,
    string? Title,
    string Excerpt,
    double Score);

