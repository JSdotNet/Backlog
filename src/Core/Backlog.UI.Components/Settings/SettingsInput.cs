namespace Backlog.UI.Components.Settings;

/// <summary>What the settings pages, the shell's and the modules', say about a field and a
/// write the same way.</summary>
public static class SettingsInput
{
    /// <summary>The input's classes for a field whose rejection is reported in the status line
    /// beside it rather than by the component.</summary>
    public static string ClassFor(string? error) =>
        error is null ? "setting__input" : "setting__input setting__input--error";

    /// <summary>The message of <paramref name="result"/> when it failed, else null: the sentence
    /// a page shows for a write a store answered.</summary>
    public static string? Refusal(this Result result) => result is Failure { Error: var error } ? error.Message : null;
}
