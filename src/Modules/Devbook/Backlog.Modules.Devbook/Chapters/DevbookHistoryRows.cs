using System.Text.RegularExpressions;

using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;

namespace Backlog.Modules.Devbook.Chapters;

/// <summary>Reads a decision's history table, wherever it is kept.</summary>
internal static partial class DevbookHistoryRows
{
    /// <summary>The rows of a history file's text: its first table's, since the file is the
    /// history and has no heading over it. Empty as <see cref="OfTable"/> says.</summary>
    public static IReadOnlyList<DevbookHistoryRow> OfFile(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var text = DevbookMarkdownBlocks.Normalize(markdown);

        return MarkdownPreview.ParseDocument(text).OfType<MdTable>().FirstOrDefault() is { } table
            ? OfTable(TableLines(text.Split('\n'), table))
            : [];
    }

    /// <summary>A table's lines as written, trimmed, without the delimiter row.</summary>
    public static IReadOnlyList<string> TableLines(IReadOnlyList<string> lines, MdTable table) =>
        [.. DevbookMarkdownBlocks.SourceLines(lines, table.Source).Where((_, row) => row != 1).Select(line => line.Trim())];

    /// <summary>
    /// The rows under a <c>| Date | Change | Why |</c> header, the one
    /// <c>devbook-architecture.md</c> fixes, and none under another: guessing which column holds
    /// the date would put a reason where a date belongs.
    /// </summary>
    public static IReadOnlyList<DevbookHistoryRow> OfTable(IReadOnlyList<string> tableLines)
    {
        if (tableLines.Count == 0) return [];

        var header = TableCells(tableLines[0]);
        if (header.Length != 3
            || !string.Equals(header[0], "Date", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(header[1], "Change", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(header[2], "Why", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return
        [
            .. tableLines
                .Skip(1)
                .Select(TableCells)
                .Where(cells => cells.Length == 3)
                .Select(cells => new DevbookHistoryRow(cells[0], cells[1], cells[2]))
        ];
    }

    /// <summary>A table row's cells, split on the pipes that are not escaped: GFM
    /// writes a literal pipe in a cell as <c>\|</c>, inside a code span too.</summary>
    private static string[] TableCells(string line)
    {
        var row = line.Trim();
        if (row.StartsWith('|')) row = row[1..];
        if (row.EndsWith('|') && !row.EndsWith(@"\|", StringComparison.Ordinal)) row = row[..^1];

        return [.. UnescapedPipe().Split(row).Select(cell => cell.Replace(@"\|", "|", StringComparison.Ordinal).Trim())];
    }

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex UnescapedPipe();
}
