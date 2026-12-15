namespace Backlog.Modules.Devbook.Quality;

/// <summary>
/// One boundary of the Quality tab — Architecture, or one bounded context — with its
/// claims, read against the repository's testing level: which claims block the next
/// level, and under which flag each is blocked first.
/// </summary>
public sealed class DevbookQualityBoundary
{
    public DevbookQualityBoundary(string key, string label, IReadOnlyList<DevbookQualityClaim> claims, int testingLevel)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(claims);

        Key = key;
        Label = label;
        Claims = claims;
        TestingLevel = DevbookQualityLevels.Clamp(testingLevel);
        NextLevel = Math.Min(TestingLevel + 1, DevbookQualityLevels.Highest);
    }

    /// <summary><see cref="DevbookQuality.ArchitectureKey"/>, or the bounded context's name.</summary>
    public string Key { get; }

    public string Label { get; }

    /// <summary>The boundary's claims, in chapter order.</summary>
    public IReadOnlyList<DevbookQualityClaim> Claims { get; }

    /// <summary>The repository's testing level, held to 1–4.</summary>
    public int TestingLevel { get; }

    /// <summary>The level the boundary is read against: one above the testing level,
    /// and at Guarded, Guarded itself.</summary>
    public int NextLevel { get; }

    /// <summary>Whether a flag of the claim blocks from the next level or below; a flag
    /// devbook does not list blocks nothing.</summary>
    public bool Blocks(DevbookQualityClaim claim) => FirstBlocking(claim) is not null;

    /// <summary>How many claims block the next level: the badge and the headline.</summary>
    public int BlockingCount => Claims.Count(Blocks);

    /// <summary>
    /// The claims under the first flag that blocks each — the lowest level it blocks
    /// from, ties broken by devbook's table order — groups in that order, and last the
    /// claims nothing blocks. Chapter order holds inside a group; an empty group is left out.
    /// </summary>
    public IReadOnlyList<DevbookQualityGroup> Groups
    {
        get
        {
            var byFlag = Claims
                .Select(claim => (Claim: claim, Order: FirstBlocking(claim)))
                .ToList();

            var groups = byFlag
                .Where(entry => entry.Order is not null)
                .GroupBy(entry => entry.Order!.Value)
                .OrderBy(group => group.Key)
                .Select(group => new DevbookQualityGroup(
                    DevbookQualityLevels.BlocksFromTable[group.Key].Flag,
                    DevbookQualityLevels.BlocksFromTable[group.Key].Level,
                    [.. group.Select(entry => entry.Claim)]))
                .ToList();

            var rest = byFlag.Where(entry => entry.Order is null).Select(entry => entry.Claim).ToList();
            if (rest.Count > 0) groups.Add(new DevbookQualityGroup(null, null, rest));
            return groups;
        }
    }

    /// <summary>One stacked bar per kind — requirement, invariant, quality — for each kind
    /// the boundary has a claim of.</summary>
    public IReadOnlyList<DevbookQualityKindLevels> KindLevels =>
        [.. Enum.GetValues<DevbookQualityKind>()
            .Select(kind => DevbookQualityKindLevels.Of(kind, [.. Claims.Where(claim => claim.Kind == kind)]))
            .OfType<DevbookQualityKindLevels>()];

    /// <summary>The table position of the claim's first flag that blocks the next
    /// level; the table is in level order, so the lowest position is the lowest level.</summary>
    private int? FirstBlocking(DevbookQualityClaim claim) =>
        claim.Flags
            .Select(flag => DevbookQualityLevels.Order(flag.Flag))
            .Where(order => order is { } index && DevbookQualityLevels.BlocksFromTable[index].Level <= NextLevel)
            .Min();
}
