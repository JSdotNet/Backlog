using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Where Dev PC Management's tools adapter and its rules live, and what its
/// contract project is left holding.
///
/// <para>The production <c>IDevToolService</c> used to sit inside the MAUI head,
/// then in <c>Backlog.Infrastructure.DevPc</c>, a project named after a context
/// that also held the context's rules. Local ADR 0074 puts the rules — the tool
/// catalog seed, the command lines and refresh ordering, what an "Update all"
/// runs and the last-run record it keeps, and a row's status wording — in
/// <c>Backlog.Modules.DevPc</c>, and the code that starts processes and reads
/// the CLIs' answers in <c>Backlog.Modules.DevPc.Adapters</c>. Both hosts compose
/// that one adapter, and the contract project holds contracts: the catalog types,
/// the port, its null object and the records a caller receives.</para>
/// </summary>
public class DevPcAdapterTests
{
    private const string Module = "Backlog.Modules.DevPc";
    private const string Adapter = "Backlog.Modules.DevPc.Adapters";
    private const string AdapterTests = "Backlog.Modules.DevPc.Adapters.UnitTests";
    private const string Abstractions = "Backlog.Modules.DevPc.Abstractions";
    private const string FormerAdapter = "Backlog.Infrastructure.DevPc";

    /// <summary>The only projects the adapter may see: the rules it applies and the port it
    /// answers. Paths come from the host (local ADR 0103).</summary>
    private static readonly string[] AllowedAdapterReferences = [Module, Abstractions];

    /// <summary>The only projects the module may see (local ADR 0074 §4).</summary>
    private static readonly string[] AllowedModuleReferences = [Abstractions, "Backlog.SharedKernel"];

    [Fact]
    public void The_infrastructure_project_named_after_the_context_is_gone()
    {
        Assert.False(
            Directory.Exists(PathOf("src", "Infrastructure", FormerAdapter)),
            $"src/Infrastructure/{FormerAdapter} is back; its rules belong in {Module} and its process calls in {Adapter}.");
        Assert.False(
            Directory.Exists(PathOf("tests", FormerAdapter + ".UnitTests")),
            $"tests/{FormerAdapter}.UnitTests is back; the adapter's tests are {AdapterTests}.");
    }

    [Fact]
    public void The_tools_adapter_sits_beside_the_module_and_not_in_the_desktop_head()
    {
        Assert.True(
            File.Exists(PathOf("src", "Modules", "DevPc", Adapter, "DevToolService.cs")),
            $"DevToolService.cs is not in src/Modules/DevPc/{Adapter}.");

        Assert.False(
            File.Exists(PathOf("src", "App", "Backlog.Desktop", "Services", "DevToolService.cs")),
            "The desktop head still carries its own DevToolService.cs.");
    }

    /// <summary>The rules local ADR 0074 §3 names for this context sit in the
    /// module, and the adapter keeps none of them.</summary>
    [Theory]
    [InlineData("DevToolCatalogSeed.cs", "class DevToolCatalogSeed")]
    [InlineData("DevToolClaudeDesktopConfig.cs", "class DevToolClaudeDesktopConfig")]
    [InlineData("DevToolCommands.cs", "class DevToolCommands")]
    [InlineData("DevToolRefresh.cs", "class DevToolRefresh")]
    [InlineData("DevToolUpdateAll.cs", "class DevToolUpdateAll")]
    [InlineData("DevToolLastRunRecord.cs", "class DevToolLastRunRecord")]
    [InlineData("DevToolStatus.cs", "class DevToolStatus")]
    public void A_tool_rule_lives_in_the_module(string file, string declaration)
    {
        var path = PathOf("src", "Modules", "DevPc", Module, file);
        Assert.True(File.Exists(path), $"{file} is not in src/Modules/DevPc/{Module}.");
        Assert.Contains(declaration, File.ReadAllText(path), StringComparison.Ordinal);

        Assert.DoesNotContain(declaration, SourceOf(Adapter), StringComparison.Ordinal);
    }

