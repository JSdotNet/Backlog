using System.Diagnostics.CodeAnalysis;

namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// What a review folder may be, and the one way it is spelled (local ADR 0077 §1).
/// <para>
/// A review folder is a repository-relative folder outside the devbook that Backlog
/// shows for reading and remarks. The list is a shared field on the repository's
/// registry row, so a path has to mean the same folder on every device: relative,
/// forward slashes, no leading or trailing slash. The rules are the requirement
/// <c>.devbook/domain/devbook/requirements.md#requirement-a-review-folder-is-a-path-inside-the-repository</c>.
/// </para>
/// <para>
/// In the kernel beside <see cref="DevbookPaths"/> because two sides read it without
/// referencing each other: the GitHub technology project validates the list it stores,
/// and Devbook decides which files a review folder holds. Pure: nothing here asks the
/// disk.
/// </para>
/// </summary>
public static class ReviewFolderPath
{
    /// <summary>Why an empty path, or the repository's root, is refused.</summary>
    public const string RepositoryItself = "Name a folder inside the repository, not the repository itself.";

    /// <summary>Why an absolute or rooted path is refused.</summary>
    public const string NotRelative = "A review folder is a path inside the repository, not an absolute one.";

    /// <summary>Why a path with a <c>.</c>, <c>..</c> or empty segment is refused.</summary>
    public const string BadSegment = "A review folder is a path inside the repository: it cannot have a '.', '..' or empty part.";

    /// <summary>Why <c>.devbook/</c>, a legacy root devbook folder, or a folder inside
    /// either is refused.</summary>
    public const string InsideDevbook = "That folder is already part of the devbook.";

    /// <summary>Why the backlog folder is refused.</summary>
    public const string InsideBacklog = "That folder is the backlog's own.";

    /// <summary>Why a path through <c>.git</c> is refused.</summary>
    public const string NeverRead = "The devbook never reads '.git'.";

    /// <summary>Why a folder the repository already lists, in any case, is refused.</summary>
    public const string AlreadyListed = "That folder is already listed.";

    private const string GitFolder = ".git";

    /// <summary>
    /// The path as it is saved, or the reason it is refused.
    /// <para>
    /// <c>defaults\guides\</c> reads as <c>defaults/guides</c>. The checks run in the
    /// requirement's order, so a path that breaks two rules is refused for the first.
    /// </para>
    /// </summary>
    /// <param name="input">The path as the person typed it.</param>
    /// <param name="existing">The review folders the repository already lists; a path
    /// equal to one of them without regard to case is refused.</param>
    /// <param name="path">The saved spelling when the path is accepted.</param>
    /// <param name="reason">The sentence the settings screen shows when it is refused.</param>
    public static bool TryNormalize(
        string? input,
        IEnumerable<string>? existing,
        [NotNullWhen(true)] out string? path,
        [NotNullWhen(false)] out string? reason)
    {
        path = null;
        reason = Refusal(input, existing, out var normalized);
        if (reason is not null) return false;

        path = normalized;
        return true;
    }

    /// <summary>
    /// Whether <paramref name="filePath"/> lies inside <paramref name="folder"/>, by whole
    /// segments and without regard to case: <c>defaults/x.md</c> is inside
    /// <c>defaults</c>, <c>defaults-old/x.md</c> is not, and the folder itself is not a
    /// file inside it.
    /// </summary>
    public static bool Contains(string? folder, string? filePath) => Within(folder, filePath) is not null;

    /// <summary>
    /// The path of <paramref name="filePath"/> inside <paramref name="folder"/> —
    /// <c>guides/setup.md</c> for <c>defaults/guides/setup.md</c> in <c>defaults</c> —
    /// or null when the file does not lie inside it by <see cref="Contains"/>'s rule.
    /// Both are read with forward slashes and no leading or trailing slash first, so
    /// the answer never depends on how either was spelled.
    /// </summary>
    public static string? Within(string? folder, string? filePath)
    {
        var root = Spelled(folder);
        var file = Spelled(filePath);

        return root.Length > 0
            && file.Length > root.Length + 1
            && file[root.Length] == '/'
            && file.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? file[(root.Length + 1)..]
                : null;
    }

    /// <summary>Whether two spellings name the same folder: without regard to case,
    /// the separator, or a leading or trailing slash. An empty spelling names no
    /// folder, so it is never the same as anything.</summary>
    public static bool Same(string? a, string? b)
    {
        var left = Spelled(a);

        return left.Length > 0 && string.Equals(left, Spelled(b), StringComparison.OrdinalIgnoreCase);
    }

    private static string? Refusal(string? input, IEnumerable<string>? existing, out string normalized)
    {
        normalized = string.Empty;

        var trimmed = input?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return RepositoryItself;

        // A leading separator roots the path on this machine's drive, and a colon is a
        // drive letter (C:\…, or the drive-relative C:…): neither names the same folder
        // on another device.
        if (trimmed[0] is '/' or '\\' || trimmed.Contains(':', StringComparison.Ordinal)) return NotRelative;

        var forward = trimmed.Replace('\\', '/').TrimEnd('/');
        var segments = forward.Split('/');

        if (segments.Any(segment => string.IsNullOrWhiteSpace(segment) || segment is "." or "..")) return BadSegment;

        if (string.Equals(segments[0], DevbookPaths.DevbookRoot, StringComparison.OrdinalIgnoreCase)) return InsideDevbook;

        switch (DevbookFolders.FromPath(forward))
        {
            case DevbookFolder.Backlog: return InsideBacklog;
            case not DevbookFolder.Unknown: return InsideDevbook;
        }

        if (segments.Any(segment => string.Equals(segment, GitFolder, StringComparison.OrdinalIgnoreCase))) return NeverRead;

        if ((existing ?? []).Any(listed => Same(listed, forward))) return AlreadyListed;

        normalized = forward;
        return null;
    }

    /// <summary>A path with forward slashes and no leading or trailing slash, for
    /// comparing two spellings.</summary>
    private static string Spelled(string? path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim().Replace('\\', '/').Trim('/');
}
