namespace Backlog.Modules.Factory.UI;

/// <summary>
/// What the Factory tab reads from the window it is shown in (local ADR 0098 §2 and §7, local ADR
/// 0094 §23): the repository the window's scope has selected, and who is editing.
/// <para>
/// One per window, with the window's view state. The host fills it from the window's own state,
/// so the tab draws the same in the main window and in a window of its own. A window whose host
/// fills nothing shows no repository and asks for one.
/// </para>
/// </summary>
public sealed class FactorySurfaceWiring
{
    /// <summary>The repository the window's scope has selected, by alias — its anchor, the
    /// first chip taken — or null while none or only the Brain is.</summary>
    public Func<string?>? RepositoryAlias { get; set; }

    /// <summary>Who saves an edit, as a display name, stamped on the version it makes.</summary>
    public Func<string>? Author { get; set; }

    /// <summary>The four figures of a repository, by alias. Null draws every figure as
    /// unknown.</summary>
    public Func<string, CancellationToken, Task<FactoryFigures>>? Figures { get; set; }
}
