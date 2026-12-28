using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Cli.Disk;

/// <summary>
/// Runs the worktree script the tool list names in Windows PowerShell, as a setup step's script runs,
/// and reads the JSON it prints. It passes <c>-Report</c> or the confirmed <c>-Worktree</c> paths and
/// nothing that widens a removal: no <c>-Force</c>, <c>-IncludeUnmerged</c> or <c>-DeleteBranch</c>.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed class PowerShellWorktreeScript : IWorktreeScript
{
    /// <summary>How deep under a drive's root repositories are looked for.</summary>
    public const int MaxDepth = 4;

    /// <summary>How long a report may run before it is stopped: a fetch that hangs must not hold the listing.</summary>
    public static readonly TimeSpan ReportDeadline = TimeSpan.FromMinutes(15);

    // The child has no console to answer a prompt on, so git and Git Credential Manager must fail rather than ask.
    private static readonly Dictionary<string, string> NoPrompts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GCM_INTERACTIVE"] = "never"
    };

    private readonly Func<CancellationToken, Task<(string? Path, string? Problem)>> _script;
    private readonly IDevToolProcessRunner _processes;
    private readonly TimeProvider _time;

    /// <param name="scriptPath">The script's full path now; null when the list names none in its scripts folder.</param>
    public PowerShellWorktreeScript(Func<string?> scriptPath)
        : this(scriptPath, DevToolProcessRunner.Instance)
    {
    }

    /// <param name="script">Finds the script's full path, opening the list first where that is needed: a null path
    /// when the list names none in its scripts folder, with the problem when there is no list to name one.</param>
    public PowerShellWorktreeScript(Func<CancellationToken, Task<(string? Path, string? Problem)>> script)
        : this(script, DevToolProcessRunner.Instance, time: null)
    {
    }

    internal PowerShellWorktreeScript(Func<string?> scriptPath, IDevToolProcessRunner processes, TimeProvider? time = null)
        : this(_ => Task.FromResult((scriptPath(), (string?)null)), processes, time)
    {
        ArgumentNullException.ThrowIfNull(scriptPath);
    }

    private PowerShellWorktreeScript(
        Func<CancellationToken, Task<(string? Path, string? Problem)>> script,
        IDevToolProcessRunner processes,
        TimeProvider? time)
    {
        _script = script ?? throw new ArgumentNullException(nameof(script));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The script the list at <paramref name="catalogPath"/> names, resolved inside its scripts folder
    /// (local ADR 0103 §3); null when there is no list, it names none, or the one it names would leave that folder.</summary>
    public static string? NamedBy(string? catalogPath)
    {
        if (string.IsNullOrWhiteSpace(catalogPath) || !File.Exists(catalogPath)) return null;

        try
        {
            return DevToolConfiguration.ReadWorktreeScript(JsonNode.Parse(File.ReadAllText(catalogPath))) is { } script
                && DevToolConfiguration.ResolveScript(new DevToolConfigurationPaths(catalogPath, catalogPath), script) is { } path
                && File.Exists(path)
                ? path
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public async Task<WorktreeReport> ReportAsync(string root, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        using var deadline = new CancellationTokenSource(ReportDeadline, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);

        try
        {
            var (rows, problem) = await RunAsync(["-Root", root, "-MaxDepth", MaxDepth.ToString(CultureInfo.InvariantCulture), "-Fetch", "-Report"], linked.Token)
                .ConfigureAwait(false);

            return new WorktreeReport([.. rows.Select(Candidate).OfType<WorktreeCandidate>()], problem);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new WorktreeReport([], $"The worktree script did not finish within {ReportDeadline.TotalMinutes:0} minutes and was stopped.");
        }
    }

    public async Task<IReadOnlyList<WorktreeRemoval>> RemoveAsync(
        string root,
        IReadOnlyList<string> worktrees,
        DateTimeOffset inUseSince,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(worktrees);

        if (worktrees.Count == 0) return [];

        // powershell.exe -File passes every argument as one string, so the paths go as one, split on '|',
        // which no Windows path holds.
        // The script reads each worktree's newest write again, so one written since the list was made stays.
        var (rows, problem) = await RunAsync(
            ["-Root", root, "-Worktree", string.Join('|', worktrees), "-InUseSince", inUseSince.UtcDateTime.ToString("o", CultureInfo.InvariantCulture), "-Json"],
            ct).ConfigureAwait(false);

        var answered = rows.Select(Removal).OfType<WorktreeRemoval>().ToList();

        return
        [
            .. worktrees.Select(path => answered.FirstOrDefault(removal => SamePath(removal.Path, path)) is { } removal
                ? removal with { Path = path }
                : new WorktreeRemoval(path, WorktreeRemovalAction.Failed, problem ?? "The worktree script did not say what became of it."))
        ];
    }

    private async Task<(IReadOnlyList<JsonObject> Rows, string? Problem)> RunAsync(IReadOnlyList<string> scriptArguments, CancellationToken ct)
    {
        var (path, unopened) = await _script(ct).ConfigureAwait(false);
        if (path is not { } script)
        {
            return ([], unopened ?? "The tool list names no worktree script, so the worktrees cannot be listed or removed.");
        }

        DevToolProcessResult result;
        try
        {
            result = await _processes.RunAsync(
                new DevToolProcessLaunch(
                    "powershell.exe",
                    ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, .. scriptArguments],
                    Encoding.UTF8,
                    null,
                    NoPrompts),
                ct).ConfigureAwait(false);
        }
        catch (Win32Exception ex)
        {
            return ([], $"Windows PowerShell could not start: {ex.Message}");
        }

        // The JSON is the one line that opens an array; anything else printed is not the answer.
        var json = result.Output.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.StartsWith('['));
        if (result.ExitCode != 0 || json is null)
        {
            var said = result.Error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0 && !line.StartsWith("WARNING:", StringComparison.Ordinal));
            return ([], $"The worktree script failed{(said is null ? "." : $": {said}")}");
        }

        try
        {
            return (JsonNode.Parse(json) is JsonArray rows ? [.. rows.OfType<JsonObject>()] : [], null);
        }
        catch (JsonException ex)
        {
            return ([], $"The worktree script's answer could not be read: {ex.Message}");
        }
    }

    private static WorktreeCandidate? Candidate(JsonObject row)
    {
        if (Text(row, "worktree") is not { Length: > 0 } path) return null;

        return new WorktreeCandidate(
            path,
            Text(row, "repository") ?? string.Empty,
            Text(row, "branch") ?? "(detached)",
            string.Equals(Text(row, "verdict"), "removable", StringComparison.OrdinalIgnoreCase) ? WorktreeVerdict.Removable : WorktreeVerdict.Keep,
            Text(row, "reason") ?? string.Empty,
            row["sizeBytes"] is JsonValue size && size.TryGetValue<long>(out var bytes) ? bytes : 0,
            Text(row, "lastWriteUtc") is { } stamp
                && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var written)
                ? written
                : null);
    }

    private static WorktreeRemoval? Removal(JsonObject row)
    {
        if (Text(row, "worktree") is not { Length: > 0 } path) return null;

        var action = Text(row, "action") switch
        {
            "Removed" => WorktreeRemovalAction.Removed,
            "Failed" => WorktreeRemovalAction.Failed,
            _ => WorktreeRemovalAction.Kept
        };

        // The script knows the cut-off, not the window, so the in-use reason is the app's own wording.
        var reason = row["inUse"] is JsonValue inUse && inUse.TryGetValue<bool>(out var used) && used
            ? WorktreeCandidate.InUseReason
            : Text(row, "reason") ?? string.Empty;

        return new WorktreeRemoval(path, action, reason);
    }

    private static string? Text(JsonObject row, string name) =>
        row[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool SamePath(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path) => path.Replace('/', '\\').TrimEnd('\\');
}
