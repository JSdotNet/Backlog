using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Quality;

/// <summary>The kinds of claim the Quality tab counts: a requirement, an invariant,
/// or a quality scenario of arc42's quality document.</summary>
public enum DevbookQualityKind
{
    Requirement,
    Invariant,
    Quality
}

/// <summary>
/// The levels the Quality tab reads a claim against: the testing level each flag
/// blocks from, the names of the four testing levels, the levels a test reaches, and
/// the levels a claim of a folder and kind is expected at — each devbook's own,
/// copied because <c>trace.json</c> carries a flag's severity but not its level.
/// </summary>
public static class DevbookQualityLevels
{
    /// <summary>The lowest and highest testing level a repository can be at.</summary>
    public const int Lowest = 1;
    public const int Highest = 4;

    /// <summary>
    /// Devbook's <c>BLOCKS_FROM</c>, verbatim and in its order, from
    /// <c>.devbook/_tools/devbook-meta/trace.mjs</c>: the testing level from which each
    /// flag fails the check. A change upstream is copied here; a test pins the list.
    /// </summary>
    public static IReadOnlyList<(string Flag, int Level)> BlocksFromTable { get; } =
    [
        ("no test linked", 2),
        ("wrong level", 2),
        ("linked test missing", 2),
        ("skipped", 2),
        ("failed", 2),
        ("name drift", 3),
        ("no run", 3),
        ("stale run", 3),
        ("vacuous", 4),
        ("miswired", 4),
        ("inconclusive", 4)
    ];

    /// <summary>The levels a test reaches, lowest first (devbook's <c>testLevels()</c>).</summary>
    public static IReadOnlyList<string> TestLevels { get; } = ["unit", "seam", "integration", "e2e"];

    /// <summary>The levels a quality scenario's measurement reaches (devbook's <c>QUALITY_TEST_LEVELS</c>).</summary>
    public static IReadOnlyList<string> QualityLevels { get; } = ["count", "bench"];

    public const string E2e = "e2e";

    private static readonly string[] LevelNames = ["Foundation", "Traceable", "Reviewable", "Guarded"];

    /// <summary>The testing level from which the flag blocks; null for a flag devbook
    /// does not list, which blocks no level.</summary>
    public static int? BlocksFrom(string flag) => Order(flag) is { } index ? BlocksFromTable[index].Level : null;

