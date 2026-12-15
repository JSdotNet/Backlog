using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Devbook.Contracts.Database;

/// <summary>
/// The retrieval half of the reader: <c>chapter_fts</c>, the only search tier
/// (local ADR 0004, as amended by local ADR 0083).
///
/// <para>The query ends at a chapter address, and that is not incidental.
/// <c>.devbook/domain/devbook/features.md#devbook-retrieval</c> asks for results
/// that "name the chapter they came from rather than returning loose text",
/// so every row below joins back to <c>chapter</c> for the path and slug before
/// it is allowed out of this class. The FTS table stores no address of its own —
/// it is external-content over <c>chapter</c>, and its <c>rowid</c> is
/// <c>chapter.id</c> — so the join is also the only way to get one.</para>
/// </summary>
public sealed partial class DevbookDatabase
{
    /// <summary>
    /// Weighting for <c>bm25</c>: a hit in a chapter's own heading counts for
    /// five of a hit in its body.
    /// <para>
    /// Deliberately lopsided, because on this corpus the title is the chapter's
    /// name for itself. A reader typing "degradation ladder" wants the chapter
    /// called that, not the twelve that mention it in passing, and bm25's own
    /// length normalisation does not know that a two-word field is a name rather
    /// than a very short document.
    /// </para>
    /// </summary>
    private const string Bm25 = "bm25(chapter_fts, 5.0, 1.0)";

    /// <summary>
    /// Chapters matching an FTS5 expression, best first.
    ///
    /// <para><paramref name="match"/> is FTS5 query syntax and not a reader's
    /// typing — see <c>DevbookSearchExpression</c> in Devbook's adapters, which is the only
    /// thing that should be producing it. Handing user input straight to the
    /// MATCH parser is a syntax error waiting for the first apostrophe.</para>
    ///
    /// <para><c>snippet</c> takes column 1, which is <c>search_text</c>: the
    /// chapter's prose, with its <c>meta</c> and <c>annotation</c> fences and its
    /// diagrams already left out by the writer. Nothing here cleans an excerpt
    /// up, and nothing here should — an excerpt is a window onto what was
    /// indexed, so text that should not be shown is text that should not have
    /// matched either. See <c>tools/devbook/devbook-schema.mjs</c>.</para>
    ///
    /// <para>The match runs in a subquery so <c>snippet</c> and <c>bm25</c> are
    /// evaluated where FTS5 wants them — against the virtual table with the MATCH
    /// in scope — and the join to <c>chapter</c> then adds the address the FTS
    /// table does not carry. Scoring stays with FTS5 rather than being
    /// recomputed here for the same reason the graph is not re-derived from
    /// Markdown: there is already one answer.</para>
    /// </summary>
    /// <param name="scope">A devbook folder, or <see langword="null"/> for
    /// every area at once.</param>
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

