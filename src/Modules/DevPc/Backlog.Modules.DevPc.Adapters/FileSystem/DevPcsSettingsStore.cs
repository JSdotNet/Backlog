using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.FileSystem;

/// <summary>
/// Answers <see cref="IDevPcsSettingsStore"/> from the Dev PCs app's settings file:
/// <c>{ "list": { "source", "checkoutPath" }, "firstStartDone", "importOffered", "mcp": { "port" }, "disk": { "limits": { "C:": 15 } }, "pane": … }</c>.
/// It owns every key but <c>pane</c>, which <see cref="ToolsViewPreferences"/> keeps in the same file.
/// </summary>
/// <remarks>Decision: local ADR 0103 §5.</remarks>
public sealed class DevPcsSettingsStore : IDevPcsSettingsStore
{
    private const string ListName = "list";
    private const string SourceName = "source";
    private const string CheckoutPathName = "checkoutPath";
    private const string FirstStartDoneName = "firstStartDone";
    private const string ImportOfferedName = "importOffered";
    private const string DiskName = "disk";
    private const string LimitsName = "limits";
    private const string McpName = "mcp";
    private const string PortName = "port";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly string _path;

    /// <param name="path">The settings file, <see cref="DevPcsFolders.SettingsPath"/>.</param>
    public DevPcsSettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
    }

    /// <summary>The file this store reads and writes.</summary>
    public string Path => _path;

    public DevPcsSettings Load()
    {
        if (Read() is not { } root) return new DevPcsSettings();

        var list = root[ListName] as JsonObject;

        return new DevPcsSettings
        {
            Source = string.Equals(StringOf(list?[SourceName]), "checkout", StringComparison.OrdinalIgnoreCase)
                ? ToolListSource.Checkout
                : ToolListSource.GitHub,
            CheckoutPath = StringOf(list?[CheckoutPathName]) is { Length: > 0 } checkout ? checkout : null,
            FirstStartDone = BoolOf(root[FirstStartDoneName]),
            ImportOffered = BoolOf(root[ImportOfferedName]),
            McpPort = PortOf((root[McpName] as JsonObject)?[PortName]) ?? DevPcsSettings.DefaultMcpPort,
            DiskLimits = LimitsOf((root[DiskName] as JsonObject)?[LimitsName])
        };
    }

    /// <summary>Writes the settings over a fresh read, so the pane's choices and any key a later
    /// version added stay. A file that is there but is not JSON this store reads is the person's,
    /// and is left as it is.</summary>
    public bool Save(DevPcsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!settings.DiskLimits.Set.Values.All(DiskLimits.IsInRange)) return false;

        JsonObject root;
        if (Read() is { } read)
        {
            root = read;
        }
        else if (HasContent(_path))
        {
            return false;
        }
        else
        {
            root = [];
        }

        var list = new JsonObject { [SourceName] = settings.Source is ToolListSource.Checkout ? "checkout" : "github" };
        if (!string.IsNullOrWhiteSpace(settings.CheckoutPath)) list[CheckoutPathName] = settings.CheckoutPath.Trim();

        root[ListName] = list;
        root[FirstStartDoneName] = settings.FirstStartDone;
        root[ImportOfferedName] = settings.ImportOffered;

        // Only the limits are this store's; any other key under "disk" a later version adds stays.
        var disk = root[DiskName] as JsonObject ?? [];
        var limits = new JsonObject();
        foreach (var drive in DiskLimits.WatchedDrives.Concat(settings.DiskLimits.Set.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            limits[drive] = settings.DiskLimits.For(drive);
        }

        disk[LimitsName] = limits;
        root[DiskName] = disk;

        // Left out while it is the default, so the file names a port only when someone chose one.
        var mcp = root[McpName] as JsonObject;
        if (settings.McpPort != DevPcsSettings.DefaultMcpPort)
        {
            if (mcp is null) root[McpName] = mcp = [];
            mcp[PortName] = settings.McpPort;
        }
        else
        {
            mcp?.Remove(PortName);
            if (mcp is { Count: 0 }) root.Remove(McpName);
        }

        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path) ?? Environment.CurrentDirectory);

            var temp = _path + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(WriteOptions));
            File.Move(temp, _path, overwrite: true);

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The file as a JSON object; null when it is missing, empty, locked or not an object.</summary>
    private JsonObject? Read()
    {
        try
        {
            if (!File.Exists(_path)) return null;

            var text = File.ReadAllText(_path);

            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text) as JsonObject;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static bool HasContent(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: > 0 };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>The limits a <c>limits</c> object holds; a drive whose value is no whole number from 1 to 99 keeps the default.</summary>
    private static DiskLimits LimitsOf(JsonNode? node)
    {
        var limits = DiskLimits.Defaults;
        if (node is not JsonObject set) return limits;

        foreach (var (drive, value) in set)
        {
            if (drive.Length > 0 && value is JsonValue number && number.TryGetValue<int>(out var percent) && DiskLimits.IsInRange(percent))
            {
                limits = limits.With(drive, percent);
            }
        }

        return limits;
    }

    /// <summary>A port a listener can bind, or null.</summary>
    private static int? PortOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var port) && port is > 0 and <= 65535 ? port : null;

    private static bool BoolOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
