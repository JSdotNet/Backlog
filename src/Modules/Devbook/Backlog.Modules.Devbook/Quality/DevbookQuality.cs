namespace Backlog.Modules.Devbook.Quality;

/// <summary>The Quality tab's boundaries: Architecture, then each bounded context.</summary>
public static class DevbookQuality
{
    /// <summary>The key of the Architecture boundary: arc42's claims.</summary>
    public const string ArchitectureKey = "architecture";

    public const string ArchitectureLabel = "Architecture";

    /// <summary>
    /// The claims split into boundaries: Architecture first, listed even with no claim,
    /// then each bounded context in the order given. A claim of any other boundary — a
    /// design requirement — belongs to none. Each boundary keeps its claims' order.
    /// </summary>
    /// <param name="contextOrder">The bounded contexts' names, in the order the menu lists them.</param>
    public static IReadOnlyList<DevbookQualityBoundary> Boundaries(
        IEnumerable<DevbookQualityClaim> claims,
        int testingLevel,
        IReadOnlyList<string> contextOrder)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(contextOrder);

        var byBoundary = claims.ToLookup(claim => claim.Boundary, StringComparer.OrdinalIgnoreCase);

        return
        [
            new DevbookQualityBoundary(ArchitectureKey, ArchitectureLabel, [.. byBoundary[ArchitectureKey]], testingLevel),
            .. contextOrder
                .Where(context => !string.Equals(context, ArchitectureKey, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(context => new DevbookQualityBoundary(context, context, [.. byBoundary[context]], testingLevel))
        ];
    }
}
