using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Which of the Review screen's three groups a step of the setup run falls in.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public enum SetupStepGroup
{
    /// <summary>The app installs it without asking anyone.</summary>
    Installs,

    /// <summary>The app installs it in an elevated process of its own; Windows asks once.</summary>
    Administrator,

    /// <summary>The person does it; the app keeps it on the checklist.</summary>
    ByHand
}

/// <summary>Where one step of a setup run stands.</summary>
public enum SetupStepStatus
{
    /// <summary>Not run yet; it runs once every step it needs is done.</summary>
    Waiting,

    /// <summary>Running now.</summary>
    Running,

    /// <summary>Finished, nothing more to do.</summary>
    Done,

    /// <summary>Finished, and the PC has to restart before the steps that need it can run.</summary>
    RestartNeeded,

    /// <summary>Did not finish; only the steps that need it are held back.</summary>
    Failed,

    /// <summary>Not run, because a step it needs failed or waits for the person.</summary>
    HeldBack
}

/// <summary>How one step ended, as the thing that ran it reports.</summary>
public enum SetupStepResult
{
    Done,
    Failed,
    RestartNeeded
}

/// <summary>What running one step answered.</summary>
/// <param name="Result">How it ended.</param>
/// <param name="Message">One sentence on how it ended, for the run's table.</param>
/// <param name="Output">What it printed; for an administrator step, the file it wrote, read back.</param>
public sealed record SetupStepOutcome(SetupStepResult Result, string Message, string Output = "")
{
    /// <summary>Whether the step's check found it done, so nothing ran and no restart follows.</summary>
    public bool AlreadyDone { get; init; }

    /// <summary>Whether the step counts as done on the listing's word alone, because its check gave no answer;
    /// only with <see cref="AlreadyDone"/>.</summary>
    public bool NotChecked { get; init; }

    /// <summary>Whether the restart comes before the step can finish, so it runs again after it; only with
    /// <see cref="SetupStepResult.RestartNeeded"/>.</summary>
    public bool RunsAgainAfterRestart { get; init; }
}

/// <summary>One step of a setup run, kept in the saved run so a restart resumes it.</summary>
/// <param name="Key">The list row's key, <c>app:&lt;id&gt;</c>; for a step of several <see cref="Rows"/>, a key of the step's own.</param>
/// <param name="Name">The row's name, or the step's own.</param>
/// <param name="Group">Installs or Administrator; by-hand rows are on <see cref="SetupRunState.ByHand"/>.</param>
/// <param name="Needs">The keys of the run's steps and by-hand rows this one waits for.</param>
/// <param name="Script">The row's script, relative to the list's scripts folder; null for none.</param>
/// <param name="Provider">The row's provider, as the list spells it.</param>
public sealed record SetupStepRecord(
    string Key,
    string Name,
    SetupStepGroup Group,
    IReadOnlyList<string> Needs,
    string? Script,
    string Provider)
{
    /// <summary>Where the step stands.</summary>
    public SetupStepStatus Status { get; init; } = SetupStepStatus.Waiting;

    /// <summary>Why it stands there: the failure, the restart, or what holds it back; empty while waiting.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>What the step printed, last run.</summary>
    public string Output { get; init; } = string.Empty;

    /// <summary>When it last started; null before it ran.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>When it last finished; null while it has not.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>The key of the step that holds this one back: a failed or held-back step it needs, or its own
    /// key when its needs go round in a circle; null when nothing holds it back.</summary>
    public string? HeldBy { get; init; }

    /// <summary>Whether the list says the PC restarts after this step.</summary>
    public bool NeedsRestart { get; init; }

    /// <summary>Whether the step did not finish before the restart it asked for, so it runs again after it.
    /// Stays set until that second run ends, which may not ask for the same again.</summary>
    public bool RunsAgainAfterRestart { get; init; }

    /// <summary>The row's check command, which says whether the step is already done: run on the Review,
    /// and again just before the step, so a run continued after a restart skips what is done.</summary>
    public DevToolCommandSpec? Check { get; init; }

    /// <summary>Whether the listing found the row's program on this PC and no check has answered since. Still
    /// set on a done step, it says the step ended unchecked.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-step-in-place-that-no-check-answered-for-does-not-run</remarks>
    public bool InPlace { get; init; }

    /// <summary>Whether the row has a check command. A script step without one runs only when the person
    /// ticks it.</summary>
    public bool HasCheck => Check is not null;

    /// <summary>The heading in the setup guide the row names; null when it names none.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app</remarks>
    public string? GuideHeading { get; init; }

    /// <summary>The list rows a step of several rows acts on, in the order it does; empty for a step that is
    /// one row itself.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-the-review-shows-the-ai-tools-as-a-few-steps</remarks>
    public IReadOnlyList<SetupStepRow> Rows { get; init; } = [];

    /// <summary>Whether it runs in an elevated process of its own.</summary>
    public bool NeedsAdmin => Group is SetupStepGroup.Administrator;
}

