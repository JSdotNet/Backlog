using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// Which chapters are workflow subjects, so the panels that draw a state and the
/// MCP tools that set one agree on it.
/// </summary>
public static class DevbookSubjects
{
    private static readonly string[] IndexFiles = ["README.md", "index.md"];

    /// <summary>A kind's name in the contract — <c>proposal</c>, <c>decision</c>,
    /// <c>debt</c> — which is also how every file and wire format Backlog writes
    /// spells it, so a state reads the same in the store's file, on the wire and
    /// over MCP.</summary>
    public static string KindName(DevbookSubjectKind kind) => kind switch
    {
        DevbookSubjectKind.Proposal => "proposal",
        DevbookSubjectKind.Decision => "decision",
        DevbookSubjectKind.Debt => "debt",
    };

    /// <summary>The kind a contract name stands for. Exact and lower-case, as the
    /// contract writes it: a name it does not write is no kind.</summary>
    public static bool TryParseKind(string? name, out DevbookSubjectKind kind)
    {
        foreach (var candidate in Enum.GetValues<DevbookSubjectKind>())
        {
            if (string.Equals(KindName(candidate), name, StringComparison.Ordinal))
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>
    /// The subject kind a chapter path is, or null: a Markdown file directly in
    /// <c>arc42/adr/</c> or <c>arc42/tdr/</c> in either layout, or in an <c>adr</c> or <c>tdr</c>
    /// folder of a review folder; never <c>adr/guidelines/</c>,
    /// <c>adr/history/</c>, an index or a proposal.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-only-a-record-in-adr-or-tdr-carries-a-state</remarks>
    /// <param name="chapterPath">The chapter's key, as <see cref="DevbookChapterKey.Canonical"/> gives it with the section folders.</param>
    /// <param name="reviewFolders">The review folders as the registry stores them; null or empty for the devbook's records alone.</param>
    public static DevbookSubjectKind? Classify(string? chapterPath, IReadOnlyCollection<string>? reviewFolders = null)
    {
        var normalized = DevbookChapterKey.Normalize(chapterPath);
        var devbook = DevbookFolderSetting.DevbookRoot + "/";
        var within = normalized.StartsWith(devbook, StringComparison.OrdinalIgnoreCase)
            ? "." + normalized[devbook.Length..]
            : normalized;

        return RecordIn(within, ".arc42/adr/") ? DevbookSubjectKind.Decision
            : RecordIn(within, ".arc42/tdr/") ? DevbookSubjectKind.Debt
            : InAReviewFolder(normalized, reviewFolders) ? RecordInReviewFolder(normalized)
            : null;
    }

    private static bool InAReviewFolder(string path, IReadOnlyCollection<string>? reviewFolders) =>
        reviewFolders is { Count: > 0 } && reviewFolders.Any(folder => ReviewFolderPath.Contains(folder, path));

    /// <summary>The kind a review folder's file is by the folder directly holding it:
    /// <c>adr</c> a decision record, <c>tdr</c> a debt record, nothing else a
    /// record.</summary>
    private static DevbookSubjectKind? RecordInReviewFolder(string path)
    {
        var name = path.LastIndexOf('/');
        if (name <= 0) return null;

        var parent = path[..name];
        var folder = parent[(parent.LastIndexOf('/') + 1)..];

        return folder.ToLowerInvariant() switch
        {
            "adr" when RecordIn(path, parent + "/") => DevbookSubjectKind.Decision,
            "tdr" when RecordIn(path, parent + "/") => DevbookSubjectKind.Debt,
            _ => null
        };
    }

    private static bool RecordIn(string path, string folder)
    {
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return false;

        var name = path[folder.Length..];

        return name.Length > 0
            && !name.Contains('/', StringComparison.Ordinal)
            && name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            && !IndexFiles.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}
