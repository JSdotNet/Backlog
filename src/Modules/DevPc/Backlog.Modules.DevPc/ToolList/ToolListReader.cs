using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.ToolList;

/// <summary>
/// Reads the tool list, the scripts it names and the guide from GitHub or a checkout, and keeps
/// the last copy it read in <see cref="DevPcsFolders.ListCopyFolder"/>, laid out as <c>.tools/</c>
/// is, so the app opens with it when the source cannot be read.
/// </summary>
/// <remarks>Decision: local ADR 0103 §4.</remarks>
public sealed class ToolListReader : IToolListReader
{
    /// <summary>Where <c>.tools/</c> on this repository's <c>main</c> branch is served without a sign-in.</summary>
    public static readonly Uri DefaultGitHubBase = new("https://raw.githubusercontent.com/JSdotNet/Backlog/main/.tools/");

    /// <summary>The setup guide beside the list.</summary>
    public const string GuideFileName = SetupGuide.FileName;

    /// <summary>The record of the kept copy: when it was read and from where.</summary>
    internal const string CopyRecordFileName = "read.json";

    /// <summary>The arrays whose rows are entries, and whose rows may name a script.</summary>
    private static readonly string[] EntryArrays = ["plugins", "mcpServers", "applications", "cliTools"];

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly DevPcsFolders _folders;
    private readonly HttpClient _http;
    private readonly Uri _gitHubBase;
    private readonly TimeProvider _time;

    /// <param name="folders">The app's folders; the copy is kept in its list folder.</param>
    /// <param name="http">What reads GitHub. No credential is ever put on it.</param>
    /// <param name="gitHubBase">The folder URL the list is read from; <see cref="DefaultGitHubBase"/> when null.</param>
    /// <param name="time">The clock a read is stamped with.</param>
    public ToolListReader(DevPcsFolders folders, HttpClient http, Uri? gitHubBase = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(http);

        _folders = folders;
        _http = http;
        _gitHubBase = gitHubBase ?? DefaultGitHubBase;
        _time = time ?? TimeProvider.System;
    }

    public async Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var read = settings.Source is ToolListSource.Checkout
            ? await ReadCheckoutAsync(settings.CheckoutPath, ct).ConfigureAwait(false)
            : await ReadGitHubAsync(ct).ConfigureAwait(false);

