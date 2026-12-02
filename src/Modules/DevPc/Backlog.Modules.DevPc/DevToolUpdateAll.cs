using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc;

/// <summary>
/// "Update all": which rows it runs, in what order, what it reports while it
/// runs, and the steps the last-run record keeps.
///
/// <para>The rule moved out of the adapter's <c>DevToolService</c> (local ADR
/// 0074 §3). The adapter lists the catalog and applies one tool when asked;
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
    public static async Task<DevToolActionResult> RunAsync(
        DevToolCatalog catalog,
        Func<string, CancellationToken, Task<DevToolActionResult>> apply,
        IProgress<DevToolRunProgress>? progress,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(apply);

        // "Update all" is several runs stitched together, so its log is too: the
        // scan that decided what was out of date, then each tool's own commands
        // in the order they ran. Keeping only the last tool's would hide the
        // failure that mattered behind whichever one happened to go last.
        var commands = new List<DevToolCommand>(catalog.Commands);

        // A marketplace Claude has never been told about is included even though it
        // has no version to be behind. It is the one gap that fails a whole block
        // of rows for a single reason — every Claude plugin id resolves against a
        // marketplace — and an "Update all" that skipped it would leave the
        // operator pressing Update on plugin after plugin that cannot resolve.
        // An application is included when it is genuinely behind *or* absent,
        // which is one more case than the other kinds get. "Update all" for a
        // software inventory is read as "make this machine match the catalog", and
        // an app the catalog asks for and the machine does not have is the most
        // obvious thing that sweep should fix.
        //
        // Installable is what keeps it honest: a checklist row, a detect-only
        // package and a manual acknowledgement are all permanently "not
        // installed", and each of them would otherwise be attempted — and reported
        // as a failure — on every sweep forever.
        var candidates = catalog.Tools.Where(DevToolRunQueueItem.InUpdateAll).ToArray();
        if (candidates.Length == 0)
        {
            return DevToolActionResult.Ok("No enabled tools have updates available.", commands);
        }

        var updated = 0;
        var failures = new List<string>();

        // One step per tool, timed on its own, for the record of the last run:
        // which tool failed and how long each took is what that record is for,
        // and the aggregate message below says neither.
        var steps = new List<DevToolRunStep>(candidates.Length);

        // The live queue the pane draws while this runs: every step up front, then
        // a fresh snapshot as each one starts and finishes. Snapshots rather than
        // the lists themselves, because the reader is on another thread and these
        // go on changing under it.
        var queue = candidates.Select(DevToolRunQueueItem.Queue).ToArray();
        void Report() => progress?.Report(new DevToolRunProgress([.. queue], [.. commands]));
        Report();

        for (var index = 0; index < candidates.Length; index++)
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
                updated++;
            }
            else
            {
                failures.Add($"{tool.Name}: {result.Message}");
            }
        }

        if (failures.Count > 0)
        {
            return DevToolActionResult.Failed($"Updated {updated} tool(s); {failures.Count} failed. {string.Join(" ", failures)}", commands) with { Steps = steps };
        }

        return DevToolActionResult.Ok($"Updated {updated} tool(s).", commands) with { Steps = steps };
    }
}
