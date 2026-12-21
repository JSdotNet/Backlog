using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Adapters.ToolList;

namespace Backlog.Modules.DevPc.Adapters.Mcp;

/// <summary>What an edit of the list did: the row's key, the list's stamp after it, and the sentence.</summary>
public sealed record DevPcsListEdit(string Key, string Stamp, string Message);

/// <summary>
/// Adds, changes and removes one entry of the list over MCP, under the rules the screens follow
/// (local ADR 0103 §4, §6): only a list read from a checkout, never with a secret, and never over a
/// list that changed since the caller read it, and no plugin row changed or removed while the list's
/// AI tools step manages the plugins. No install, update or setup step is started by it.
/// </summary>
/// <remarks>Rules: .devbook/domain/dev-pc-management/requirements.md#requirement-no-list-the-app-reads-or-writes-holds-a-secret,
/// .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read</remarks>
public sealed class DevPcsListEditor(IDevPcsToolList list, DevPcsFolders folders)
{
    /// <summary>What a write without the list's stamp is told.</summary>
    public const string NoStampMessage =
        "Pass the stamp list_entries answered, so the change is made on the list you read.";

    /// <summary>What a write over a list that changed since it was read is told.</summary>
    public const string ChangedMessage =
        "The list changed since you read it. Call list_entries again, then make the change on what it answers.";

    /// <summary>Adds <paramref name="entry"/> as a <paramref name="kind"/> row.</summary>
    public Task<DevPcsListEdit> AddAsync(DevToolKind kind, JsonObject entry, string? expectedStamp, CancellationToken ct = default) =>
        EditAsync(null, expectedStamp, root => DevToolConfiguration.AddEntry(root, kind, entry), key => $"{key} was added to the list.", ct);

    /// <summary>Replaces the row <paramref name="key"/> addresses with <paramref name="entry"/>, in place.</summary>
    public Task<DevPcsListEdit> ChangeAsync(string key, JsonObject entry, string? expectedStamp, CancellationToken ct = default) =>
        EditAsync(key, expectedStamp, root => DevToolConfiguration.ReplaceEntry(root, key, entry), changed => $"{changed} was changed in the list.", ct);

    /// <summary>Takes the row <paramref name="key"/> addresses out of the list.</summary>
    public Task<DevPcsListEdit> RemoveAsync(string key, string? expectedStamp, CancellationToken ct = default) =>
        EditAsync(
            key,
            expectedStamp,
            root =>
            {
                DevToolConfiguration.RemoveEntry(root, key);
                return key;
            },
            removed => $"{removed} was removed from the list.",
            ct);

    private async Task<DevPcsListEdit> EditAsync(
        string? key,
        string? expectedStamp,
        Func<JsonObject, string> change,
        Func<string, string> describe,
        CancellationToken ct)
    {
        var reading = list.Current ?? await list.ReloadAsync(ct).ConfigureAwait(false);

        if (!reading.Found || reading.CatalogPath is not { } path) throw new DevPcsListRefusal(reading.Message);
        if (!reading.CanEdit)
        {
            throw new DevPcsListRefusal(reading.Origin is ToolListOrigin.GitHub ? DevPcsToolService.ReadOnlyMessage : DevPcsToolService.CopyMessage);
        }

        if (string.IsNullOrWhiteSpace(expectedStamp)) throw new DevPcsListRefusal(NoStampMessage);

        try
        {
            var expected = expectedStamp.Trim().ToUpperInvariant();
            if (DevToolConfiguration.StampOf(path) != expected) throw new DevPcsListRefusal(ChangedMessage);
            if (await IsPluginByScriptAsync(key, ct).ConfigureAwait(false)) throw new DevPcsListRefusal(DevPcsToolService.PluginsByScriptMessage);

            var (changed, stamp) = await DevToolConfiguration.EditEntryAsync(folders.PathsFor(path), key, change, expected, ct).ConfigureAwait(false);

            // So the screens redraw over what was written.
            await list.ReloadAsync(ct).ConfigureAwait(false);

            return new DevPcsListEdit(changed, stamp, describe(changed));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or JsonException)
        {
            throw new DevPcsListRefusal(ex.Message, ex);
        }
    }

    /// <summary>Whether <paramref name="key"/> is a plugin row the list leaves to its AI tools script, as the
    /// screens show it.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
    private async Task<bool> IsPluginByScriptAsync(string? key, CancellationToken ct) =>
        key?.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase) == true
        && DevToolSetupStep.RunsAiToolsScript((await list.PeekAsync(ct).ConfigureAwait(false)).Tools);
}

/// <summary>Why a change to the list was refused, in the sentence the caller is told.</summary>
public sealed class DevPcsListRefusal : Exception
{
    public DevPcsListRefusal()
    {
    }

    public DevPcsListRefusal(string message)
        : base(message)
    {
    }

    public DevPcsListRefusal(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
