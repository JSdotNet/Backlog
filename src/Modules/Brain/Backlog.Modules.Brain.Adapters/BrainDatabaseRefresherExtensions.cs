using Backlog.Modules.Devbook.Contracts.Database;
namespace Backlog.Modules.Brain.Adapters;

/// <summary>The refresher's watch over the Brain folder, under the Brain's
/// profile.</summary>
public static class BrainDatabaseRefresherExtensions
{
    /// <summary>Watches the Brain folder at <paramref name="brainRoot"/> under
    /// <see cref="BrainCorpusProfile"/> (<see cref="IDevbookDatabaseRefresher.Watch"/>).</summary>
    public static IDisposable WatchBrain(this IDevbookDatabaseRefresher refresher, string brainRoot)
    {
        ArgumentNullException.ThrowIfNull(refresher);
        return refresher.Watch(brainRoot, BrainCorpusProfile.Instance);
    }
}
