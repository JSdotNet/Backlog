using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Setup;

namespace Backlog.Modules.DevPc.Cli.Setup;

/// <summary>
/// A setup run that installs nothing, for the web harness: each step waits a moment and ends done, a
/// step whose row needs a restart asks for one the first time, and the steps named to fail fail. No
/// check runs: each answers not done. The restart only moves the boot time on, so the run continues
/// as it would after sign-in.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed class SimulatedSetupSteps : ISetupStepRunner, ISetupRestart, IWingetCheck
{
    private readonly HashSet<string> _failing;
    private readonly HashSet<string> _restarted = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _delay;
    private readonly bool _wingetAvailable;
    private readonly TimeProvider _time;
    private DateTimeOffset _bootedAt;

    /// <param name="time">The clock.</param>
    /// <param name="delay">How long each step takes.</param>
    /// <param name="failing">The ids or keys of the rows whose step fails, or the key of a step of several rows,
    /// such as <c>plugins:JSdotNet/Backlog</c>; its first row fails then.</param>
    /// <param name="wingetAvailable">Whether the winget check answers.</param>
    public SimulatedSetupSteps(TimeProvider time, TimeSpan delay, IEnumerable<string>? failing = null, bool wingetAvailable = true)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _delay = delay;
        _failing = new HashSet<string>(failing ?? [], StringComparer.OrdinalIgnoreCase);
        _wingetAvailable = wingetAvailable;
        _bootedAt = time.GetUtcNow() - TimeSpan.FromHours(1);
    }

    public DateTimeOffset BootedAt => _bootedAt;

    public async Task<SetupStepOutcome> RunAsync(SetupStepRecord step, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(step);

        await Task.Delay(_delay, _time, ct).ConfigureAwait(false);

        var id = step.Key.StartsWith("app:", StringComparison.Ordinal) ? step.Key["app:".Length..] : step.Key;
        var how = step.NeedsAdmin ? "as administrator, simulated" : "simulated";

        if (_failing.Contains(step.Key) && step.Rows.Count > 0)
        {
            return new SetupStepOutcome(
                SetupStepResult.Failed,
                SetupRowFailures.Describe([(step.Rows[0].Name, "The harness was told this step fails.")], step.Rows.Count),
                Rows(step, how));
        }

        if (_failing.Contains(id) || _failing.Contains(step.Key))
        {
            return new SetupStepOutcome(SetupStepResult.Failed, "Failed with exit code 1", $"{step.Name}: {how}. The harness was told this step fails.");
        }

        if (step.NeedsRestart && _restarted.Add(step.Key))
        {
            return new SetupStepOutcome(SetupStepResult.RestartNeeded, "Done, restart needed", $"{step.Name}: {how}. A restart is needed.");
        }

        return new SetupStepOutcome(SetupStepResult.Done, "Done", step.Rows.Count > 0 ? Rows(step, how) : $"{step.Name}: {how}.");
    }

    private static string Rows(SetupStepRecord step, string how) =>
        string.Join(Environment.NewLine, step.Rows.Select(row => $"{row.Name}: {how}."));

    /// <summary>Every check answers not done, so each step of the list runs, simulated.</summary>
    public Task<SetupCheckResult> CheckAsync(DevToolCommandSpec check, CancellationToken ct = default) =>
        Task.FromResult(SetupCheckResult.NotDone);

    public Task<bool> StartAfterSignInAsync(CancellationToken ct = default) => Task.FromResult(true);

    public Task CancelStartAfterSignInAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<bool> RestartAsync(CancellationToken ct = default)
    {
        _bootedAt = _time.GetUtcNow();
        return Task.FromResult(true);
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(_wingetAvailable);
}
