using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Contracts.Database;

/// <summary>
/// What another context asks of the app's devbook database refresher: watch a
/// corpus folder of its own under its profile, build its database now, and hear
/// when a database was rebuilt. <c>DevbookDatabaseRefresher</c> in Devbook's
/// adapters answers it; the composition root registers that one instance under
/// this port too.
/// </summary>
public interface IDevbookDatabaseRefresher
{
    /// <summary>Raised, off the UI thread, with the root whose database was just
    /// rebuilt.</summary>
    event Action<string>? Rebuilt;

    /// <summary>Watches the folder at <paramref name="root"/> under
    /// <paramref name="profile"/> and checks it whenever it changes. Dispose the
    /// result to stop watching.</summary>
    IDisposable Watch(string root, DevbookCorpusProfile profile);

    /// <summary>Checks <paramref name="repositoryRoot"/> now and rebuilds its
    /// database if it is not current. Returns whether a build ran.</summary>
    Task<bool> RefreshAsync(string repositoryRoot, CancellationToken cancellationToken = default);
}
