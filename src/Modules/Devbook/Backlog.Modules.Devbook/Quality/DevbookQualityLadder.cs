namespace Backlog.Modules.Devbook.Quality;

/// <summary>Where a testing level stands against the repository's own.</summary>
public enum DevbookQualityLevelState
{
    /// <summary>Below the repository's level.</summary>
    Reached,

    /// <summary>The repository's level.</summary>
    Current,

    /// <summary>One above it: the level the badge counts against.</summary>
    Next,

    /// <summary>Further up.</summary>
    Ahead
}

/// <summary>A flag that blocks a level, and how many of the boundary's claims carry it.</summary>
public sealed record DevbookQualityBlocker(string Flag, int BlocksFrom, int Count);

/// <summary>One rung of the testing-level ladder.</summary>
/// <param name="Blockers">For a level above the current one, each flag that blocks it, in
/// devbook's table order, with its count; empty for a level reached.</param>
/// <param name="ClaimCount">How many claims carry any of <paramref name="Blockers"/>.</param>
public sealed record DevbookQualityLadderStep(
    int Level,
    string Name,
    DevbookQualityLevelState State,
    IReadOnlyList<DevbookQualityBlocker> Blockers,
    int ClaimCount);

/// <summary>The testing-level ladder of a boundary's summary: L1 Foundation, L2
/// Traceable, L3 Reviewable, L4 Guarded.</summary>
public static class DevbookQualityLadder
{
    /// <summary>The four levels, the repository's marked, and for each one above it the
    /// flags of the boundary's claims that block it.</summary>
    public static IReadOnlyList<DevbookQualityLadderStep> For(DevbookQualityBoundary boundary, int testingLevel)
    {
        ArgumentNullException.ThrowIfNull(boundary);

        var current = DevbookQualityLevels.Clamp(testingLevel);
        return
        [
            .. Enumerable.Range(DevbookQualityLevels.Lowest, DevbookQualityLevels.Highest - DevbookQualityLevels.Lowest + 1).Select(level =>
            {
                var state = level < current ? DevbookQualityLevelState.Reached
                    : level == current ? DevbookQualityLevelState.Current
                    : level == current + 1 ? DevbookQualityLevelState.Next
                    : DevbookQualityLevelState.Ahead;
                if (level <= current) return new DevbookQualityLadderStep(level, DevbookQualityLevels.Name(level), state, [], 0);

                bool BlocksHere(string flag) => DevbookQualityLevels.BlocksFrom(flag) is { } from && from <= level;

                var blockers = DevbookQualityLevels.BlocksFromTable
                    .Where(entry => entry.Level <= level)
                    .Select(entry => new DevbookQualityBlocker(
                        entry.Flag,
                        entry.Level,
                        boundary.Claims.Count(claim => claim.Flags.Any(flag => string.Equals(flag.Flag, entry.Flag, StringComparison.OrdinalIgnoreCase)))))
                    .Where(blocker => blocker.Count > 0)
                    .ToList();
                var claims = boundary.Claims.Count(claim => claim.Flags.Any(flag => BlocksHere(flag.Flag)));
                return new DevbookQualityLadderStep(level, DevbookQualityLevels.Name(level), state, blockers, claims);
            })
        ];
    }
}
