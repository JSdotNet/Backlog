namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The repository's own C4 workspace, read the way the app reads it: every
/// <c>!include</c> of a file under <c>.devbook/architecture/c4/</c> — the levels
/// <c>devbook:c4-update</c> generates among them — spliced in where it stands.
/// Read without the includes, the generated containers and components are missing
/// and every hand-written <c>!element</c> that reopens one names nothing.
/// </summary>
internal static class CommittedWorkspace
{
    private static string ArchitectureFolder => Path.Combine(RepositoryRoot.Root.FullName, ".devbook", "architecture");

    public static C4Workspace Read(string name = "workspace.dsl") =>
        C4DslReader.Read(File.ReadAllText(Path.Combine(ArchitectureFolder, name)), new C4ReadOptions
        {
            File = $".devbook/architecture/{name}",
            Include = IncludeFromC4Folder
        });

    private static C4IncludedFile? IncludeFromC4Folder(string target, string? fromFile)
    {
        if (fromFile is null || Path.IsPathRooted(target) || target.Contains(':')) return null;

        var root = RepositoryRoot.Root.FullName;
        var from = Path.GetFullPath(Path.Combine(root, fromFile));
        var resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(from)!, target));
        var allowed = Path.Combine(ArchitectureFolder, "c4") + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !File.Exists(resolved)) return null;

        return new C4IncludedFile(Path.GetRelativePath(root, resolved).Replace('\\', '/'), File.ReadAllText(resolved));
    }
}