        return read.Reading ?? FromCopy(read.Problem ?? "The list could not be read.");
    }

    /// <summary>The list in <c>.tools</c> of the checkout at <paramref name="checkout"/>, read where it
    /// is so the tools service edits that file, and copied for a later start without it. A checkout
    /// folder without a list is a reading too: where one can be created.</summary>
    private async Task<(ToolListReading? Reading, string? Problem)> ReadCheckoutAsync(string? checkout, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(checkout))
        {
            return (null, "No checkout is named in the settings.");
        }

        var folder = checkout.Trim();
        var toolsFolder = Path.Combine(folder, DevToolConfigurationPaths.ToolFolderName);
        var listPath = Path.Combine(toolsFolder, DevToolConfigurationPaths.CatalogFileName);

        if (!File.Exists(listPath))
        {
            // A relative path names a folder beside the app, where no list may be created.
            if (!Path.IsPathFullyQualified(folder)) return (null, $"{folder} is not the full path of a folder.");
            if (!Directory.Exists(folder)) return (null, $"There is no folder {folder}.");

            return (new ToolListReading(
                listPath,
                ToolListOrigin.None,
                CanEdit: true,
                ReadAt: null,
                Entries: 0,
                $"There is no tool list in {folder} yet. You can create one there."), null);
        }

        try
        {
            var text = await File.ReadAllTextAsync(listPath, ct).ConfigureAwait(false);
            if (Validate(text) is { Problem: { } problem }) return (null, problem);

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [DevToolConfigurationPaths.CatalogFileName] = text
            };

            var guide = Path.Combine(toolsFolder, GuideFileName);
            if (File.Exists(guide)) files[GuideFileName] = await File.ReadAllTextAsync(guide, ct).ConfigureAwait(false);

            foreach (var script in ScriptsNamedBy(JsonNode.Parse(text)))
            {
                var path = Path.Combine(toolsFolder, DevToolConfiguration.ScriptsFolderName, script);
                if (File.Exists(path)) files[ScriptKey(script)] = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
            }

            var readAt = _time.GetUtcNow();

            // The checkout is the list itself, so a copy that cannot be kept costs only a later
            // start without it: said, and the list still opened for editing.
            var kept = string.Empty;
            try
            {
                KeepCopy(files, readAt, "checkout");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                kept = $" No copy could be kept for a start without it: {ex.Message}";
            }

            var entries = CountEntries(JsonNode.Parse(text));
            return (new ToolListReading(
                listPath,
                ToolListOrigin.Checkout,
                CanEdit: true,
                readAt,
                entries,
                $"Found: {Entries(entries)} in the checkout. You can edit this list.{kept}"), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, $"The list in {folder} could not be read: {ex.Message}");
        }
    }

    /// <summary>The list, the guide and every script the list names, from GitHub without a sign-in.
    /// Any file that does not arrive leaves the kept copy as it was.</summary>
    private async Task<(ToolListReading? Reading, string? Problem)> ReadGitHubAsync(CancellationToken ct)
    {
        try
        {
            var text = await GetAsync(DevToolConfigurationPaths.CatalogFileName, ct).ConfigureAwait(false) ?? string.Empty;
            if (Validate(text) is { Problem: { } problem }) return (null, problem);

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [DevToolConfigurationPaths.CatalogFileName] = text
            };

            // A guide or script the list names but main does not hold is left out, as a checkout
            // without it is: the list is what the app cannot open without.
            foreach (var relative in ScriptsNamedBy(JsonNode.Parse(text)).Select(ScriptKey).Prepend(GuideFileName))
            {
                if (await GetAsync(relative, ct, missingIsNull: true).ConfigureAwait(false) is { } content)
                {
                    files[relative] = content;
                }
            }

            var readAt = _time.GetUtcNow();
            KeepCopy(files, readAt, "github");

            var entries = CountEntries(JsonNode.Parse(text));
            return (new ToolListReading(
                _folders.ListCopyPath,
                ToolListOrigin.GitHub,
                CanEdit: false,
                readAt,
                entries,
                $"Found: {Entries(entries)} on GitHub, main branch. You can use this list, but not edit it."), null);
        }
        catch (HttpRequestException ex)
        {
            return (null, ex.StatusCode is { } status
                ? $"GitHub answered {(int)status} for the tool list."
                : "GitHub could not be reached.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "GitHub did not answer in time.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, $"The copy of the list could not be kept: {ex.Message}");
        }
    }

    /// <param name="missingIsNull">True answers null for a 404 rather than failing the read.</param>
    private async Task<string?> GetAsync(string relativePath, CancellationToken ct, bool missingIsNull = false)
    {
        var escaped = string.Join('/', relativePath.Split('/').Select(Uri.EscapeDataString));
        using var response = await _http.GetAsync(new Uri(_gitHubBase, escaped), ct).ConfigureAwait(false);
        if (missingIsNull && response.StatusCode is System.Net.HttpStatusCode.NotFound) return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The kept copy, read-only, with <paramref name="problem"/> said first; none when no copy was kept.</summary>
    private ToolListReading FromCopy(string problem)
    {
        if (!File.Exists(_folders.ListCopyPath))
        {
            return new ToolListReading(null, ToolListOrigin.None, CanEdit: false, null, 0, $"{problem} No copy of the list was kept on this PC yet.", problem);
        }

        DateTimeOffset? readAt = null;
        var entries = 0;

        try
        {
            var record = Path.Combine(_folders.ListCopyFolder, CopyRecordFileName);
            if (File.Exists(record)
                && JsonNode.Parse(File.ReadAllText(record))?["readAt"] is JsonValue value
                && value.TryGetValue<string>(out var stamp)
                && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            {
                readAt = parsed;
            }

            entries = CountEntries(JsonNode.Parse(File.ReadAllText(_folders.ListCopyPath)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // The copy is still the list to open; the record only dates it.
        }

        var when = readAt is { } at ? $" read {at.ToLocalTime().ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture)}" : string.Empty;

        return new ToolListReading(
            _folders.ListCopyPath,
            ToolListOrigin.OfflineCopy,
            CanEdit: false,
            readAt,
            entries,
            $"{problem} Showing the copy{when}, {Entries(entries)}.",
            problem);
    }

    /// <summary>Replaces the kept copy with <paramref name="files"/> whole: written beside it, then
    /// swapped in, so a failed write leaves the previous copy.</summary>
    private void KeepCopy(IReadOnlyDictionary<string, string> files, DateTimeOffset readAt, string from)
    {
        var target = _folders.ListCopyFolder;
        var staging = $"{target}.reading-{Guid.NewGuid():N}";
        var retired = $"{target}.old-{Guid.NewGuid():N}";

        try
        {
            foreach (var (relative, content) in files)
            {
                var path = Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
            }

            var record = new JsonObject
            {
                ["readAt"] = readAt.ToString("O", CultureInfo.InvariantCulture),
                ["from"] = from
            };
            File.WriteAllText(Path.Combine(staging, CopyRecordFileName), record.ToJsonString(WriteOptions));

            if (Directory.Exists(target)) Directory.Move(target, retired);

            try
            {
                Directory.Move(staging, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The previous copy goes back, so a failed swap never leaves the app without one.
                if (Directory.Exists(retired) && !Directory.Exists(target)) Directory.Move(retired, target);
                throw;
            }
        }
        finally
        {
            TryDelete(staging);
            TryDelete(retired);
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder left behind is never read: only the list folder itself is.
        }
    }

    /// <summary>Why <paramref name="text"/> is not a list this app reads; no problem when it is.</summary>
    private static (JsonNode? Root, string? Problem) Validate(string text)
    {
        try
        {
            var root = JsonNode.Parse(text);
            if (root is not JsonObject) return (null, "The tool list is not a JSON object.");

            return DevToolConfiguration.ListRefusal(root, "cannot be read") is { } refusal
                ? (null, refusal)
                : (root, null);
        }
        catch (JsonException ex)
        {
            return (null, $"The tool list is not valid JSON: {ex.Message}");
        }
    }

    /// <summary>The scripts the list's rows name, relative to its scripts folder, skipping any that would
    /// leave it (.devbook/domain/dev-pc-management/requirements.md#requirement-a-rows-script-stays-in-the-lists-scripts-folder).</summary>
    internal static IReadOnlyList<string> ScriptsNamedBy(JsonNode? root)
    {
        var scripts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        // Any list path will do: only whether the script stays inside its scripts folder is asked.
        var probe = new DevToolConfigurationPaths(
            Path.Combine(Path.GetTempPath(), "devpcs-probe", DevToolConfigurationPaths.CatalogFileName),
            Path.Combine(Path.GetTempPath(), "devpcs-probe", "this-pc.json"));

        void Take(string? script)
        {
            if (script?.Trim() is { Length: > 0 } trimmed && DevToolConfiguration.ResolveScript(probe, trimmed) is not null)
            {
                scripts.Add(trimmed.Replace('\\', '/'));
            }
        }

        foreach (var name in EntryArrays)
        {
            if (root?[name] is not JsonArray rows) continue;

            foreach (var row in rows.OfType<JsonObject>())
            {
                foreach (var field in new[] { DevToolSetupStep.ScriptName, "installScript" })
                {
                    if (row[field] is JsonValue value && value.TryGetValue<string>(out var script)) Take(script);
                }

                // The copy read from GitHub has to hold a check's script as well, or the check cannot run.
                if (row[DevToolSetupStep.CheckName]?["args"] is JsonArray args)
                {
                    foreach (var argument in args.OfType<JsonValue>().Select(value => value.TryGetValue<string>(out var text) ? text.Trim() : null))
                    {
                        if (argument is not null && DevToolSetupStep.IsScriptArgument(argument)
                            && DevToolConfiguration.ResolveScript(probe, argument) is not null)
                        {
                            scripts.Add(argument.Replace('\\', '/'));
                        }
                    }
                }
            }
        }

        // The disk-space feature's script (.devbook/domain/dev-pc-management/features.md#disk-space).
        Take(DevToolConfiguration.ReadWorktreeScript(root));

        return [.. scripts];
    }

    /// <summary>How many entries a list holds: its rows plus its Claude marketplaces.</summary>
    internal static int CountEntries(JsonNode? root) =>
        EntryArrays.Sum(name => root?[name] is JsonArray rows ? rows.Count : 0)
        + (root?["claude"]?["marketplaces"] is JsonArray marketplaces ? marketplaces.Count : 0);

    private static string ScriptKey(string script) => $"{DevToolConfiguration.ScriptsFolderName}/{script}";

    private static string Entries(int count) => count == 1 ? "1 entry" : $"{count} entries";
}
