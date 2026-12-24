namespace Backlog.ArchitectureTests;

/// <summary>What counts as gone: a folder with no source file, whatever a build left in it.</summary>
public sealed class RepositoryTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-holds-source");

    [Fact]
    public void A_folder_that_is_not_there_holds_no_source() =>
        Assert.False(Repository.HoldsSource(Path.Combine(_temp.Path, "never")));

    [Fact]
    public void A_folder_with_only_build_output_holds_no_source()
    {
        Write("bin/Debug/net11.0/Backlog.Old.dll");
        Write("obj/project.assets.json");
        Write("obj/Debug/net11.0/Backlog.Old.AssemblyInfo.cs");

        Assert.False(Repository.HoldsSource(_temp.Path));
    }

    [Theory]
    [InlineData("Old.cs")]
    [InlineData("Backlog.Old.csproj")]
    [InlineData("Adapters/Deep/Old.cs")]
    [InlineData("Panes/Old.razor")]
    [InlineData("Panes/Old.razor.css")]
    [InlineData("Scripts/old.ts")]
    [InlineData("Old.xaml")]
    public void A_folder_with_a_source_file_beside_its_build_output_holds_source(string file)
    {
        Write("bin/Debug/net11.0/Backlog.Old.dll");
        Write(file);

        Assert.True(Repository.HoldsSource(_temp.Path));
    }

    public void Dispose() => _temp.Dispose();

    private void Write(string relativePath)
    {
        var path = Path.Combine([_temp.Path, .. relativePath.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
    }
}
