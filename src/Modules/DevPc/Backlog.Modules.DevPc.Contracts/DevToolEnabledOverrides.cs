using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>One entry of the list this PC switched on or off itself.</summary>
/// <param name="Key">The row's key, minted from the list's entry.</param>
/// <param name="Name">What the list calls the entry; its id when it has no name.</param>
/// <param name="OnInList">Whether the list alone has it on.</param>
/// <param name="OnHere">Whether it is on here, with this PC's choice applied. May equal
/// <paramref name="OnInList"/>: the choice still keeps later changes to the list away.</param>
public sealed record DevToolEnabledOverride(string Key, string Name, bool OnInList, bool OnHere);

/// <summary>This PC's own on-or-off choices, set against the list, and taking one out again.</summary>
public static partial class DevToolConfiguration
{
    private const string EnabledName = "enabled";

    /// <summary>The kinds one PC can switch; a marketplace carries no choice per PC.</summary>
    private static readonly DevToolKind[] SwitchableKinds =
        [DevToolKind.Plugin, DevToolKind.McpServer, DevToolKind.Application, DevToolKind.CliTool];

    /// <summary>The entries of the list that have an <c>enabled</c> of their own in this PC's choices, in the
    /// list's order; empty without a list or without choices.</summary>
    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-settings-lists-what-this-pc-switched-itself</remarks>
    public static async Task<IReadOnlyList<DevToolEnabledOverride>> ReadEnabledOverridesAsync(DevToolConfigurationPaths paths, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);

        // The choices first, so a file that cannot be read is said without a list too.
        var choices = await ReadPcConfigOrEmptyAsync(paths.PcConfigPath, ct).ConfigureAwait(false);
        if (choices.Count == 0 || !File.Exists(paths.CatalogPath)) return [];

        var list = await ReadCatalogAsync(paths.CatalogPath, ct).ConfigureAwait(false);

        return [.. SwitchableKinds.SelectMany(kind => EnabledOverridesOf(kind, list, choices))];
    }

    private static IEnumerable<DevToolEnabledOverride> EnabledOverridesOf(DevToolKind kind, JsonObject list, JsonObject choices)
    {
        var (arrayName, idName, _) = ParseKey(KeyFor(kind, "id"));
        if (FindArray(list, arrayName) is not { } entries || FindArray(choices, arrayName) is not { } chosen) yield break;

        var idNames = IdNamesFor(arrayName, idName);
        var switched = chosen.OfType<JsonObject>()
            .Where(choice => choice.ContainsKey(EnabledName))
            .Select(choice => ListEntryFor(entries, choice, idNames))
            .ToHashSet();

        // On a copy, with the merge every reader uses, so the row says what this PC really gets.
        var merged = list.DeepClone();
        MergeArray(merged, choices, arrayName, idName);
        var mergedEntries = FindArray(merged, arrayName)!;

        for (var index = 0; index < entries.Count; index++)
        {
            if (entries[index] is JsonObject entry && switched.Contains(entry) && IdOf(kind, entry) is { } id)
            {
                yield return new DevToolEnabledOverride(
                    KeyFor(kind, id),
                    GetOptionalString(entry, "name") ?? id,
                    IsEnabled(entry),
                    IsEnabled(mergedEntries[index]));
            }
        }
    }

    /// <summary>Takes this PC's <c>enabled</c> for <paramref name="key"/> out of its choices, and the entry with
    /// it when nothing but its id is left. Everything else in the file stays.</summary>
    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-follow-the-list-takes-this-pcs-choice-out
    /// Not <see cref="RemoveEnabledOverrideAsync"/>, which drops the whole entry, Done here included.</remarks>
    public static async Task FollowListAsync(DevToolConfigurationPaths paths, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var (arrayName, idName, idValue) = ParseKey(key);
        if (!File.Exists(paths.PcConfigPath)) return;

        var root = await ReadPcConfigOrEmptyAsync(paths.PcConfigPath, ct).ConfigureAwait(false);
        if (FindArray(root, arrayName) is not { } choices) return;

        var list = File.Exists(paths.CatalogPath)
            ? FindArray(await ReadCatalogAsync(paths.CatalogPath, ct).ConfigureAwait(false), arrayName)
            : null;
        var idNames = IdNamesFor(arrayName, idName);
        var listed = list is null ? null : FindEntry(list, arrayName, idName, idValue);

        // Matched as the merge matches, so a choice kept under another of the entry's ids goes too.
        var switched = choices.OfType<JsonObject>()
            .Where(choice => choice.ContainsKey(EnabledName))
            .Where(choice => listed is not null
                ? ReferenceEquals(ListEntryFor(list!, choice, idNames), listed)
                : idNames.Any(name => GetString(choice, name).Equals(idValue, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (switched.Count == 0) return;

        foreach (var choice in switched)
        {
            choice.Remove(EnabledName);
            if (choice.All(property => idNames.Contains(property.Key))) choices.Remove(choice);
        }

        await using var stream = File.Create(paths.PcConfigPath);
        await JsonSerializer.SerializeAsync(stream, root, JsonOptions, ct).ConfigureAwait(false);
    }
}