/// <summary>One list row a step of several rows acts on.</summary>
/// <param name="Key">The row's key.</param>
/// <param name="Name">The row's name.</param>
public sealed record SetupStepRow(string Key, string Name)
{
    /// <summary>Whether the step installs or updates it; false for a row it only takes off.</summary>
    public bool Installs { get; init; } = true;

    /// <summary>The hosts it is off for that still hold it, which the step takes it off.</summary>
    public DevToolHosts TakenOff { get; init; } = DevToolHosts.None;
}

/// <summary>A row the person does by hand, on the run's checklist.</summary>
/// <param name="Key">The list row's key.</param>
/// <param name="Name">The row's name.</param>
/// <param name="Done">Whether the person said it is done, or the app found it done.</param>
/// <param name="GuideHeading">The heading in the setup guide that says how to do it; null when the row names none.</param>
public sealed record SetupHandStep(string Key, string Name, bool Done, string? GuideHeading = null);

/// <summary>
/// One setup run of this PC, saved after every step so it survives the app closing and the PC
/// restarting. Only the latest run is kept.
/// </summary>
/// <param name="StartedAt">When the person started it.</param>
/// <param name="Steps">The steps the app runs, in the order their needs give.</param>
/// <param name="ByHand">The checklist of steps by hand the run found outstanding.</param>
/// <param name="AlreadyDone">The names of rows the check found done before the run started.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed record SetupRunState(
    DateTimeOffset StartedAt,
    IReadOnlyList<SetupStepRecord> Steps,
    IReadOnlyList<SetupHandStep> ByHand,
    IReadOnlyList<string> AlreadyDone)
{
    /// <summary>The names in <see cref="AlreadyDone"/> whose check could not run on the Review; empty in a run
    /// saved before this was kept.</summary>
    public IReadOnlyList<string> NotChecked { get; init; } = [];

    /// <summary>When a step asked for a restart that has not happened yet; null when none waits.</summary>
    public DateTimeOffset? RestartRequestedAt { get; init; }

    /// <summary>Whether the person chose to go on without restarting; the steps that need the
    /// restart still wait for it.</summary>
    public bool RestartDeferred { get; init; }

    /// <summary>Whether the person asked the run to stop after the step that is running.</summary>
    public bool StopRequested { get; init; }

    /// <summary>Whether no step is left to run: each is done, failed or held back.</summary>
    public bool Finished { get; init; }

    /// <summary>The step with <paramref name="key"/>, matched without regard to case; null when the run has none.</summary>
    public SetupStepRecord? Find(string key) =>
        Steps.FirstOrDefault(step => string.Equals(step.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="step"/> waits, however far down, for a step that asked for a restart.</summary>
    public bool WaitsForRestart(SetupStepRecord step) => WaitsForRestart(step, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    private bool WaitsForRestart(SetupStepRecord step, HashSet<string> seen)
    {
        if (!seen.Add(step.Key))
        {
            return false;
        }

        return step.Needs
            .Select(Find)
            .Any(other => other is { Status: SetupStepStatus.RestartNeeded }
                || (other is { Status: SetupStepStatus.Waiting } && WaitsForRestart(other, seen)));
    }
}

/// <summary>What the check of this PC found, before anything runs: the Review screen.</summary>
/// <param name="WingetAvailable">Whether winget answered; without it the app installs nothing.</param>
/// <param name="Steps">The steps the app would run, in the order their needs give.</param>
/// <param name="ByHand">The outstanding steps by hand.</param>
/// <param name="AlreadyDone">The names of the rows found done.</param>
/// <param name="Message">What listing the PC said, for a list that could not be read.</param>
public sealed record SetupReview(
    bool WingetAvailable,
    IReadOnlyList<SetupStepRecord> Steps,
    IReadOnlyList<SetupHandStep> ByHand,
    IReadOnlyList<string> AlreadyDone,
    string Message)
{
    /// <summary>Where App Installer, which brings winget, is installed from.</summary>
    public const string WingetDownload = "https://apps.microsoft.com/detail/9nblggh4nns1";

    /// <summary>The names in <see cref="AlreadyDone"/> that count as done on the listing's word alone, because
    /// their check could not run.</summary>
    public IReadOnlyList<string> NotChecked { get; init; } = [];

    /// <summary>The scripts the run would use that the person has not read in their present content:
    /// new ones, and ones changed since they were read. Starting the run marks them read.</summary>
    public IReadOnlyList<SetupScriptToRead> ScriptsToRead { get; init; } = [];

    /// <summary>The scripts to read before a run that leaves out <paramref name="leftOut"/>: none when no step
    /// runs, else every script to read except one only a left-out step runs.</summary>
    public IReadOnlyList<SetupScriptToRead> ScriptsToReadFor(IReadOnlyCollection<string> leftOut)
    {
        ArgumentNullException.ThrowIfNull(leftOut);

        var included = Steps.Where(step => !leftOut.Contains(step.Key, StringComparer.OrdinalIgnoreCase)).ToList();
        if (included.Count == 0)
        {
            return [];
        }

        var leftOutOnly = Steps
            .Where(step => step.Script is not null && leftOut.Contains(step.Key, StringComparer.OrdinalIgnoreCase))
            .Select(step => step.Script!)
            .Where(script => !included.Any(step => string.Equals(step.Script, script, StringComparison.OrdinalIgnoreCase)
                || DevToolSetupStep.ScriptsOf(step.Check).Contains(script, StringComparer.OrdinalIgnoreCase)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. ScriptsToRead.Where(read => !leftOutOnly.Contains(read.Script.Name))];
    }
}

/// <summary>One script of the list's scripts folder as it is on disk now.</summary>
/// <param name="Name">The script as the list names it, relative to the scripts folder.</param>
/// <param name="Content">Its text.</param>
/// <param name="Hash">The SHA-256 of its bytes, in hexadecimal: what "read" is recorded against.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
public sealed record SetupScript(string Name, string Content, string Hash);

/// <summary>A script the Review shows before the run uses it.</summary>
/// <param name="Script">The script as it is now.</param>
/// <param name="Changed">True when the person read an earlier content of it; false when it is new to them.</param>
public sealed record SetupScriptToRead(SetupScript Script, bool Changed);

/// <summary>What a row's check command answered.</summary>
public enum SetupCheckResult
{
    /// <summary>The step is already done: the check exited 0 and printed what it expects, if anything.</summary>
    Done,

    /// <summary>The step still has to run.</summary>
    NotDone,

    /// <summary>The check gave no answer: it did not start or did not end in time, or its script is missing.</summary>
    NotRun,

    /// <summary>The check was not started, because it uses a script the person has not read in its present
    /// content. The setup run says this itself; no runner answers it.</summary>
    Unread
}

/// <summary>
/// The list's scripts folder, read for the setup run, and which content of each script the person has
/// read on this PC. The app runs a script only in a content the person read.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
public interface ISetupScripts
{
    /// <summary>The script the list names <paramref name="name"/>, read from the scripts folder of the list
    /// open now; null when it is not there or would leave that folder.</summary>
    SetupScript? Read(string name);

    /// <summary>The hash of the content of <paramref name="name"/> the person last read; null when never.</summary>
    string? LastRead(string name);

    /// <summary>Records that the person read <paramref name="scripts"/> in their present content.</summary>
    void MarkRead(IReadOnlyCollection<SetupScript> scripts);
}

/// <summary>
/// This PC's setup run, as the screens drive it: the check, the start, the run itself, the restart
/// and what is left by hand. One run at a time; it saves its place after every step.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public interface ISetupRun
{
    /// <summary>The run as it stands; null before one was started.</summary>
    SetupRunState? Current { get; }

    /// <summary>Whether a step is running or about to.</summary>
    bool IsRunning { get; }

    /// <summary>Raised after every change of <see cref="Current"/> or <see cref="IsRunning"/>, on any thread.</summary>
    event Action? Changed;

    /// <summary>Checks winget, then this PC against the list, and groups what is left.</summary>
    Task<SetupReview> ReviewAsync(CancellationToken ct = default);

    /// <summary>Starts a run of <paramref name="review"/>'s steps, leaving out <paramref name="leftOut"/>, and
    /// runs it in the background.</summary>
    Task StartAsync(SetupReview review, IReadOnlyCollection<string> leftOut, CancellationToken ct = default);

    /// <summary>Opens the saved run as <see cref="Current"/>: continues it after the restart it waited
    /// for, or where the app closed or was stopped. True when that run is not finished.</summary>
    Task<bool> ResumeAsync(CancellationToken ct = default);

    /// <summary>Runs a failed step again, and the steps it held back.</summary>
    Task RetryAsync(string key, CancellationToken ct = default);

    /// <summary>Stops the run after the step that is running.</summary>
    void RequestStop();

    /// <summary>Arranges the start after sign-in and restarts the PC. False with nothing done when either
    /// could not be arranged; the message says which.</summary>
    Task<(bool Restarting, string Message)> RestartNowAsync(CancellationToken ct = default);

    /// <summary>Goes on without restarting: the steps that need the restart wait for it.</summary>
    Task RestartLaterAsync(CancellationToken ct = default);

    /// <summary>Ticks or unticks a step by hand on the checklist, on the list's row too.</summary>
    Task SetHandDoneAsync(string key, bool done, CancellationToken ct = default);

    /// <summary>Forgets the saved run, so the next visit starts from the check.</summary>
    Task DiscardAsync(CancellationToken ct = default);
}

/// <summary>Keeps this PC's setup run in the app's folder.</summary>
public interface ISetupRunStore
{
    /// <summary>The saved run; null when there is none or it cannot be read.</summary>
    SetupRunState? Load();

    /// <summary>Saves <paramref name="state"/> in place of the one before it. False when the disk refused.</summary>
    bool Save(SetupRunState state);

    /// <summary>Forgets the saved run.</summary>
    void Clear();
}

/// <summary>Runs one step of the setup run: the row's own install, or an elevated process for an
/// administrator step.</summary>
public interface ISetupStepRunner
{
    /// <summary>Runs <paramref name="step"/> and reports how it ended; never throws for a step that fails.</summary>
    Task<SetupStepOutcome> RunAsync(SetupStepRecord step, CancellationToken ct = default);

    /// <summary>Runs a row's check command, with any script of the list's scripts folder it names resolved
    /// there; never throws for a check that fails or cannot start.</summary>
    Task<SetupCheckResult> CheckAsync(DevToolCommandSpec check, CancellationToken ct = default);
}

/// <summary>What the setup run asks of Windows about restarting.</summary>
public interface ISetupRestart
{
    /// <summary>When this PC last started, so a run saved before it knows the restart happened.</summary>
    DateTimeOffset BootedAt { get; }

    /// <summary>Has Windows start the app once at the next sign-in. False when that could not be arranged.</summary>
    Task<bool> StartAfterSignInAsync(CancellationToken ct = default);

    /// <summary>Withdraws <see cref="StartAfterSignInAsync"/>, once the run continued or was dropped.</summary>
    Task CancelStartAfterSignInAsync(CancellationToken ct = default);

    /// <summary>Restarts the PC. False when Windows refused.</summary>
    Task<bool> RestartAsync(CancellationToken ct = default);
}

/// <summary>Whether winget is on this PC; the setup run checks it first.</summary>
public interface IWingetCheck
{
    /// <summary>True when <c>winget</c> answers.</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
}
