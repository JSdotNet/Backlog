namespace Backlog.Modules.Devbook.Quality;

/// <summary>
/// The claims of a boundary that one flag blocks first, or — with no
/// <see cref="Flag"/> — the claims nothing blocks from the next testing level.
/// </summary>
/// <param name="Flag">The flag, devbook's word; null for the claims nothing blocks.</param>
/// <param name="BlocksFrom">The testing level the flag blocks from; null with no flag.</param>
/// <param name="Claims">The claims, in chapter order.</param>
public sealed record DevbookQualityGroup(string? Flag, int? BlocksFrom, IReadOnlyList<DevbookQualityClaim> Claims)
{
    /// <summary>The heading of the group of claims no flag blocks.</summary>
    public const string NothingBlocks = "nothing blocks";

    /// <summary>The group's heading: its flag, or <see cref="NothingBlocks"/>.</summary>
    public string Label => Flag ?? NothingBlocks;
}
