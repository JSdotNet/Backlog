using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Devbook.Adapters.Sqlite;

/// <summary>
/// Opens the devbook database for a repository scope, given only the port every
/// knowledge consumer already has: it picks which resolved folder to step up from,
/// and <see cref="DevbookDatabaseLocation"/> steps up. Every enabled folder is tried,
/// since <c>instructions</c> resolves into <c>.github</c>, deeper than the rest.
/// <para>
/// <see langword="null"/> is an ordinary answer: no repository, no database, a rebuild
/// in flight, or a <c>schemaVersion</c> this reader does not know.
/// </para>
/// </summary>
public static class DevbookDatabaseSource
{
    public static DevbookDatabase? TryOpen(IDevbookFolderSource folders, string? repositoryAlias)
    {
        ArgumentNullException.ThrowIfNull(folders);

        foreach (var setting in folders.Folders(repositoryAlias))
        {
            if (!setting.Enabled) continue;

            var location = folders.Resolve(setting.Key, repositoryAlias);
            if (location is not { Available: true, FullPath: { Length: > 0 } path }) continue;

            if (DevbookDatabase.TryOpenForFolder(path) is { } database) return database;
        }

        return null;
    }
}
