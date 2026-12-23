using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Setup;

/// <summary>
/// Answers <see cref="ISetupScripts"/> from the scripts folder beside the list open now, and keeps the
/// hash of each script's content the person read in one JSON file in the app's folder,
/// <see cref="DevPcsFolders.ScriptsReadPath"/>.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
public sealed class SetupScripts : ISetupScripts
{
    private readonly Func<string?> _catalogPath;
    private readonly string _readPath;
    private readonly Lock _gate = new();

    /// <param name="catalogPath">The list open now; its scripts sit in <c>scripts</c> beside it.</param>
    /// <param name="readPath">The file that keeps which content of each script the person read.</param>
    public SetupScripts(Func<string?> catalogPath, string readPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(readPath);

        _catalogPath = catalogPath ?? throw new ArgumentNullException(nameof(catalogPath));
        _readPath = readPath;
    }

    public SetupScript? Read(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (_catalogPath() is not { } catalog
            || DevToolConfiguration.ResolveScript(new DevToolConfigurationPaths(catalog, catalog), name) is not { } path)
        {
            return null;
        }

        try
        {
            var bytes = File.ReadAllBytes(path);

            return new SetupScript(Key(name), Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), Convert.ToHexString(SHA256.HashData(bytes)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? LastRead(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        lock (_gate)
        {
            return Load().TryGetValue(Key(name), out var hash) ? hash : null;
        }
    }

    public void MarkRead(IReadOnlyCollection<SetupScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);

        if (scripts.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            var read = Load();
            foreach (var script in scripts)
            {
                read[Key(script.Name)] = script.Hash;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_readPath) ?? Environment.CurrentDirectory);

                var temp = _readPath + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(read, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, _readPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not kept: the next check shows the scripts again, and the run refuses them until then.
            }
        }
    }

    private Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(_readPath)
                && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_readPath)) is { } read)
            {
                return new Dictionary<string, string>(read, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable file reads as nothing read: every script is shown again.
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>One spelling per script, whichever slash the list wrote.</summary>
    private static string Key(string name) => name.Trim().Replace('\\', '/');
}
