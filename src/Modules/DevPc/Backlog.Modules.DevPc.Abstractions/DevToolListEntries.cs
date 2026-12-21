using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// One entry of a list document, found, added, replaced or removed by its key, in memory, and
/// <see cref="EditEntryAsync"/>, which writes such a change. The in-memory members only keep the
/// document addressable: an entry has an id, and no two share one.
/// </summary>
public static partial class DevToolConfiguration
{
    /// <summary>
    /// Reads the list, runs <paramref name="change"/> on it and writes the result, held to every rule
    /// a list is held to. This PC's own switch for <paramref name="key"/> goes with it when no row
    /// answers to that key any more.
    /// </summary>
    /// <param name="paths">The list and this PC's choices file.</param>
    /// <param name="key">The row being changed or removed; <see langword="null"/> for an added one.</param>
    /// <param name="change">Changes the document and answers the key of the row it changed.</param>
    /// <param name="expectedStamp">The <see cref="StampOf"/> of the list the change was made for.</param>
    /// <returns>The row's key and the written list's stamp.</returns>
    /// <exception cref="InvalidOperationException">The change, or the list it leaves, is refused; nothing was written.</exception>
    public static async Task<(string Key, string Stamp)> EditEntryAsync(
        DevToolConfigurationPaths paths,
        string? key,
        Func<JsonObject, string> change,
        string expectedStamp,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedStamp);

        string changed;
        string stamp;
        bool gone;

        await CatalogWriteLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureUnchanged(paths.CatalogPath, expectedStamp);
            var root = await ReadCatalogAsync(paths.CatalogPath, ct).ConfigureAwait(false);

            changed = change(root);
            if (ListRefusal(root, "written") is { } refusal) throw new InvalidOperationException(refusal);
            if (!TryReadCatalog(root.ToJsonString(), out _, out var error)) throw new InvalidOperationException(error);

            await WriteCatalogAsync(paths.CatalogPath, root, ct).ConfigureAwait(false);
            stamp = StampOf(paths.CatalogPath);
            gone = key is not null && EntryOf(root, key) is null;
        }
        finally
        {
            CatalogWriteLock.Release();
        }

        if (gone) await RemoveEnabledOverrideAsync(paths, key!, ct).ConfigureAwait(false);

        return (changed, stamp);
    }

    /// <summary>The id <paramref name="entry"/> would be addressed by as a <paramref name="kind"/> row,
    /// read from the property its array is keyed on (for an MCP server, the first of
    /// <see cref="McpServerIdNames"/> it carries); <see langword="null"/> when it carries none.</summary>
    public static string? IdOf(DevToolKind kind, JsonObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var (arrayName, idName, _) = ParseKey(KeyFor(kind, "id"));

        return IdNamesFor(arrayName, idName)
            .Select(name => GetString(entry, name).Trim())
            .FirstOrDefault(id => id.Length > 0);
    }

    /// <summary>The entry <paramref name="key"/> addresses in <paramref name="root"/>, or <see langword="null"/>.</summary>
    public static JsonObject? EntryOf(JsonNode? root, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var (arrayName, idName, idValue) = ParseKey(key);

        return FindArray(root, arrayName) is { } array ? FindEntry(array, arrayName, idName, idValue) : null;
    }

    /// <summary>Appends <paramref name="entry"/> to its kind's array, creating the array when the list has none,
    /// and answers the new row's key.</summary>
    /// <exception cref="InvalidOperationException">The entry carries no id, or the list already has one with it.</exception>
    public static string AddEntry(JsonObject root, DevToolKind kind, JsonObject entry)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(entry);

        var key = KeyOfNew(kind, entry);
        if (EntryOf(root, key) is not null)
        {
            throw new InvalidOperationException($"The list already has {key}.");
        }

        GetOrCreateArray(root, ParseKey(key).ArrayName).Add(entry);
        return key;
    }

    /// <summary>Puts <paramref name="entry"/> where the entry <paramref name="key"/> addresses stands, and
    /// answers the row's key afterwards, which differs when the new entry carries another id.</summary>
    /// <exception cref="InvalidOperationException">Nothing answers to <paramref name="key"/>, the entry carries
    /// no id, or its id is another entry's.</exception>
    public static string ReplaceEntry(JsonObject root, string key, JsonObject entry)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(entry);

        var kind = KindOf(key);
        var (arrayName, _, idValue) = ParseKey(key);

        if (EntryOf(root, key) is not { } existing || FindArray(root, arrayName) is not { } array)
        {
            throw new InvalidOperationException($"{idValue} is not in the list.");
        }

        var newKey = KeyOfNew(kind, entry);
        if (EntryOf(root, newKey) is { } other && !ReferenceEquals(other, existing))
        {
            throw new InvalidOperationException($"The list already has {newKey}.");
        }

        array[array.IndexOf(existing)] = entry;
        return newKey;
    }

    /// <summary>Takes the entry <paramref name="key"/> addresses out of <paramref name="root"/>.</summary>
    /// <exception cref="InvalidOperationException">Nothing answers to <paramref name="key"/>.</exception>
    public static void RemoveEntry(JsonObject root, string key)
    {
        ArgumentNullException.ThrowIfNull(root);

        var (arrayName, _, idValue) = ParseKey(key);

        if (EntryOf(root, key) is not { } existing || FindArray(root, arrayName) is not { } array)
        {
            throw new InvalidOperationException($"{idValue} is not in the list.");
        }

        array.Remove(existing);
    }

    private static string KeyOfNew(DevToolKind kind, JsonObject entry) =>
        IdOf(kind, entry) is { } id
            ? KeyFor(kind, id)
            : throw new InvalidOperationException(
                $"The entry carries no {string.Join(" or ", IdNamesFor(ParseKey(KeyFor(kind, "id")).ArrayName, ParseKey(KeyFor(kind, "id")).IdName))} to address it by.");
}
