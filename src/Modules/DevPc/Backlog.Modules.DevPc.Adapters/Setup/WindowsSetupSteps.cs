using System.ComponentModel;
using System.Text;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Setup;

namespace Backlog.Modules.DevPc.Adapters.Setup;

/// <summary>
/// Runs a setup step on this PC. An administrator step runs elevated through <see cref="ElevatedStepRunner"/>:
/// its script when the row names one, else its winget package. Any other step runs its script when it
/// names one, else the row's own install through the tools service.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed class WindowsSetupStepRunner : ISetupStepRunner
{
    private readonly IDevToolService _tools;
    private readonly Func<string?> _catalogPath;
    private readonly ElevatedStepRunner _elevated;
    private readonly IDevToolProcessRunner _processes;

    /// <param name="tools">Installs a row that is no administrator step and names no script.</param>
    /// <param name="catalogPath">The list open now; its scripts sit in <c>scripts</c> beside it.</param>
    /// <param name="elevated">Runs an administrator step.</param>
    public WindowsSetupStepRunner(IDevToolService tools, Func<string?> catalogPath, ElevatedStepRunner elevated)
        : this(tools, catalogPath, elevated, DevToolProcessRunner.Instance)
    {
    }

    internal WindowsSetupStepRunner(IDevToolService tools, Func<string?> catalogPath, ElevatedStepRunner elevated, IDevToolProcessRunner processes)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _catalogPath = catalogPath ?? throw new ArgumentNullException(nameof(catalogPath));
        _elevated = elevated ?? throw new ArgumentNullException(nameof(elevated));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
    }

    /// <summary>The environment variable a script reads this PC's choices file from.</summary>
    public const string ThisPcVariable = "DEVPCS_THIS_PC";

    /// <summary>This PC's choices file, which names the herdr account folders; a script and a check find it in
    /// <see cref="ThisPcVariable"/>. Null leaves them their own default.</summary>
    public string? ThisPcPath { get; init; }

    private DevToolProcessLaunch Launch(string fileName, IReadOnlyList<string> arguments, Encoding encoding) =>
        ThisPcPath is { } path
            ? new DevToolProcessLaunch(fileName, arguments, encoding, null) { Environment = new Dictionary<string, string> { [ThisPcVariable] = path } }
            : new DevToolProcessLaunch(fileName, arguments, encoding, null);

    public async Task<SetupStepOutcome> RunAsync(SetupStepRecord step, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (Command(step) is not { } command)
        {
            return step.Script is not null
                ? new SetupStepOutcome(SetupStepResult.Failed, $"Its script {step.Script} is not in the list's scripts folder.")
                : step.NeedsAdmin
                    ? new SetupStepOutcome(SetupStepResult.Failed, "The list names nothing to run as administrator for this step.")
                    : await InstallAsync(step.Key, ct).ConfigureAwait(false);
        }

        if (step.NeedsAdmin)
        {
            return await _elevated.RunAsync(step.Key, command.FileName, command.Arguments, ct).ConfigureAwait(false);
        }

        try
        {
            var result = await _processes.RunAsync(Launch(command.FileName, command.Arguments, Encoding.UTF8), ct).ConfigureAwait(false);
            var output = string.Join(Environment.NewLine, new[] { result.Output, result.Error }.Where(text => text.Length > 0)).Trim();

            return new SetupStepOutcome(SetupExitCodes.ToResult(result.ExitCode), SetupExitCodes.Describe(result.ExitCode), output);
        }
        catch (Win32Exception ex)
        {
            return new SetupStepOutcome(SetupStepResult.Failed, $"The step could not start: {ex.Message}");
        }
    }

    /// <summary>
    /// Runs <paramref name="check"/> with each script argument resolved inside the list's scripts folder:
    /// done when it exits 0 and prints its <see cref="DevToolCommandSpec.Expect"/>, when it has one.
    /// A script outside that folder, a command that cannot start, or one still running after
    /// <see cref="CheckTimeout"/> leaves the check not run.
    /// </summary>
    public async Task<SetupCheckResult> CheckAsync(DevToolCommandSpec check, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(check);

        var arguments = new List<string>(check.LaunchArguments.Count);
        foreach (var argument in check.LaunchArguments)
        {
            if (!DevToolSetupStep.IsScriptArgument(argument))
            {
                arguments.Add(argument);
            }
            else if (_catalogPath() is { } catalog
                && DevToolConfiguration.ResolveScript(new DevToolConfigurationPaths(catalog, catalog), argument) is { } path)
            {
                arguments.Add(path);
            }
            else
            {
                return SetupCheckResult.NotRun;
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CheckTimeout);

        try
        {
            var result = await _processes.RunAsync(Launch(check.FileName, arguments, check.OutputEncoding), timeout.Token).ConfigureAwait(false);

            return result.ExitCode == 0
                && (string.IsNullOrEmpty(check.Expect) || result.Output.Contains(check.Expect, StringComparison.OrdinalIgnoreCase))
                    ? SetupCheckResult.Done
                    : SetupCheckResult.NotDone;
        }
        catch (Win32Exception)
        {
            return SetupCheckResult.NotRun;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // A check that hangs must not hold up the Review; the step counts as not checked.
            return SetupCheckResult.NotRun;
        }
    }

    /// <summary>How long a check may run before it counts as not run.</summary>
    public static TimeSpan CheckTimeout { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// What the step starts itself, or null when the tools service installs it: its script, resolved
    /// inside the list's scripts folder and run by PowerShell; else, for an administrator step, its
    /// winget package. A script outside that folder resolves to nothing.
    /// </summary>
    public (string FileName, IReadOnlyList<string> Arguments)? Command(SetupStepRecord step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (step.Script is { } script)
        {
            return _catalogPath() is { } catalog
                && DevToolConfiguration.ResolveScript(new DevToolConfigurationPaths(catalog, catalog), script) is { } path
                ? ("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path])
                : null;
        }

        if (step.NeedsAdmin && string.Equals(step.Provider, "winget", StringComparison.OrdinalIgnoreCase))
        {
            return ("winget", ["install", "--id", IdOf(step.Key), "--exact", "--silent", "--disable-interactivity",
                "--accept-package-agreements", "--accept-source-agreements"]);
        }

        return null;
    }

    private async Task<SetupStepOutcome> InstallAsync(string key, CancellationToken ct)
    {
        var result = await _tools.UpdateAsync(key, ct).ConfigureAwait(false);
        var output = string.Join(Environment.NewLine, result.Commands.Select(command => $"> {command.CommandLine}{Environment.NewLine}{command.Output}")).Trim();

        return new SetupStepOutcome(result.Succeeded ? SetupStepResult.Done : SetupStepResult.Failed, result.Message, output);
    }

    private static string IdOf(string key) => key.StartsWith("app:", StringComparison.Ordinal) ? key["app:".Length..] : key;
}

/// <summary>Restarts this PC and has Windows open the app once at the next sign-in, through the current
/// user's <c>RunOnce</c> key, which needs no administrator.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed class WindowsSetupRestart : ISetupRestart
{
    private const string RunOnceKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string ValueName = "DevPCs.SetupRun";

    private readonly string _launch;
    private readonly IDevToolProcessRunner _processes;
    private readonly TimeProvider _time;

    /// <param name="launch">The command line that opens the app, as Windows runs it at sign-in.</param>
    /// <param name="time">The clock the boot time is read against.</param>
    public WindowsSetupRestart(string launch, TimeProvider time)
        : this(launch, time, DevToolProcessRunner.Instance)
    {
    }

    internal WindowsSetupRestart(string launch, TimeProvider time, IDevToolProcessRunner processes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launch);

        _launch = launch;
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
    }

    public DateTimeOffset BootedAt => _time.GetUtcNow() - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public Task<bool> StartAfterSignInAsync(CancellationToken ct = default) =>
        SucceedsAsync("reg.exe", ["add", RunOnceKey, "/v", ValueName, "/t", "REG_SZ", "/d", _launch, "/f"], ct);

    public async Task CancelStartAfterSignInAsync(CancellationToken ct = default) =>
        await SucceedsAsync("reg.exe", ["delete", RunOnceKey, "/v", ValueName, "/f"], ct).ConfigureAwait(false);

    public Task<bool> RestartAsync(CancellationToken ct = default) =>
        SucceedsAsync("shutdown.exe", ["/r", "/t", "10", "/c", "Dev PCs continues setting up this PC after you sign in."], ct);

    private async Task<bool> SucceedsAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            var result = await _processes.RunAsync(new DevToolProcessLaunch(fileName, arguments, Encoding.UTF8, null), ct).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}

/// <summary>Asks <c>winget --version</c> whether winget is on this PC.</summary>
public sealed class WingetCheck : IWingetCheck
{
    private readonly IDevToolProcessRunner _processes;

    public WingetCheck()
        : this(DevToolProcessRunner.Instance)
    {
    }

    internal WingetCheck(IDevToolProcessRunner processes) =>
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            var result = await _processes.RunAsync(new DevToolProcessLaunch("winget", ["--version"], Encoding.UTF8, null), ct).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
