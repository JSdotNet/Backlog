using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.FileSystem;

/// <summary>
/// Takes old per-PC choices over from a folder the person points at: a per-PC folder itself, or a
/// <c>.tools</c> folder (or the folder holding one) whose per-PC subfolders are looked at one level
/// down. Nothing outside the folder given is read.
/// </summary>
/// <remarks>Decision: local ADR 0103 §5. The per-PC file keeps the list's format, so it is copied whole.</remarks>
public sealed class PerPcChoicesImport : IPerPcChoicesImport
{
    private readonly DevPcsFolders _folders;
    private readonly string _machineName;

    /// <param name="folders">Where this PC's own files go.</param>
    /// <param name="machineName">What the operating system calls this PC; picks the per-PC folder an
    /// older build named after it when a <c>.tools</c> folder holds several.</param>
    public PerPcChoicesImport(DevPcsFolders folders, string? machineName = null)
    {
        ArgumentNullException.ThrowIfNull(folders);

        _folders = folders;
        _machineName = machineName ?? Environment.MachineName;
    }

    public async Task<PerPcChoicesImportResult> ImportAsync(string folder, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder.Trim()))
        {
            return new PerPcChoicesImportResult(false, "That folder does not exist.");
        }

        try
        {
            var source = FindPcFolder(folder.Trim(), out var problem);
            if (source is null) return new PerPcChoicesImportResult(false, problem);

            var choices = Path.Combine(source, DevToolConfigurationPaths.CatalogFileName);
            var text = await File.ReadAllTextAsync(choices, ct).ConfigureAwait(false);

            if (JsonNode.Parse(text) is not JsonObject root)
            {
                return new PerPcChoicesImportResult(false, $"{choices} is not a JSON object.");
            }

            if (DevToolConfiguration.ListRefusal(root, "cannot be imported") is { } refusal)
            {
                return new PerPcChoicesImportResult(false, refusal);
            }

            Directory.CreateDirectory(_folders.Root);

            if (File.Exists(_folders.PcConfigPath))
            {
                File.Copy(_folders.PcConfigPath, _folders.PcConfigPath + ".before-import", overwrite: true);
            }

            await WriteAsync(_folders.PcConfigPath, text, ct).ConfigureAwait(false);

            var lastRun = Path.Combine(source, DevToolConfigurationPaths.LastRunFileName);
            var lastRunTaken = File.Exists(lastRun);
            if (lastRunTaken)
            {
                await WriteAsync(
                    _folders.PathsFor(_folders.ListCopyPath).LastRunPath,
                    await File.ReadAllTextAsync(lastRun, ct).ConfigureAwait(false),
                    ct).ConfigureAwait(false);
            }

            return new PerPcChoicesImportResult(
                true,
                lastRunTaken
                    ? $"Imported this PC's choices and its last run from {source}."
                    : $"Imported this PC's choices from {source}.");
        }
        catch (JsonException ex)
        {
            return new PerPcChoicesImportResult(false, $"The choices could not be read: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PerPcChoicesImportResult(false, $"The choices could not be imported: {ex.Message}");
        }
    }

    /// <summary>The per-PC folder in or directly under <paramref name="folder"/>; null with the reason
    /// when there is none or several could be this PC's.</summary>
    private string? FindPcFolder(string folder, out string problem)
    {
        problem = string.Empty;

        if (IsPcFolder(folder)) return folder;

        var tools = string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), DevToolConfigurationPaths.ToolFolderName, StringComparison.OrdinalIgnoreCase)
            ? folder
            : Path.Combine(folder, DevToolConfigurationPaths.ToolFolderName);

        var candidates = Directory.Exists(tools)
            ? Directory.EnumerateDirectories(tools)
                .Where(sub => File.Exists(Path.Combine(sub, DevToolConfigurationPaths.CatalogFileName)))
                .Where(sub => !string.Equals(Path.GetFileName(sub), DevToolConfiguration.ScriptsFolderName, StringComparison.OrdinalIgnoreCase))
                .ToList()
            : [];

        var named = candidates.FirstOrDefault(sub => string.Equals(Path.GetFileName(sub), NormalisedName(_machineName), StringComparison.OrdinalIgnoreCase));
        if (named is not null) return named;

        if (candidates.Count == 1) return candidates[0];

        problem = candidates.Count == 0
            ? "No per-PC choices were found in that folder. Point at the folder named after this PC, or at the .tools folder that holds it."
            : $"That folder holds choices for {candidates.Count} PCs ({string.Join(", ", candidates.Select(Path.GetFileName))}). Point at the one for this PC.";

        return null;
    }

    /// <summary>A per-PC folder holds a choices file and sits inside a <c>.tools</c> folder, or holds
    /// a last run beside its choices; the shared list's own folder holds neither shape.</summary>
    private static bool IsPcFolder(string folder)
    {
        if (!File.Exists(Path.Combine(folder, DevToolConfigurationPaths.CatalogFileName))) return false;

        var parent = Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)));

        return string.Equals(parent, DevToolConfigurationPaths.ToolFolderName, StringComparison.OrdinalIgnoreCase)
            || File.Exists(Path.Combine(folder, DevToolConfigurationPaths.LastRunFileName));
    }

    /// <summary>The folder name an older build gave this PC: its name, lower case, every other
    /// character a hyphen.</summary>
    private static string NormalisedName(string machineName) =>
        new(machineName.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray());

    private static async Task WriteAsync(string path, string content, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, content, ct).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }
}