    /// <summary>The service applies the module's rules rather than keeping its own
    /// copy: the status wording, the "Update all" sweep and the last-run checks
    /// were private methods of it.</summary>
    [Fact]
    public void The_service_keeps_no_private_copy_of_a_rule()
    {
        var service = File.ReadAllText(PathOf("src", "Modules", "DevPc", Adapter, "DevToolService.cs"));

        foreach (var moved in new[] { "string DescribeStatus(", "string AggregateStatus(", "string HostLabel(", "DevToolRunQueueItem.InUpdateAll" })
        {
            Assert.DoesNotContain(moved, service, StringComparison.Ordinal);
        }

        Assert.Contains("DevToolUpdateAll.RunAsync(", service, StringComparison.Ordinal);
        Assert.Contains("DevToolStatus.", service, StringComparison.Ordinal);

        var store = File.ReadAllText(PathOf("src", "Modules", "DevPc", Adapter, "DevToolLastRunStore.cs"));
        Assert.Contains("DevToolLastRunRecord.IsWhole(", store, StringComparison.Ordinal);
        Assert.Contains("DevToolLastRunRecord.Redacted(", store, StringComparison.Ordinal);
    }

    [Fact]
    public void The_module_starts_no_process()
    {
        var source = SourceOf(Module);

        Assert.DoesNotContain("System.Diagnostics.Process", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessStartInfo", source, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpClient", source, StringComparison.Ordinal);
    }

    [Fact]
    public void The_module_references_only_its_abstractions_and_the_kernel()
    {
        AssertReferencesOnly(ProjectOf(Module), AllowedModuleReferences, Abstractions);
    }

