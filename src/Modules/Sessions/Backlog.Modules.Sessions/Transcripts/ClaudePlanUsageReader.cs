using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// Reads the weekly percentage and reset time that herdr-ide's <c>statusline.mjs</c> keeps from
/// Claude Code's status line in <c>&lt;account folder&gt;/statusline/.usage-cache.json</c>
/// (local ADR 0094 §13). A named folder is read only when it is one of
/// <paramref name="claudeFolders"/>, so a caller cannot have any other path opened.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#capacity-reading</remarks>
/// <param name="claudeFolders">This machine's Claude folders, asked at each read
/// (<see cref="HerdrClaudeFolders.Current"/>).</param>
internal sealed class ClaudePlanUsageReader(Func<IReadOnlyList<string>> claudeFolders) : IPlanUsageReader
{
    private static readonly string CacheFile = Path.Combine("statusline", ".usage-cache.json");

    public Task<PlanUsage?> ReadAsync(PlanUsageAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        return Task.Run(() => Read(account), cancellationToken);
    }

    private PlanUsage? Read(PlanUsageAccount account)
    {
        try
        {
            var folders = claudeFolders();
            var folder = string.IsNullOrWhiteSpace(account.Folder)
                ? FolderOfSession(folders, account.SessionId)
                : folders.FirstOrDefault(known => HerdrClaudeFolders.Same(known, account.Folder.Trim()));

            return folder is null ? null : ReadCache(Path.Combine(folder, CacheFile));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The Claude folder holding the session's transcript, the one written last when an
    /// account switch left a copy in more than one; null when none does.</summary>
    private static string? FolderOfSession(IReadOnlyList<string> folders, string? sessionId)
    {
        if (!Guid.TryParse(sessionId, out _)) return null;

        return folders
            .Select(folder => (Folder: folder, Projects: Path.Combine(folder, "projects")))
            .Where(candidate => Directory.Exists(candidate.Projects))
            .SelectMany(candidate => Directory.EnumerateDirectories(candidate.Projects)
                .Select(project => new FileInfo(Path.Combine(project, $"{sessionId.Trim()}.jsonl")))
                .Where(transcript => transcript.Exists)
                .Select(transcript => (candidate.Folder, transcript.LastWriteTimeUtc)))
            .OrderByDescending(found => found.LastWriteTimeUtc)
            .Select(found => found.Folder)
            .FirstOrDefault();
    }

    private static PlanUsage? ReadCache(string path)
    {
        if (!File.Exists(path)) return null;

        // The status line renames a new file over this one, which a reader sharing less would block.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var document = JsonDocument.Parse(stream);

        return document.RootElement.ValueKind is JsonValueKind.Object
            && Number(document.RootElement, "sevenDay") is { } percent and >= 0
            && Number(document.RootElement, "sevenDayResets") is { } resets
            && resets > 0
            && resets <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                ? new PlanUsage(percent, DateTimeOffset.FromUnixTimeMilliseconds((long)resets))
                : null;
    }

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Number && value.TryGetDouble(out var number)
            ? number
            : null;
}
