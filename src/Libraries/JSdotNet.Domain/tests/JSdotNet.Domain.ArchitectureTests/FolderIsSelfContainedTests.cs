namespace JSdotNet.Domain.ArchitectureTests;

/// <summary>
/// The JSdotNet.Domain folder builds without the repository around it (local ADR 0079 §1):
/// no build file in it references a <c>Backlog.*</c> project, a package outside its own
/// <c>Directory.Packages.props</c>, or a path outside the folder.
/// </summary>
public class FolderIsSelfContainedTests
{
    private static readonly string Root = FolderPolicy.FindRoot(AppContext.BaseDirectory);

    private static readonly IReadOnlySet<string> Declared =
        FolderPolicy.DeclaredPackages(File.ReadAllText(Path.Combine(Root, "Directory.Packages.props")));

    private static string Fixture => Path.Combine(Root, "src", "JSdotNet.Domain.Fixture", "JSdotNet.Domain.Fixture.csproj");

    public static TheoryData<string> BuildFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Root, "*.*proj", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(Root, "*.props", SearchOption.AllDirectories))
                     .Concat(Directory.EnumerateFiles(Root, "*.targets", SearchOption.AllDirectories))
                     .Where(file => !IsBuildOutput(file))
                     .Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(Root, file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(BuildFiles))]
    public void Should_ReferenceNothingOutsideTheFolder_When_ItIsABuildFileInTheFolder(string relativePath)
    {
        var path = Path.Combine(Root, relativePath);

        Assert.Empty(FolderPolicy.Violations(Root, path, File.ReadAllText(path), Declared));
    }

    [Theory]
    [InlineData("Directory.Build.props")]
    [InlineData("Directory.Packages.props")]
    [InlineData("global.json")]
    [InlineData("tests/Directory.Build.props")]
    public void Should_KeepItsOwnBuildFile_When_TheFolderIsBuilt(string file)
    {
        // Without its own, MSBuild and the SDK would silently find the host repository's.
        Assert.True(File.Exists(Path.Combine(Root, file)), $"The folder has no {file} of its own.");
    }

    [Fact]
    public void Should_ListOnlyFolderProjects_When_TheFolderSolutionIsRead()
    {
        var solution = File.ReadAllText(Path.Combine(Root, FolderPolicy.SolutionFileName));

        Assert.Empty(FolderPolicy.SolutionViolations(Root, solution));
    }

    [Fact]
    public void Should_ListEveryProjectInTheFolder_When_TheFolderSolutionIsRead()
    {
        var solution = File.ReadAllText(Path.Combine(Root, FolderPolicy.SolutionFileName)).Replace('\\', '/');
        var projects = Directory.EnumerateFiles(Root, "*.csproj", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'));

        Assert.All(projects, project => Assert.Contains($"\"{project}\"", solution, StringComparison.Ordinal));
    }

    [Fact]
    public void Should_Fail_When_AProjectReferencesABacklogProject()
    {
        const string project = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="..\Backlog.SharedKernel\Backlog.SharedKernel.csproj" />
              </ItemGroup>
            </Project>
            """;

        Assert.Contains(
            FolderPolicy.Violations(Root, Fixture, project, Declared),
            violation => violation.Contains("Backlog project", StringComparison.Ordinal));
    }

    [Fact]
    public void Should_Fail_When_AProjectReferencesAnUndeclaredPackage()
    {
        const string project = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Newtonsoft.Json" />
              </ItemGroup>
            </Project>
            """;

        Assert.Contains(
            FolderPolicy.Violations(Root, Fixture, project, Declared),
            violation => violation.Contains("'Newtonsoft.Json' is not declared", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""<ItemGroup><ProjectReference Include="..\..\..\..\Core\Shared\Shared.csproj" /></ItemGroup>""")]
    [InlineData("""<Import Project="..\..\..\..\..\Directory.Build.props" />""")]
    [InlineData("""<Import Project="$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))" />""")]
    [InlineData("""<ItemGroup><Compile Include="..\..\..\..\..\tests\Shared\Polling.cs" Link="Shared\Polling.cs" /></ItemGroup>""")]
    [InlineData("""<ItemGroup><None Include="$(SolutionDir)README.md" /></ItemGroup>""")]
    [InlineData("""<ItemGroup><Reference Include="Some"><HintPath>..\..\..\..\lib\Some.dll</HintPath></Reference></ItemGroup>""")]
    [InlineData("""<ItemGroup><Reference Include="..\..\..\..\lib\Some.dll" /></ItemGroup>""")]
    public void Should_Fail_When_AProjectNamesAPathOutsideTheFolder(string content)
    {
        var project = $"""<Project Sdk="Microsoft.NET.Sdk">{content}</Project>""";

        Assert.Contains(
            FolderPolicy.Violations(Root, Fixture, project, Declared),
            violation => violation.Contains("outside the folder", StringComparison.Ordinal));
    }

    [Fact]
    public void Should_Pass_When_AProjectStaysInsideTheFolder()
    {
        const string project = """
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="$(MSBuildThisFileDirectory)..\..\Directory.Build.props" />
              <ItemGroup>
                <ProjectReference Include="..\JSdotNet.Domain\JSdotNet.Domain.csproj" />
                <PackageReference Include="xunit.v3" />
                <None Include="..\..\README.md" Pack="true" PackagePath="\" />
                <Using Include="Xunit" />
              </ItemGroup>
            </Project>
            """;

        Assert.Empty(FolderPolicy.Violations(Root, Fixture, project, Declared));
    }

    [Fact]
    public void Should_Fail_When_TheSolutionListsAProjectOutsideTheFolder()
    {
        const string solution = """
            <Solution>
              <Project Path="../../Core/Backlog.SharedKernel/Backlog.SharedKernel.csproj" />
            </Solution>
            """;

        Assert.Single(FolderPolicy.SolutionViolations(Root, solution));
    }

    private static bool IsBuildOutput(string file)
    {
        var separator = Path.DirectorySeparatorChar;
        return file.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase)
            || file.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase);
    }
}
