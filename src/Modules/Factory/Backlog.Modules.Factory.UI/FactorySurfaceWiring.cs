using System.Collections.Concurrent;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// What the Factory tab reads from the window it is shown in (local ADR 0094 §23): who is editing
/// and a repository's figures. Which repository it shows is the Devbook pane's to say
/// (<see cref="FactorySurface.RepositoryAlias"/>).
/// <para>
/// One per window, with the window's view state. A window whose host fills nothing draws every
/// figure as unknown and stamps an edit with the account's name.
/// </para>
/// </summary>
public sealed class FactorySurfaceWiring
{
    /// <summary>Who saves an edit, as a display name, stamped on the version it makes.</summary>
    public Func<string>? Author { get; set; }

    /// <summary>The four figures of a repository, by alias. Null draws every figure as
    /// unknown.</summary>
    public Func<string, CancellationToken, Task<FactoryFigures>>? Figures { get; set; }

    private readonly ConcurrentDictionary<string, FactorySaveQueue> _saves = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The repository's saves in this window, the same ones for every page that shows
    /// it.</summary>
    internal FactorySaveQueue Saves(string repositoryAlias, TimeProvider clock) =>
        _saves.GetOrAdd(repositoryAlias, static (_, time) => new FactorySaveQueue(time), clock);
}