    /// <summary>Dev PC Management stands alone (local ADR 0103): its adapters see no Work or
    /// Sessions module and not Backlog's file-system infrastructure.</summary>
    [Fact]
    public void The_dev_pc_adapters_reference_no_work_or_sessions_module_and_no_file_system_infrastructure()
    {
        var forbidden = Repository.ReferencedProjectNames(ProjectOf(Adapter))
            .Where(reference =>
                reference.StartsWith("Backlog.Modules.Work", StringComparison.OrdinalIgnoreCase)
                || reference.StartsWith("Backlog.Modules.Sessions", StringComparison.OrdinalIgnoreCase)
                || string.Equals(reference, "Backlog.Infrastructure.FileSystem", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(forbidden.Count == 0, $"{Adapter} references {string.Join(", ", forbidden)}.");
    }

    [Fact]
    public void The_tools_adapter_references_only_the_rules_and_ports_it_answers()
    {
        var project = ProjectOf(Adapter);

        AssertReferencesOnly(project, AllowedAdapterReferences, Module);

        var packages = XDocument.Load(project.FullName)
            .Descendants("PackageReference")
            .Select(package => (string?)package.Attribute("Include") ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(packages, package => package.Contains("Maui", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(packages, package => package.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The exhaustive-switch settings the switches over <c>DevToolKind</c>
    /// and <c>DevToolProvider</c> rely on — the adapter and the module have more of
    /// them than the contract does. They are set once in the root
    /// <c>Directory.Build.props</c> (BuildPolicyTests keeps a project from
    /// restating them), so what is checked here is that both inherit them: the
    /// root sets the pair and no nearer props file stands between either project
    /// and the root.</summary>
    [Theory]
    [InlineData(Module)]
    [InlineData(Adapter)]
    public void The_project_fails_the_build_on_an_unhandled_enum_member(string name)
    {
        var root = XDocument.Load(PathOf("Directory.Build.props"));

        var errors = string.Join(';', root.Descendants("WarningsAsErrors").Select(element => element.Value));
        var silenced = string.Join(';', root.Descendants("NoWarn").Select(element => element.Value));

        Assert.Contains("CS8509", errors, StringComparison.Ordinal);
        Assert.Contains("CS8524", silenced, StringComparison.Ordinal);

        for (var directory = ProjectOf(name).Directory;
            directory is not null && !string.Equals(directory.FullName.TrimEnd(Path.DirectorySeparatorChar), Repository.Root.FullName.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
            directory = directory.Parent)
        {
            Assert.False(
                File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")),
                $"{directory.FullName} has a Directory.Build.props of its own, so {name} no longer takes the root's exhaustive-switch settings.");
        }
    }

    [Fact]
    public void The_web_harness_composes_the_shared_adapter_rather_than_its_own()
    {
        var harness = new DirectoryInfo(PathOf("src", "Harness", "Backlog.Desktop.WebHarness"));
        Assert.True(harness.Exists, $"{harness.FullName} is not where the desktop web harness lives any more.");

        var implementations = harness
            .EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Where(file => Implements.IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => Path.GetRelativePath(Repository.Root.FullName, file.FullName))
            .ToList();

        Assert.True(
            implementations.Count == 0,
            "The web harness declares its own IDevToolService. Compose the shared DevToolService from "
            + $"{Adapter} in its catalog-only configuration instead:\n" + string.Join('\n', implementations));

        var program = File.ReadAllText(Path.Combine(harness.FullName, "Program.cs"));
        Assert.Contains("DevToolService.CatalogOnly(", program, StringComparison.Ordinal);

        var references = Repository.ReferencedProjectNames(new FileInfo(Path.Combine(harness.FullName, "Backlog.Desktop.WebHarness.csproj")));
        Assert.Contains(Adapter, references, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_contract_project_holds_no_command_lines_or_their_parsers()
    {
        var source = SourceOf(Abstractions);

        foreach (var moved in new[]
                 {
                     "class DevToolCommands",
                     "class DevToolRefresh",
                     "class DevToolClaudeDesktopConfig",
                     "record DevToolClaudeDesktopServer"
                 })
        {
            Assert.DoesNotContain(moved, source, StringComparison.Ordinal);
        }

        // And it still holds what it is for, so the rule above cannot pass by the
        // folder having been emptied.
        foreach (var kept in new[]
                 {
                     "interface IDevToolService",
                     "class UnsupportedDevToolService",
                     "class DevToolConfiguration",
                     "enum DevToolKind",
                     "enum DevToolVersionAuthority",
                     "record DevToolInfo(",
                     "record DevToolCatalog(",
                     "record DevToolCommand(",
                     "record DevToolActionResult("
                 })
        {
            Assert.Contains(kept, source, StringComparison.Ordinal);
        }
    }

    /// <summary>The endpoint placeholders stay internal to the contract, and the
    /// one assembly that expands them is the adapter, not the desktop head.</summary>
    [Fact]
    public void The_endpoint_placeholders_are_granted_to_the_adapter_and_not_the_desktop_head()
    {
        var project = XDocument.Load(PathOf("src", "Modules", "DevPc", Abstractions, $"{Abstractions}.csproj"));
        var granted = project.Descendants("InternalsVisibleTo")
            .Select(grant => (string?)grant.Attribute("Include") ?? string.Empty)
            .ToList();

        Assert.Contains(Adapter, granted);
        Assert.DoesNotContain(FormerAdapter, granted);
        Assert.DoesNotContain("Backlog.Desktop", granted);
    }

    [Fact]
    public void The_new_projects_are_in_the_solution_and_its_filter()
    {
        var solution = Repository.SolutionProjects();
        var filter = File.ReadAllText(PathOf("Backlog.WithoutAppHeads.slnf"));

        foreach (var path in new[]
                 {
                     $@"src\Modules\DevPc\{Module}\{Module}.csproj",
                     $@"src\Modules\DevPc\{Adapter}\{Adapter}.csproj",
                     $@"tests\{AdapterTests}\{AdapterTests}.csproj"
                 })
        {
            Assert.Contains(path, solution, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(path.Replace(@"\", @"\\"), filter, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(FormerAdapter, solution, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FormerAdapter, filter, StringComparison.OrdinalIgnoreCase);

        Assert.False(
            File.Exists(PathOf("tests", "Backlog.Desktop.UI.UnitTests", "DevToolTests.cs")),
            $"DevToolTests.cs belongs in tests/{AdapterTests} beside the code it covers.");
        Assert.True(File.Exists(PathOf("tests", AdapterTests, "DevToolTests.cs")));
    }

    /// <summary>A type declaration whose base list names the port.</summary>
    private static readonly Regex Implements = new(
        @"\b(class|record)\s+\w+[^{;]*:\s*[^{;]*\bIDevToolService\b",
        RegexOptions.Compiled);

    private static void AssertReferencesOnly(FileInfo project, string[] allowed, string required)
    {
        var references = Repository.ReferencedProjectNames(project).ToList();
        var unexpected = references
            .Where(reference => !allowed.Contains(reference, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.Contains(required, references, StringComparer.OrdinalIgnoreCase);
        Assert.True(
            unexpected.Count == 0,
            $"{Path.GetFileNameWithoutExtension(project.Name)} references projects outside {string.Join(", ", allowed)}: {string.Join(", ", unexpected)}");
    }

    private static FileInfo ProjectOf(string name)
    {
        var project = new FileInfo(PathOf("src", "Modules", "DevPc", name, $"{name}.csproj"));
        Assert.True(project.Exists, $"{project.FullName} does not exist.");
        return project;
    }

    private static string SourceOf(string name)
    {
        var folder = new DirectoryInfo(PathOf("src", "Modules", "DevPc", name));
        return string.Join(
            '\n',
            folder.EnumerateFiles("*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(file))
                .Select(file => File.ReadAllText(file.FullName)));
    }

    private static bool IsBuildOutput(FileInfo file) =>
        file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
        || file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}");

    private static string PathOf(params string[] segments) => Path.Combine([Repository.Root.FullName, .. segments]);
}
