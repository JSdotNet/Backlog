using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Where Dev PC Management's module tests live.
///
/// <para>They used to sit in <c>Backlog.Desktop.UI.UnitTests</c>, which also holds
/// the shell, the other module screens and their composition, so a change to the
/// tools pane rebuilt and reran the whole of that suite. The files that test only
/// <c>Backlog.Modules.DevPc.Contracts</c>, <c>Backlog.Modules.DevPc.UI</c> and
/// <c>Backlog.Modules.DevPc</c> (whose adapter sits behind the pane) live in a test project
/// of their own now, <c>Backlog.Modules.DevPc.UnitTests</c>, which the adapter's own tests
/// joined when the adapters folded into the module (<see cref="DevPcAdapterTests"/>).
/// None is left in the desktop UI tests: Backlog's desktop app holds no Dev PC code
/// (local ADR 0103 §1).</para>
/// </summary>
public class DevPcModuleTestPlacementTests
{
    private const string ModuleTests = "Backlog.Modules.DevPc.UnitTests";
    private const string DesktopUiTests = "Backlog.Desktop.UI.UnitTests";

    /// <summary>The files that test the Dev PC module alone.</summary>
    public static TheoryData<string> ModuleTestFiles() =>
    [
        "ToolsPaneTests.cs",
        "ToolsPaneDesignAlignmentTests.cs",
        "ToolsPaneOverviewTests.cs",
        "ToolsPaneRailLayoutTests.cs",
        "ToolsPaneRunStatesTests.cs",
        "ToolsPaneTabsTests.cs",
        "DevToolOutputTests.cs",
        "DevToolApplicationTests.cs",
        "McpEndpointExpansionTests.cs",
        "ProcessEnvironmentCollection.cs",
        "DevToolMcpServerTests.cs",
        "HarnessDevToolServiceTests.cs",
        "McpRegistrationDriftTests.cs",
        "ClaudeHttpRegistrationArgumentTests.cs",
        "ToolsInventoryLayoutTests.cs"
    ];

    [Theory]
    [MemberData(nameof(ModuleTestFiles))]
    public void The_module_test_lives_in_the_module_test_project(string file)
    {
        Assert.False(
            File.Exists(PathOf("tests", DesktopUiTests, file)),
            $"{file} tests only the Dev PC module, so it belongs in tests/{ModuleTests} rather than tests/{DesktopUiTests}.");

        var moved = PathOf("tests", ModuleTests, file);
        Assert.True(File.Exists(moved), $"{file} is not in tests/{ModuleTests}.");

        var source = File.ReadAllText(moved);
        var namespaces = Namespace.Matches(source).Select(match => match.Groups[1].Value).ToList();
        Assert.Equal([ModuleTests], namespaces);
        Assert.DoesNotContain($"using static {DesktopUiTests}.", source, StringComparison.Ordinal);
    }

    /// <summary>The helpers other test classes borrow — <c>ToolsPaneTests.FakeDevToolService</c>
    /// and the process-environment collection — moved with the files that declare them
    /// rather than being copied, so each is declared once across the two projects and
    /// tests/Shared.</summary>
    [Theory]
    [InlineData(@"record\s+FakeDevToolService\b")]
    [InlineData(@"class\s+ProcessEnvironmentCollection\b")]
    public void A_shared_helper_is_declared_once(string declaration)
    {
        var pattern = new Regex(declaration);
        var declaring = new[] { ModuleTests, DesktopUiTests, "Shared" }
            .Select(project => PathOf("tests", project))
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => pattern.IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Single(declaring);
    }

    [Fact]
    public void The_module_test_project_is_in_the_solution_and_its_filter()
    {
        var solution = Repository.SolutionProjects();
        var filter = File.ReadAllText(PathOf("Backlog.WithoutAppHeads.slnf"));
        var path = $@"tests\{ModuleTests}\{ModuleTests}.csproj";

        Assert.Contains(path, solution, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(path.Replace(@"\", @"\\"), filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The project takes its runner, output type and coverage from
    /// <c>tests/Directory.Build.props</c> like every other test project, and
    /// references the Dev PC projects it covers but not the desktop app, its harness
    /// or the phone.</summary>
    [Fact]
    public void The_module_test_project_references_dev_pc_and_not_the_desktop_app()
    {
        var project = new FileInfo(PathOf("tests", ModuleTests, $"{ModuleTests}.csproj"));
        Assert.True(project.Exists, $"{project.FullName} does not exist.");

        var document = XDocument.Load(project.FullName);
        Assert.Empty(document.Descendants("OutputType"));

        var packages = document.Descendants("PackageReference")
            .Select(package => (string?)package.Attribute("Include") ?? string.Empty)
            .ToList();
        foreach (var inherited in new[] { "xunit.v3", "xunit.runner.visualstudio", "Microsoft.NET.Test.Sdk", "Microsoft.Testing.Extensions.CodeCoverage" })
        {
            Assert.DoesNotContain(inherited, packages, StringComparer.OrdinalIgnoreCase);
        }

        var referenced = Repository.ReferencedProjectNames(project);
        foreach (var covered in new[] { "Backlog.Modules.DevPc.Contracts", "Backlog.Modules.DevPc.UI", "Backlog.Modules.DevPc" })
        {
            Assert.Contains(covered, referenced, StringComparer.OrdinalIgnoreCase);
        }

        foreach (var desktop in new[] { "Backlog.Desktop.UI", "Backlog.Desktop.WebHarness", "Backlog.Mobile.UI" })
        {
            Assert.DoesNotContain(desktop, referenced, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("Backlog.Modules.DevPc.Contracts")]
    [InlineData("Backlog.Modules.DevPc.UI")]
    public void The_dev_pc_project_grants_its_internals_to_the_module_tests(string name)
    {
        var project = XDocument.Load(PathOf("src", "Modules", "DevPc", name, $"{name}.csproj"));
        var granted = project.Descendants("InternalsVisibleTo")
            .Select(grant => (string?)grant.Attribute("Include") ?? string.Empty)
            .ToList();

        Assert.Contains(ModuleTests, granted);
    }

    /// <summary>A file-scoped or block namespace declaration.</summary>
    private static readonly Regex Namespace = new(@"^namespace\s+([\w.]+)", RegexOptions.Compiled | RegexOptions.Multiline);

    private static string PathOf(params string[] segments) => Path.Combine([Repository.Root.FullName, .. segments]);
}
