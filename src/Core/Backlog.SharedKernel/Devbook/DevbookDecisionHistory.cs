namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// Pairs a decision record with its history file: the record's own path below
/// <c>arc42/adr/</c>, under <c>arc42/adr/history/</c>. Path logic in every spelling of the folder,
/// each answer in the spelling it was given; a folder configured elsewhere is not recognised,
/// so its caller asks with the conventional spelling.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-decision-record-opens-as-its-parts</remarks>
public static class DevbookDecisionHistory
{
    private const string Records = "/adr/";
    private const string History = "history";

    private static readonly string[] RecordFolders =
    [
        "." + DevbookPaths.ArchitectureArea + Records,
        .. DevbookPaths.FolderSpellings(DevbookPaths.ArchitectureArea).Select(name => $"{DevbookPaths.DevbookRoot}/{name}{Records}"),
    ];

    /// <summary>Whether the path is a decision's history file: Markdown at any depth under
    /// <c>arc42/adr/history/</c>, the folder's own <c>README.md</c> aside.</summary>
    public static bool IsHistoryPath(string path) =>
        BelowHistory(path) is { Length: > 0 } below
        && below.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        && !below.EndsWith("/README.md", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a record's history file sits, whether or not it exists; null when the
    /// path is no decision record.</summary>
    public static string? HistoryPathOf(string recordPath)
    {
        if (!DevbookDocument.IsArchitectureDecisionPath(recordPath) || !recordPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var records = RecordsEnd(recordPath);
        return recordPath[..records] + History + recordPath[records - 1] + recordPath[records..];
    }

    /// <summary>The record a history file belongs to, whether or not it exists; null when the
    /// path is no history file.</summary>
    public static string? RecordPathOf(string historyPath)
    {
        if (!IsHistoryPath(historyPath)) return null;

        var records = RecordsEnd(historyPath);
        return historyPath[..records] + historyPath[(records + History.Length + 1)..];
    }

    /// <summary>What follows <c>arc42/adr/history</c>, from its separator on, with forward
    /// slashes; null for a path that is not in it.</summary>
    private static string? BelowHistory(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var records = RecordsEnd(path);
        if (records < 0) return null;

        var below = path[records..].Replace('\\', '/');
        return below.StartsWith(History + "/", StringComparison.OrdinalIgnoreCase) ? below[History.Length..] : null;
    }

    /// <summary>Where the part below <c>arc42/adr/</c> starts, or -1.</summary>
    private static int RecordsEnd(string path)
    {
        var normalized = path.Replace('\\', '/');

        foreach (var folder in RecordFolders)
        {
            if (normalized.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return folder.Length;
        }

        return -1;
    }
}
