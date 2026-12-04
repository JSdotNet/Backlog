namespace Backlog.Modules.Factory.UI;

/// <summary>
/// What the Factory tab reads from the window it is shown in (local ADR 0043 §1, §5, local ADR
/// 0079 §2): the repository the window's scope has selected, and who is editing.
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

    /// <summary>The open notifications about a repository, by alias, newest first: what the
    /// Needs you strip lists. Null draws no strip.</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<FactoryNeed>>>? NeedsYou { get; set; }

    /// <summary>Calls the action whenever a notification changes, until the handle is
    /// disposed, so the strip follows an answer given anywhere. Null leaves the strip as it was
    /// read when the repository was opened.</summary>
    public Func<Action, IDisposable>? WatchNeeds { get; set; }

    /// <summary>Opens the notification centre on a notification, where the person answers it.</summary>
    public Action<Guid>? OpenNotification { get; set; }

    /// <summary>The four figures of a repository, by alias. Null draws every figure as
    /// unknown.</summary>
    public Func<string, CancellationToken, Task<FactoryFigures>>? Figures { get; set; }
}
