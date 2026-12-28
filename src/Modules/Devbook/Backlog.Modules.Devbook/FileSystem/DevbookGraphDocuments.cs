using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.FileSystem;

/// <summary>Answers <see cref="IDevbookGraphDocuments"/> from the <c>_meta/graph.json</c>
/// files in the folders <see cref="IDevbookFolderSource"/> resolves.</summary>
public sealed class DevbookGraphDocuments(IDevbookFolderSource source) : IDevbookGraphDocuments
{
    public DevbookGraphDocument Read(string? folderKey, string? repositoryAlias)
    {
        var graphPath = string.IsNullOrEmpty(folderKey)
            ? RepositoryGraphPath(repositoryAlias)
            : FolderGraphPath(folderKey, repositoryAlias);

        if (graphPath is null) return new DevbookGraphDocument(false, null);

        return new DevbookGraphDocument(true, File.Exists(graphPath) ? File.ReadAllText(graphPath) : null);
    }

    private string? FolderGraphPath(string folderKey, string? repositoryAlias) =>
        source.Resolve(folderKey, repositoryAlias) is { Available: true, FullPath: { Length: > 0 } path }
            ? GraphIn(path)
            : null;

    /// <summary>
    /// Where the whole repository's graph is, or where it was first expected when no folder
    /// leads to one; null when no folder resolves. Every folder is tried because not all
    /// of them sit at the root: <c>instructions</c> resolves a level deeper.
    /// </summary>
    private string? RepositoryGraphPath(string? repositoryAlias)
    {
        string? expected = null;

        foreach (var setting in source.Folders(repositoryAlias))
        {
            if (!setting.Enabled) continue;

            var location = source.Resolve(setting.Key, repositoryAlias);
            if (location is not { Available: true, FullPath: { Length: > 0 } path }) continue;

            var root = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(root)) continue;

            var candidate = GraphIn(root);
            if (File.Exists(candidate)) return candidate;

            // A folder in the devbook layout sits one level deeper, under
            // .devbook/, so the repository root is the level above that.
            if (string.Equals(Path.GetFileName(root), DevbookFolderSetting.DevbookRoot, StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(root) is { Length: > 0 } repositoryRoot)
            {
                var beside = GraphIn(repositoryRoot);
                if (File.Exists(beside)) return beside;
            }

            expected ??= candidate;
        }

        return expected;
    }

    private static string GraphIn(string folder) => Path.Combine(folder, "_meta", "graph.json");
}
