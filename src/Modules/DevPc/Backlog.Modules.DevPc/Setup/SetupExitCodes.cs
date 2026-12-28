using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>How a step's exit code reads: 0 is done, the Windows Installer's and winget's restart codes
/// ask for a restart, anything else failed.</summary>
public static class SetupExitCodes
{
    /// <summary><c>ERROR_SUCCESS_REBOOT_REQUIRED</c>: done, and the PC has to restart to finish.</summary>
    public const int RestartRequired = 3010;

    /// <summary><c>ERROR_SUCCESS_REBOOT_INITIATED</c>: done, and the installer started the restart itself.</summary>
    public const int RestartInitiated = 1641;

    /// <summary><c>APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_TO_FINISH</c>, winget's own.</summary>
    public const int WingetRestartRequired = unchecked((int)0x8A150109);

    /// <summary><c>APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_INITIATED</c>, winget's own.</summary>
    public const int WingetRestartInitiated = unchecked((int)0x8A15010B);

    /// <summary><c>APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_FOR_INSTALL</c>, winget's own: nothing was
    /// installed, and it can be tried again after a restart.</summary>
    public const int WingetRestartThenTryAgain = unchecked((int)0x8A15010A);

    /// <summary>How a step that ended with <paramref name="exitCode"/> ended, with what it printed.</summary>
    public static SetupStepOutcome ToOutcome(int exitCode, string output) =>
        new(ToResult(exitCode), Describe(exitCode), output) { RunsAgainAfterRestart = exitCode is WingetRestartThenTryAgain };

    /// <summary>The result <paramref name="exitCode"/> stands for.</summary>
    public static SetupStepResult ToResult(int exitCode) => exitCode switch
    {
        0 => SetupStepResult.Done,
        RestartRequired or RestartInitiated or WingetRestartRequired or WingetRestartInitiated or WingetRestartThenTryAgain => SetupStepResult.RestartNeeded,
        _ => SetupStepResult.Failed
    };

    /// <summary>One sentence on <paramref name="exitCode"/> for the run's table.</summary>
    public static string Describe(int exitCode) => ToResult(exitCode) switch
    {
        SetupStepResult.Done => "Done",
        SetupStepResult.RestartNeeded when exitCode is WingetRestartThenTryAgain => "Not installed yet: it runs again after a restart",
        SetupStepResult.RestartNeeded => "Done, restart needed",
        SetupStepResult.Failed => $"Failed with exit code {exitCode}"
    };
}
