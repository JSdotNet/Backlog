using System.Text;

namespace Backlog.Modules.Devbook.Adapters.Sqlite;

/// <summary>
/// What a reader typed, turned into something FTS5 will accept: every run of
/// letters and digits one quoted term, everything else dropped, so nothing typed is
/// query syntax ("what's stale?" would be an unterminated string).
/// <para>
/// Only the last term gets a prefix star, as search runs while the reader types. No
/// stemming or spelling: the corpus is full of exact identifiers.
/// </para>
/// </summary>
internal static class DevbookSearchExpression
{
    /// <summary>
    /// How many terms one query may carry.
    /// <para>
    /// A cap rather than no cap because the input is a text box: a paragraph
    /// pasted into it would become a hundred-term conjunction that matches
    /// nothing, slowly. Twelve is past anything anybody types on purpose.
    /// </para>
    /// </summary>
    private const int MaximumTerms = 12;

    /// <summary>
    /// The FTS5 expression for <paramref name="query"/>, or <see langword="null"/>
    /// when there is nothing in it to search for — which is not the same as
    /// nothing matching, and is why the caller stops here rather than running an
    /// empty query.
    /// </summary>
    public static string? For(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;

        var expression = new StringBuilder();
        var terms = 0;
        var start = -1;

        // One pass, and the term is closed either by the first character that is
        // not part of one or by the end of the input - so the trailing term is
        // handled by the same code as the rest rather than by a copy of it after
        // the loop.
        for (var index = 0; index <= query.Length && terms < MaximumTerms; index++)
        {
            var isTermCharacter = index < query.Length && char.IsLetterOrDigit(query[index]);

            if (isTermCharacter)
            {
                if (start < 0) start = index;
                continue;
            }

            if (start < 0) continue;

            if (terms > 0) expression.Append(' ');
            expression.Append('"').Append(query, start, index - start).Append('"');
            terms++;
            start = -1;
        }

        if (terms == 0) return null;

        // The reader may still be typing the last word; everything before it they
        // have finished. A query that ends in a space or a full stop says the word
        // is done, so no star.
        if (char.IsLetterOrDigit(query[^1])) expression.Append('*');

        return expression.ToString();
    }
}
