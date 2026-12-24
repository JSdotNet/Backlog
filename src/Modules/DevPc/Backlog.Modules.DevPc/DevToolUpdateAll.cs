using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc;

/// <summary>
/// "Update all": which rows it runs, in what order, what it reports while it
/// runs, and the steps the last-run record keeps.
///
/// <para>The rule moved out of the adapter's <c>DevToolService</c> (local ADR
/// 0085 §10). The adapter lists the catalog and applies one tool when asked;
/// everything about the sweep itself is decided here.</para>
/// </summary>
public static class DevToolUpdateAll
{
    /// <summary>Runs every row of <paramref name="catalog"/> an "Update all"
    /// includes, through <paramref name="apply"/>, one after another.</summary>
    /// <param name="catalog">The listing the sweep decides from.</param>
    /// <param name="apply">Applies one tool by its key: install or update it.</param>
    /// <param name="progress">Receives the live queue as each step starts and ends.</param>
    /// <param name="ct">Cancels the sweep.</param>
    public static Task<DevToolActionResult> RunAsync(
        DevToolCatalog catalog,
        Func<string, CancellationToken, Task<DevToolActionResult>> apply,
        IProgress<DevToolRunProgress>? progress,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        return RunAsync(
            catalog,
            [.. catalog.Tools.Where(DevToolRunQueueItem.InUpdateAll)],
            "No enabled tools have updates available.",
            apply,
            progress,
            ct);
    }

    /// <summary>Runs <paramref name="candidates"/>, rows of <paramref name="catalog"/>, one after another.</summary>
    /// <param name="nothingToDo">What the result says when there is no candidate.</param>
    /// <inheritdoc cref="RunAsync(DevToolCatalog, Func{string, CancellationToken, Task{DevToolActionResult}}, IProgress{DevToolRunProgress}?, CancellationToken)" />
    internal static async Task<DevToolActionResult> RunAsync(
        DevToolCatalog catalog,
        IReadOnlyList<DevToolInfo> candidates,
        string nothingToDo,
        Func<string, CancellationToken, Task<DevToolActionResult>> apply,
        IProgress<DevToolRunProgress>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(apply);

        // "Update all" is several runs stitched together, so its log is too: the
        // scan that decided what was out of date, then each tool's own commands
        // in the order they ran. Keeping only the last tool's would hide the
        // failure that mattered behind whichever one happened to go last.
        var commands = new List<DevToolCommand>(catalog.Commands);

        if (candidates.Count == 0)
        {
            return DevToolActionResult.Ok(nothingToDo, commands);
        }

        var updated = 0;
        var removed = 0;
        var failures = new List<string>();

        // One step per tool, timed on its own, for the record of the last run:
        // which tool failed and how long each took is what that record is for,
        // and the aggregate message below says neither.
        var steps = new List<DevToolRunStep>(candidates.Count);

        // The live queue the pane draws while this runs: every step up front, then
        // a fresh snapshot as each one starts and finishes. Snapshots rather than
        // the lists themselves, because the reader is on another thread and these
        // go on changing under it.
        var queue = candidates.Select(DevToolRunQueueItem.Queue).ToArray();
        void Report() => progress?.Report(new DevToolRunProgress([.. queue], [.. commands]));
        Report();

        for (var index = 0; index < candidates.Count; index++)
        {
            var tool = candidates[index];
            queue[index] = queue[index] with { State = DevToolRunStepState.Running };
            Report();

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var result = await apply(tool.Key, ct).ConfigureAwait(false);
            steps.Add(DevToolRunStep.For(tool, result.Succeeded, clock.Elapsed));
            commands.AddRange(result.Commands);

            queue[index] = queue[index] with
            {
                State = result.Succeeded ? DevToolRunStepState.Done : DevToolRunStepState.Failed,
                Duration = clock.Elapsed,
                Error = result.Succeeded ? null : result.Message
            };
            Report();

            if (result.Succeeded)
            {
                if (tool.LeftoverHosts is not DevToolHosts.None && !tool.CanUpdate && !tool.CanInstall) removed++;
                else updated++;
            }
            else
            {
                failures.Add($"{tool.Name}: {result.Message}");
            }
        }

        var done = removed == 0 ? $"Updated {updated} tool(s)" : $"Updated {updated} tool(s), removed {removed}";
        if (failures.Count > 0)
        {
            return DevToolActionResult.Failed($"{done}; {failures.Count} failed. {string.Join(" ", failures)}", commands) with { Steps = steps };
        }

        return DevToolActionResult.Ok($"{done}.", commands) with { Steps = steps };
    }
}
