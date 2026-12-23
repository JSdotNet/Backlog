namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Opens a page's click demo in a window of its own, beside the main window (local
/// ADR 0043 §4), and names the window it shows in. The windows are the shell's, so the
/// Devbook asks rather than opens them; a host that opens no windows answers
/// <see cref="CanOpen"/> false, and the demo offers no New window.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-shown-demo-opens-in-a-window-of-its-own</remarks>
public interface IDevbookDemoWindows
{
    /// <summary>Whether this host opens windows at all.</summary>
    bool CanOpen { get; }

    /// <summary>Opens one more window on the demo <paramref name="demoPath"/> names, as
    /// the page <paramref name="page"/> opens lists it, in the repository
    /// <paramref name="repositoryAlias"/> names, opened at <paramref name="place"/> when
    /// one is given. Every call opens another.</summary>
    /// <param name="repositoryAlias">The repository the page is in.</param>
    /// <param name="page">The Domain menu path that offers the demo: a context folder, a
    /// page's file, or a Behaviour row.</param>
    /// <param name="demoPath">The demo's repository path, as the page lists it.</param>
    /// <param name="place">The demo address to open first, or null for the first.</param>
    void Open(string repositoryAlias, string page, string demoPath, string? place);

    /// <summary>Writes <paramref name="title"/> into the title bar of the popped-out
    /// window this scope renders. Nothing in the main window.</summary>
    void SetTitle(string title);
}
