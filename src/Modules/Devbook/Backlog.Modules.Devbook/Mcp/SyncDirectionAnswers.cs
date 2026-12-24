using System.Globalization;

using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Mcp;

/// <summary>
/// How <see cref="ListSyncDirections"/> answers a unit: over Backlog's direction map
/// (<see cref="IDevbookSyncDirectionStore"/>), resolved nearest-wins by <see cref="DevbookSync.ResolveUnit"/>,
/// in <c>units.mjs</c>'s field names (<c>sync</c>, <c>syncFrom</c>, <c>syncLevel</c>), the unit echoed
/// as sent. Not named <c>devbook_*</c>: that prefix is the <c>devbook.decision@1</c> group.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#sync-unit</remarks>
internal static class SyncDirectionAnswers
{
    /// <summary>The code the refusal of the Brain carries.</summary>
    internal const string BrainCode = "brain.no_sync_directions";

    /// <summary>One unit as units.mjs would answer it. A unit in no devbook folder
    /// is <c>report</c> from <c>default</c>: nothing can state a direction for
    /// it.</summary>
    internal static SyncUnitPayload Resolve(IDevbookSyncDirectionStore directions, string alias, string unit)
    {
        if (!DevbookSync.TryAddress(unit, out var folder, out var address))
        {
            return new SyncUnitPayload(unit, DevbookSync.DefaultDirection, null, "default");
        }

        var direction = DevbookSync.ResolveUnit(address, source => directions.Get(alias, source));

        return new SyncUnitPayload(
            unit,
            direction.Direction,
            direction.Source is { } source ? SentForm(unit, folder, address, source) : null,
            direction.From is { } level ? level.ToString().ToLowerInvariant() : "default");
    }

    /// <summary>
    /// <paramref name="source"/> in the path form <paramref name="unit"/> was sent
    /// in: the sent unit's prefix up to its folder-relative path —
    /// <c>.devbook/domain/</c>, <c>.domain/</c>, <c>domain/</c> — in front of the
    /// source's folder-relative path.
    /// </summary>
    private static string SentForm(string unit, DevbookFolder folder, string address, string source)
    {
        var name = folder.ToString().ToLowerInvariant();
        var sent = unit.Trim().Replace('\\', '/').Split('#', 2)[0];
        var relative = address.Split('#', 2)[0][(name.Length + 1)..];
        var prefix = sent.EndsWith(relative, StringComparison.Ordinal) ? sent[..^relative.Length] : $"{name}/";

        return prefix + source[(name.Length + 1)..];
    }

    /// <summary>ISO 8601 with a <c>Z</c>, as <see cref="DevbookDecisionPayload"/>
    /// spells a stamp.</summary>
    internal static string Utc(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
}

/// <summary>What <c>list_sync_directions</c> answers: the repository as
/// <c>owner/name</c>, the units asked about, and every stated entry.</summary>
public sealed record SyncDirectionsPayload(
    string Repository,
    IReadOnlyList<SyncUnitPayload> Units,
    IReadOnlyList<SyncStatementPayload> Stated);

/// <summary>One unit's direction, in <c>units.mjs</c>'s own field names.</summary>
/// <param name="Unit">The unit id as sent.</param>
/// <param name="Sync">The direction in force.</param>
/// <param name="SyncFrom">The block that states it, in the unit's path form; null
/// when nothing does.</param>
/// <param name="SyncLevel"><c>unit</c>, <c>page</c>, <c>context</c>,
/// <c>folder</c>, or <c>default</c>.</param>
public sealed record SyncUnitPayload(string Unit, string Sync, string? SyncFrom, string SyncLevel);

/// <summary>One entry of the map: the block's folder-qualified address, its
/// direction, and who set it when (<c>markdown</c> for one the import copied
/// in).</summary>
public sealed record SyncStatementPayload(string Address, string Direction, string By, string At);
