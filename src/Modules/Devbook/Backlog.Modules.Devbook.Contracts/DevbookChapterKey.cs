using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// The one name a Devbook chapter has on every device (local ADR 0087 §8): the area's
/// <em>conventional</em> folder (<c>.arc42</c>, <c>.domain</c>, …), never the configured
/// one, which moves per machine, followed by the chapter's path within the configured
/// folder. An <c>instructions</c> path matches no area and comes back unchanged.
/// <see cref="Canonical"/> is idempotent by shape: a path already under any conventional
/// folder returns untouched, so stores canonicalize on every load and write. Pure and total.
/// </summary>
public static class DevbookChapterKey
{
    /// <summary>The menu presents <c>.agents</c> as <c>.agent</c> so the three
    /// instruction roots read alike, so a selection can name a folder the
    /// repository spells differently. One file, one key: the short spelling
    /// folds into the long one.</summary>
    private const string ShortAgentsFolder = ".agent/";

    private const string AgentsFolder = ".agents/";

    /// <summary>
    /// The conventional folder of each area that has one, keyed the way the area
    /// catalog names it; <c>instructions</c> is absent by construction.
    /// <para>
    /// The legacy root folder (<c>.arc42</c>) rather than the devbook default
    /// (<c>.devbook/arc42</c>): stored and synced remarks are keyed by it, so a key must
    /// not follow the default's move. A <c>.devbook/arc42/…</c> path canonicalizes to <c>.arc42/…</c>.
    /// </para>
    /// </summary>
    private static readonly Dictionary<string, string> DefaultFolderPaths =
        DevbookFolderSetting.Defaults()
            .Where(folder => !string.IsNullOrWhiteSpace(folder.LegacyRelativePath))
            .ToDictionary(folder => NormalizeAreaKey(folder.Key), folder => folder.LegacyRelativePath, StringComparer.OrdinalIgnoreCase);

    /// <summary>The same folders as values, for the "is this already canonical?"
    /// test that has to ask about every area at once rather than about one.</summary>
    private static readonly string[] ConventionalFolders = [.. DefaultFolderPaths.Values];

    /// <summary>One spelling for a path: forward slashes, no anchor, no leading
    /// <c>./</c> or <c>/</c>, no surrounding whitespace. The anchor is dropped
    /// rather than honoured because a chapter is a file — a heading inside it is
    /// the same file, and the Domain view names sections as
    /// <c>path#anchor</c>.</summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;

        var forward = path.Replace('\\', '/').Trim();