    /// <summary>The flag's place in <see cref="BlocksFromTable"/>, which breaks ties
    /// between flags blocking from the same level; null for a flag it does not list.</summary>
    public static int? Order(string flag)
    {
        ArgumentNullException.ThrowIfNull(flag);

        for (var i = 0; i < BlocksFromTable.Count; i++)
        {
            if (string.Equals(BlocksFromTable[i].Flag, flag, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return null;
    }

    /// <summary>The name of a testing level: 1 Foundation, 2 Traceable, 3 Reviewable, 4 Guarded.</summary>
    public static string Name(int level) =>
        level is >= Lowest and <= Highest
            ? LevelNames[level - 1]
            : throw new ArgumentOutOfRangeException(nameof(level), level, "A testing level runs from 1 to 4.");

    /// <summary>A testing level held to the ladder: below 1 is 1, above 4 is 4.</summary>
    public static int Clamp(int testingLevel) => Math.Clamp(testingLevel, Lowest, Highest);

    /// <summary>
    /// The levels a claim of the folder and kind is expected at, per devbook's
    /// <c>metadata.mjs</c>: a domain requirement at seam, integration or e2e, a domain
    /// invariant at unit, a design requirement at e2e, an arc42 quality scenario by count
    /// or bench. Empty for a folder and kind devbook expects nothing of.
    /// </summary>
    public static IReadOnlyList<string> Expected(string folder, DevbookQualityKind kind)
    {
        ArgumentNullException.ThrowIfNull(folder);

        return (folder.ToLowerInvariant(), kind) switch
        {
            ("domain", DevbookQualityKind.Requirement) => ["seam", "integration", "e2e"],
            ("domain", DevbookQualityKind.Invariant) => ["unit"],
            ("design", DevbookQualityKind.Requirement) => ["e2e"],
            ("arc42", DevbookQualityKind.Quality) => QualityLevels,
            _ => []
        };
    }

    /// <summary>
    /// The levels devbook's check holds a claim of the folder and kind to — its
    /// <c>expectedTestLevels</c>, which knows only the behaviour chapters: a domain
    /// requirement or invariant and a design requirement. Empty for an arc42 quality
    /// scenario, which may name any level and is never flagged for it; its count or
    /// bench is <see cref="Expected"/>'s, for the bar alone.
    /// </summary>
    public static IReadOnlyList<string> CheckExpected(string folder, DevbookQualityKind kind) =>
        kind == DevbookQualityKind.Quality ? [] : Expected(folder, kind);

    /// <summary>The kind a trace row's or chapter's <c>type</c> names; null for any
    /// other type, which is no claim.</summary>
    public static DevbookQualityKind? KindOf(string? type) => type?.ToLowerInvariant() switch
    {
        "requirement" => DevbookQualityKind.Requirement,
        "invariant" => DevbookQualityKind.Invariant,
        "quality" => DevbookQualityKind.Quality,
        _ => null
    };

    /// <summary><c>error</c> when the flag blocks at or below the testing level, as
    /// devbook's trace writes it; else <c>warning</c>, an unlisted flag included.</summary>
    public static string Severity(string flag, int testingLevel) =>
        BlocksFrom(flag) is { } level && level <= testingLevel ? "error" : "warning";

    /// <summary>
    /// The flags a claim raises from its chapter alone, with no trace to read: <c>no
    /// test linked</c> when it is held to a level but has no link and no <c>Proved by:</c> journey, and
    /// <c>wrong level</c> when its links reach none of the levels it is expected at — a
    /// journey counting as <c>e2e</c>. Then the flags the viewer read elsewhere, such as
    /// <c>no run</c> and <c>stale run</c> from the journeys' runs. Each takes the
    /// severity the testing level gives it. As in devbook's trace, a claim held to no
    /// level — <paramref name="expectedLevels"/> empty — raises neither. A journey stands
    /// for the <c>e2e</c> link devbook derives from its spec; one whose spec is not written
    /// yet is flagged by the trace and not here.
    /// </summary>
    /// <param name="expectedLevels">The levels the check holds it to: <see cref="CheckExpected"/>.</param>
    /// <param name="linkLevels">The level of each <c>tests</c> link, one per link; a
    /// malformed link's is empty and counts as a link at no level.</param>
    public static IReadOnlyList<DevbookTraceFlag> CheckFlags(
        IReadOnlyList<string> linkLevels,
        int journeyCount,
        IReadOnlyList<string> expectedLevels,
        int testingLevel,
        IEnumerable<string>? carried = null)
    {
        ArgumentNullException.ThrowIfNull(linkLevels);
        ArgumentNullException.ThrowIfNull(expectedLevels);

        var flags = new List<string>();
        var known = linkLevels.Where(IsKnownLevel).ToList();
        if (expectedLevels.Count > 0 && linkLevels.Count == 0 && journeyCount == 0) flags.Add("no test linked");
        if (expectedLevels.Count > 0 && known.Count > 0)
        {
            var reached = journeyCount > 0 ? [.. known, E2e] : known;
            if (!reached.Any(level => expectedLevels.Contains(level, StringComparer.OrdinalIgnoreCase))) flags.Add("wrong level");
        }

        if (carried is not null) flags.AddRange(carried.Where(flag => !flags.Contains(flag, StringComparer.OrdinalIgnoreCase)));

        return [.. flags.Select(flag => new DevbookTraceFlag(flag, Severity(flag, testingLevel)))];
    }

    /// <summary>The segment of a stacked bar a quality scenario's count or bench measurement counts in.</summary>
    public const string CountOrBench = "count/bench";

    /// <summary>The segment of a stacked bar the claims that link no test count in.</summary>
    public const string NoTest = "no test";

    /// <summary>The segments a claim counts in by its highest linked level, lowest
    /// first: the test levels, then a measurement, which ranks above any test.</summary>
    public static IReadOnlyList<string> SegmentLevels { get; } = ["unit", "seam", "integration", "e2e", CountOrBench];

    /// <summary>The rank of a level among <see cref="SegmentLevels"/> — <c>count</c> and
    /// <c>bench</c> share <see cref="CountOrBench"/>'s; null for an unknown level.</summary>
    public static int? Rank(string level)
    {
        ArgumentNullException.ThrowIfNull(level);

        if (QualityLevels.Contains(level, StringComparer.OrdinalIgnoreCase)) return SegmentLevels.Count - 1;
        for (var i = 0; i < TestLevels.Count; i++)
        {
            if (string.Equals(TestLevels[i], level, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return null;
    }

    /// <summary>Whether the level is one a test or a measurement reaches.</summary>
    public static bool IsKnownLevel(string level) =>
        TestLevels.Contains(level, StringComparer.OrdinalIgnoreCase) || QualityLevels.Contains(level, StringComparer.OrdinalIgnoreCase);
}
