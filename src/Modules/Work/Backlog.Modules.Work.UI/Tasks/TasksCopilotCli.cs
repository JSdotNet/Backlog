using Backlog.Infrastructure.Copilot;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// How a backlog entry reads as a task brief for the GitHub Copilot CLI.
/// </summary>
/// <remarks>Feature: .devbook/domain/work/features.task.md#hand-off-to-copilot-cli.
/// Only the launcher is shared with Devbook; each context writes its own prompt.</remarks>
public sealed class TasksCopilotCli(ICopilotCliLauncher launcher)
{
    public const string UsageAction = "copilot-cli";

    public static TasksCopilotCli Unavailable { get; } = new(new UnavailableCopilotCliLauncher());

    /// <summary>Hands the entry's markdown to the CLI as the task brief. The
    /// text is passed in rather than an entry: the launcher's whole job is to
    /// start a process with a prompt, and recording that the entry was used is a
    /// separate decision the caller makes through the module.</summary>
    public Task StartFromEntryAsync(
        string rawText,
        string? workingDirectory,
        CancellationToken cancellationToken = default) =>
        launcher.LaunchAsync(
            new CopilotCliRequest(BuildEntryPrompt(rawText), workingDirectory),
            cancellationToken);

    internal static string BuildEntryPrompt(string rawText) =>
        "Work on this Backlog item with GitHub Copilot CLI.\n\n"
        + "Use the item markdown as the task brief and preserve its intent.\n\n"
        + (rawText ?? string.Empty).TrimEnd();
}
