// The component's published namespace, not the folder's: see the note at the top
// of Settings.razor for why the two must differ.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The sentence a settings page shows for a write the repository registry store
/// answered (local ADR 0079 §3): the refusal's own message, or null when the write
/// went through. The store returns a <see cref="Result"/>; the pages still show the
/// text they showed when it returned that sentence itself.
/// </summary>
internal static class SettingsRefusal
{
    /// <summary>The message of <paramref name="result"/> when it failed, else null.</summary>
    public static string? Refusal(this Result result) => result is Failure { Error: var error } ? error.Message : null;
}