        var anchor = forward.IndexOf('#', StringComparison.Ordinal);
        if (anchor >= 0) forward = forward[..anchor].Trim();

        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];

        return forward.TrimStart('/');
    }

    /// <summary>Areas are named without the dot everywhere the menu and the area
    /// catalog speak, but a caller holding a configured folder key (<c>.arc42</c>)
    /// is naming the same area and should not have to translate first.</summary>
    public static string NormalizeAreaKey(string? areaKey) =>
        string.IsNullOrWhiteSpace(areaKey) ? string.Empty : areaKey.Trim().TrimStart('.').ToLowerInvariant();

    /// <summary>
    /// The one name this chapter has on every device: the path spelled one way (the
    /// <c>.agent</c> fold first), as is when under a conventional folder, else with the
    /// conventional folder of the most specific configured folder that claims it.
    /// </summary>
    /// <param name="chapterPath">The path as whoever holds it spells it: an area store's
    /// document path, a menu selection, or a stored remark's key.</param>
    /// <param name="folders">The repository's configured folders; null or empty means the conventional ones.</param>
    public static string Canonical(string? chapterPath, IReadOnlyList<DevbookFolderSetting>? folders = null)
    {
        var normalized = FoldShortAgentsFolder(Normalize(chapterPath));
        if (normalized.Length == 0) return string.Empty;

        if (IsUnderAConventionalFolder(normalized)) return normalized;

        foreach (var (prefix, areaKey) in MatchOrder(folders))
        {
            if (!StartsWithSegment(normalized, prefix)) continue;
            if (!DefaultFolderPaths.TryGetValue(areaKey, out var conventional)) continue;

            var within = normalized[(prefix.Length + 1)..];

            // A prefix that claimed the whole path names the folder itself rather
            // than a chapter in it. Nothing to key, so nothing to rewrite.
            return within.Length == 0 ? normalized : conventional + "/" + within;
        }

        return normalized;
    }

    /// <summary>
    /// The one name this chapter has on every device, in a repository that also lists
    /// review folders: a conventional-folder name as is; else a section's configured
    /// folder gives the section's key; else a review folder gives the path itself, spelled
    /// as the registry lists it; else <see cref="Canonical(string?, IReadOnlyList{DevbookFolderSetting}?)"/>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-one-file-keeps-one-key-the-sections-first (local ADR 0089 §5)</remarks>
    public static string Canonical(string? chapterPath, IReadOnlyList<DevbookFolderSetting>? folders, IReadOnlyCollection<string>? reviewFolders)
    {
        if (reviewFolders is not { Count: > 0 }) return Canonical(chapterPath, folders);

        var normalized = FoldShortAgentsFolder(Normalize(chapterPath));
        if (normalized.Length == 0 || IsUnderAConventionalFolder(normalized)) return normalized;

        foreach (var (prefix, areaKey) in ConfiguredFolders(folders))
        {
            if (!StartsWithSegment(normalized, prefix)) continue;

            return conventionalWithin(areaKey, normalized[(prefix.Length + 1)..]);
        }

        foreach (var reviewFolder in reviewFolders.OrderByDescending(folder => folder.Length))
        {
            if (ReviewFolderPath.Within(reviewFolder, normalized) is not { Length: > 0 } within) continue;

            return $"{reviewFolder.Replace('\\', '/').Trim().Trim('/')}/{within}";
        }

        return Canonical(normalized, folders);

        static string conventionalWithin(string areaKey, string within) =>
            DefaultFolderPaths.TryGetValue(areaKey, out var conventional) ? $"{conventional}/{within}" : within;
    }

    /// <summary>The folders each section actually reads from, longest first: its
    /// effective path, its devbook default and its root-layout folder — never the
    /// undotted alias, which is the fallback a review folder outranks.</summary>
    private static IEnumerable<(string Prefix, string AreaKey)> ConfiguredFolders(IReadOnlyList<DevbookFolderSetting>? folders) =>
        DevbookFolderSetting.Normalize(folders)
            .Where(folder => DefaultFolderPaths.ContainsKey(NormalizeAreaKey(folder.Key)))
            .SelectMany(folder => folder.SpelledPaths
                .Select(path => Normalize(path).TrimEnd('/'))
                .Where(path => path.Length > 0 && !Path.IsPathRooted(path))
                .Select(path => (Prefix: path, AreaKey: NormalizeAreaKey(folder.Key))))
            .OrderByDescending(candidate => candidate.Prefix.Length)
            .ThenBy(candidate => candidate.AreaKey, StringComparer.Ordinal);

    /// <summary>
    /// Whether this path is already spelled against an area's conventional
    /// folder, and so is already the name every device knows the chapter by.
    /// <para>
    /// Tested against every area's conventional folder rather than the one whose
    /// configured folder would claim the path, which is the point: it is what
    /// makes the answer independent of this machine's settings, and therefore
    /// what makes a second pass a no-op whatever those settings are.
    /// </para>
    /// </summary>
    private static bool IsUnderAConventionalFolder(string path) =>
        ConventionalFolders.Any(folder => StartsWithSegment(path, folder));

    /// <summary>The menu presents <c>.agents</c> as <c>.agent</c> so the three
    /// instruction roots read alike, so a selection can name a folder the
    /// repository spells differently. One file, one key.</summary>
    private static string FoldShortAgentsFolder(string path) =>
        path.StartsWith(ShortAgentsFolder, StringComparison.OrdinalIgnoreCase)
            ? AgentsFolder + path[ShortAgentsFolder.Length..]
            : path;

    /// <summary>
    /// The folder names a selection may carry for one area, most specific first,
    /// or nothing for an area whose root is the repository itself: the configured path,
    /// its last segment (what a reader of a folder off the clone emits) and the
    /// conventional folder. A rooted override contributes only its last segment.
    /// </summary>
    public static IReadOnlyList<string> FolderPrefixes(string? areaKey, string? folderPath)
    {
        var area = NormalizeAreaKey(areaKey);
        var prefixes = new List<string>();

        Add(folderPath);
        Add(DefaultFolderPaths.GetValueOrDefault(area));
        if (DefaultFolderPaths.ContainsKey(area))
        {
            foreach (var name in DevbookPaths.FolderSpellings(area)) Add($"{DevbookFolderSetting.DevbookRoot}/{name}");
        }

        return prefixes;

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            var normalized = Normalize(path).TrimEnd('/');

            // A rooted override names somewhere off the clone entirely, so the
            // whole of it is not a prefix any selection carries; its last segment
            // still is, because that is the folder the reader walked.
            if (!Path.IsPathRooted(normalized)) AddPrefix(normalized);

            var lastSeparator = normalized.LastIndexOf('/');
            if (lastSeparator >= 0) AddPrefix(normalized[(lastSeparator + 1)..]);
        }

        void AddPrefix(string prefix)
        {
            AddOne(prefix);

            // The panels trim the leading dot when they present an area, so a
            // selection can name the same folder undotted. Kept after the dotted
            // spelling because the resolver's Candidates reads the two in
            // opposite orders.
            if (prefix.StartsWith('.')) AddOne(prefix[1..]);
        }

        void AddOne(string prefix)
        {
            if (prefix.Length > 0 && !prefixes.Contains(prefix, StringComparer.OrdinalIgnoreCase)) prefixes.Add(prefix);
        }
    }

    /// <summary>
    /// Every area's folder spellings in one list, longest first, so a path is claimed
    /// by the most specific folder; within a length the per-area order decides, then
    /// the area key alphabetically, so the key never rests on sort stability.
    /// A folder switched off still contributes: a remark filed against it still needs a name.
    /// </summary>
    private static IEnumerable<(string Prefix, string AreaKey)> MatchOrder(IReadOnlyList<DevbookFolderSetting>? folders) =>
        DevbookFolderSetting.Normalize(folders)
            .SelectMany(folder => FolderPrefixes(folder.Key, folder.EffectivePath)
                .Select((prefix, rank) => (Prefix: prefix, AreaKey: NormalizeAreaKey(folder.Key), Rank: rank)))
            .OrderByDescending(candidate => candidate.Prefix.Length)
            .ThenBy(candidate => candidate.Rank)
            .ThenBy(candidate => candidate.AreaKey, StringComparer.Ordinal)
            .Select(candidate => (candidate.Prefix, candidate.AreaKey));

    /// <summary>Whether a path lies under a folder, rather than merely starting
    /// with the same letters: <c>.arc42-old/x.md</c> is not in <c>.arc42</c>.
    /// Public because <c>DevbookChapterResolver</c> asks the same question of the
    /// same prefix list, and two copies of this test drifting apart is how a
    /// remark and the chapter it is about would come to disagree again.</summary>
    public static bool StartsWithSegment(string path, string segment) =>
        path.Length > segment.Length
        && path[segment.Length] == '/'
        && path.StartsWith(segment, StringComparison.OrdinalIgnoreCase);
}
