using System.Text;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Devbook.Adapters.Sqlite;

/// <summary>
/// <see cref="IDevbookSearch"/> over <c>chapter_fts</c>. With no database it answers
/// <see cref="DevbookSearchAnswer.Unavailable"/> in words, never an empty list: search
/// cannot degrade to reading the Markdown per keystroke.
/// <para>
/// Open, ask, dispose, once per query: on Windows a held handle would block the
/// builder's rename of a fresh database over this one.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-source-with-no-database-is-named</remarks>
public sealed class DevbookFullTextSearch(IDevbookFolderSource folders) : IDevbookSearch
{
    /// <summary>The word the unavailable message is about, so the sentence reads
    /// as a statement about the reader's search rather than about a file they have
    /// never heard of.</summary>
    private const string Surface = "Search";

    public DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30)
    {
        // Asked before the database is opened. "Nothing typed" is not a rung of
        // the ladder and must not be reported as one - a reader who has typed
        // nothing is not being told their index is missing.
        var expression = DevbookSearchExpression.For(query);

        using var database = DevbookDatabaseSource.TryOpen(folders, repositoryAlias);

        if (database is null)
        {
            return DevbookSearchAnswer.Unavailable(DevbookRetrieval.UnavailableMessage(Surface));
        }

        if (expression is null) return DevbookSearchAnswer.None;

        var hits = database.SearchChapters(expression, scope, limit)
            .Select(row => new DevbookSearchHit(
                new DevbookChapterAddress(row.Path, row.Slug, row.Title, row.Folder),
                Excerpt(row.Excerpt),
                row.Score))
            .ToList();

        return DevbookSearchAnswer.For(hits);
    }

    /// <summary>
    /// The snippet as one line: every run of whitespace collapsed to one space, so a
    /// Markdown excerpt stays short and keeps every character the author wrote.
    /// </summary>
    internal static string Excerpt(string? snippet)
    {
        if (string.IsNullOrWhiteSpace(snippet)) return string.Empty;

        var text = new StringBuilder(snippet.Length);
        var pendingSpace = false;

        foreach (var character in snippet)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = text.Length > 0;
                continue;
            }

            if (pendingSpace) text.Append(' ');
            pendingSpace = false;
            text.Append(character);
        }

        return text.ToString();
    }
}
