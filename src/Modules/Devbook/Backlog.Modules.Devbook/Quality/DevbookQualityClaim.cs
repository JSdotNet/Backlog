using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Quality;

/// <summary>
/// One claim the Quality tab counts — a requirement, an invariant or a quality
/// scenario — as plain values, so the viewer can build it from a trace row or, with
/// no trace, from the chapter itself.
/// </summary>
/// <param name="Address">The chapter's address, <c>&lt;path&gt;#&lt;anchor&gt;</c>.</param>
/// <param name="Title">The chapter's heading.</param>
/// <param name="Boundary">The key of the boundary it belongs to:
/// <see cref="DevbookQuality.ArchitectureKey"/>, or its bounded context's name.</param>
/// <param name="LinkedLevels">The distinct levels its tests reach, <c>e2e</c> included
/// when a <c>Proved by:</c> journey proves it.</param>
/// <param name="ExpectedLevels">The levels its folder and kind expect, per
/// <see cref="DevbookQualityLevels.Expected"/>.</param>
/// <param name="Flags">Every flag raised on it: the trace row's, or without a trace the
/// <see cref="DevbookQualityLevels.CheckFlags">check flags</see>.</param>
/// <param name="Rung">How far its proof reached; never past <see cref="DevbookProofRung.Linked"/>
/// without a trace.</param>
/// <param name="Traced">Whether a trace row speaks for it.</param>
public sealed record DevbookQualityClaim(
    string Address,
    string Title,
    DevbookQualityKind Kind,
    string Boundary,
    IReadOnlyList<string> LinkedLevels,
    IReadOnlyList<string> ExpectedLevels,
    IReadOnlyList<DevbookTraceFlag> Flags,
    DevbookProofRung Rung,
    bool Traced)
{
    /// <summary>The distinct known levels its tests reach, lowest first.</summary>
    public IReadOnlyList<string> Levels =>
        [.. LinkedLevels
            .Where(DevbookQualityLevels.IsKnownLevel)
            .Select(level => level.ToLowerInvariant())
            .Distinct()
            .OrderBy(level => DevbookQualityLevels.Rank(level))];

    /// <summary>Whether any of its tests reaches a known level.</summary>
    public bool IsLinked => Levels.Count > 0;

    /// <summary>The segment it counts in by its highest linked level — one of
    /// <see cref="DevbookQualityLevels.SegmentLevels"/> — or <see cref="DevbookQualityLevels.NoTest"/>.</summary>
    public string Segment => HighestRank is { } rank ? DevbookQualityLevels.SegmentLevels[rank] : DevbookQualityLevels.NoTest;

    /// <summary>Whether it is linked, but its highest linked level is below the lowest
    /// level its kind is expected at; for a quality scenario, no count or bench measures it.</summary>
    public bool IsBelowLevel =>
        HighestRank is { } highest
        && ExpectedLevels.Select(DevbookQualityLevels.Rank).Min() is { } lowest
        && highest < lowest;

    private int? HighestRank => Levels.Select(DevbookQualityLevels.Rank).Max();
}
