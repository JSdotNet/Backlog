namespace Backlog.ArchitectureTests;

/// <summary>
/// A module's domain folder is named <c>Domain/</c> (local ADR 0085 §5), so no folder under
/// <c>src</c> may be named <c>DomainModels</c>.
/// </summary>
public sealed class DomainFolderNameTests
{
    [Fact]
    public void No_folder_under_src_is_named_DomainModels()
    {
        var src = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src"));
        Assert.True(src.Exists, $"{src.FullName} does not exist, so the rule would pass on nothing.");

        var offenders = src
            .EnumerateDirectories("DomainModels", SearchOption.AllDirectories)
            .Where(folder => !folder.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                          && !folder.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(Repository.RelativePath)
            .ToList();

        Assert.True(offenders.Count == 0, "Name these folders Domain/: " + string.Join(", ", offenders));
    }
}
