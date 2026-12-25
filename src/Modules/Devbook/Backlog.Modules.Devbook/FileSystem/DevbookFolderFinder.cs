using Backlog.Modules.Devbook.Contracts;

namespace Backlog.Modules.Devbook.FileSystem;

/// <summary>Answers <see cref="IDevbookFolderFinder"/> from the disk.</summary>
public sealed class DevbookFolderFinder : IDevbookFolderFinder
{
    private const string InstructionsKey = "instructions";

    public DevbookFoundFolder Find(DevbookFolderLocation area, string? relativePath = null)
    {
        ArgumentNullException.ThrowIfNull(area);
        ArgumentException.ThrowIfNullOrWhiteSpace(area.FullPath);

        var rootPath = area.FullPath;
        if (string.IsNullOrWhiteSpace(relativePath)) return Existing(rootPath);

        var fullPath = FullPath(rootPath, relativePath);
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        if (!fullPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            && !fullPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return new DevbookFoundFolder(DevbookFoundFolderState.OutsideRoot, fullPath);
        }

        var found = Existing(fullPath);
        if (found.State is DevbookFoundFolderState.Missing
            && string.Equals(area.Key, InstructionsKey, StringComparison.OrdinalIgnoreCase)
            && AgentsPath(relativePath) is { } agentsPath
            && Existing(FullPath(rootPath, agentsPath)) is { State: DevbookFoundFolderState.Found } agents)
        {
            return agents;
        }

        return found;
    }

    /// <summary>The same path under <c>.agents</c>, for one under <c>.agent</c>, which is how
    /// the instructions menu shows either folder; null for any other path.</summary>
    private static string? AgentsPath(string relativePath)
    {
        if (string.Equals(relativePath, ".agent", StringComparison.OrdinalIgnoreCase)) return ".agents";

        return relativePath.StartsWith(".agent/", StringComparison.OrdinalIgnoreCase)
            ? ".agents/" + relativePath[".agent/".Length..]
            : null;
    }

    private static string FullPath(string rootPath, string relativePath) =>
        Path.GetFullPath(Path.Combine(rootPath, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private static DevbookFoundFolder Existing(string fullPath) =>
        new(Directory.Exists(fullPath) ? DevbookFoundFolderState.Found : DevbookFoundFolderState.Missing, fullPath);
}
