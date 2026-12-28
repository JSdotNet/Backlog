namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// One configured devbook folder: which area it is, what it is called, where
/// it conventionally sits, and whether somebody has pointed it somewhere else.
/// Devbook's published language, in the kernel so the GitHub technology project
/// that stores the list references no module (local ADR 0085 §9).
/// </summary>
public sealed record DevbookFolderSetting(string Key, string DisplayName, string DefaultRelativePath, bool SupportsPathOverride = true)
{
    /// <summary>The folder every section lives under in the devbook layout.</summary>
    public const string DevbookRoot = DevbookPaths.DevbookRoot;

    public bool Enabled { get; init; } = true;

    /// <summary>Optional repository-relative or absolute override. Null means the
    /// conventional folder is used: <see cref="DefaultRelativePath"/>, or
    /// <see cref="LegacyRelativePath"/> in a repository that has not moved to
    /// <c>.devbook/</c> yet.</summary>
    public string? Path { get; init; }

    /// <summary>
    /// Where the section sat at the repository root before the devbook layout —
    /// <c>.arc42</c> for <c>.devbook/arc42</c> — or empty for a section with no
    /// folder of its own. The fallback an unconfigured folder is looked for in (local
    /// ADR 0089 §2), and the prefix of every canonical chapter key, so remarks already
    /// filed against <c>.arc42/…</c> are not orphaned.
    /// </summary>
    public string LegacyRelativePath { get; init; } = string.Empty;

    /// <summary>The folder a resolution actually found, when that is not the one
    /// <see cref="Path"/> or the default names — the legacy root folder, or the area's
    /// other name under <c>.devbook/</c>. Set only
    /// on the copy a <c>DevbookFolderLocation</c> carries; never stored.</summary>
    public string? ResolvedPath { get; init; }

    public string EffectivePath =>
        ResolvedPath ?? (string.IsNullOrWhiteSpace(Path) ? DefaultRelativePath : Path.Trim());

    /// <summary>The folders a resolution tries, in order: the override alone when
    /// there is one, otherwise <see cref="ConventionalPaths"/>.</summary>
    public IReadOnlyList<string> CandidatePaths =>
        !string.IsNullOrWhiteSpace(Path) || string.IsNullOrEmpty(LegacyRelativePath)
            ? [EffectivePath]
            : ConventionalPaths;

    /// <summary>Every folder the section is kept in by convention, in reading order: each
    /// name its area has under <c>.devbook/</c> (<see cref="DevbookPaths.FolderSpellings"/>),
    /// then the legacy root folder. Empty for a section with no folder of its own.</summary>
    public IReadOnlyList<string> ConventionalPaths =>
        string.IsNullOrEmpty(LegacyRelativePath)
            ? []
            : [.. DevbookPaths.FolderSpellings(LegacyRelativePath.TrimStart('.')).Select(name => $"{DevbookRoot}/{name}"), LegacyRelativePath];

    /// <summary>Every folder a path into the section may be spelled against: the one it is
    /// read from, then <see cref="ConventionalPaths"/>, each once.</summary>
    public IReadOnlyList<string> SpelledPaths =>
        [.. ConventionalPaths.Prepend(EffectivePath).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static List<DevbookFolderSetting> Defaults() =>
    [
        new("instructions", "Instructions", string.Empty, SupportsPathOverride: false),
        // Each folder after the one it builds on: architecture, the domain inside
        // it, the technology under both, the design over them, then AI.
        Area(DevbookPaths.ArchitectureArea, "Architecture"),
        Area("domain", "Domain"),
        Area("tech", "Technology"),
        Area("design", "Design"),
        // The AI adoption record. Last, after the registry it links into: a `.ai`
        // chapter points at the `.tech` chapter for the tool under it, never the
        // other way round, so the folder reads after the one it depends on.
        Area("ai", "AI")
    ];

    /// <summary>A section keyed by its legacy root folder (the key is a stored
    /// value, so it did not move) and defaulting to its folder under
    /// <c>.devbook/</c>.</summary>
    private static DevbookFolderSetting Area(string name, string displayName) =>
        new($".{name}", displayName, $"{DevbookRoot}/{name}") { LegacyRelativePath = $".{name}" };

    public static List<DevbookFolderSetting> Normalize(IEnumerable<DevbookFolderSetting>? configured)
    {
        var byKey = (configured ?? []).ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);

        return
        [
            .. Defaults().Select(folder =>
                byKey.TryGetValue(folder.Key, out var existing)
                    ? folder with
                    {
                        Enabled = existing.Enabled,
                        Path = ConfiguredOverride(folder, existing.Path)
                    }
                    : folder)
        ];
    }

    /// <summary>
    /// The override a configured value really carries, or null when it carries none.
    /// A value naming one of the section's <see cref="ConventionalPaths"/>
    /// folds to null: keeping it would read as a choice and pin that layout.
    /// </summary>
    private static string? ConfiguredOverride(DevbookFolderSetting folder, string? configured)
    {
        if (!folder.SupportsPathOverride || string.IsNullOrWhiteSpace(configured)) return null;

        var trimmed = configured.Trim();

        // Only the conventional relative folder folds. A rooted path ending in the
        // same segment names somewhere else that happens to be called the same
        // thing, and dropping it would silently move the folder back to the clone.
        // System.IO.Path is spelled out because this record has a Path of its own,
        // which the simple name would bind to first.
        if (string.IsNullOrEmpty(folder.DefaultRelativePath) || System.IO.Path.IsPathRooted(trimmed)) return trimmed;

        var comparable = Comparable(trimmed);
        var conventional = folder.ConventionalPaths.Prepend(folder.DefaultRelativePath)
            .Any(path => string.Equals(comparable, Comparable(path), StringComparison.OrdinalIgnoreCase));

        return conventional ? null : trimmed;

        // Both separators are folded to one rather than to
        // Path.DirectorySeparatorChar, because this compares two written paths
        // instead of building one: a setting typed as ".arc42/" on Windows is the
        // same folder as ".arc42\", whichever machine reads the file back.
        static string Comparable(string path) => path.Replace('\\', '/').TrimEnd('/');
    }
}
