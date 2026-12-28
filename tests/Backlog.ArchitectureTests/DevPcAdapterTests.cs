using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Where Dev PC Management's tools adapter and its rules live, and what its
/// contract project is left holding.
///
/// <para>The production <c>IDevToolService</c> used to sit inside the MAUI head,
/// then in <c>Backlog.Infrastructure.DevPc</c>, a project named after a context
/// that also held the context's rules. Local ADR 0085 §10 puts the rules — the tool
/// catalog seed, the command lines and refresh ordering, what an "Update all"
/// runs and the last-run record it keeps, and a row's status wording — in
/// <c>Backlog.Modules.DevPc</c>, and the code that starts processes and reads
/// the CLIs' answers in its <c>Cli/</c> folder, since the adapters folded into the
/// module (local ADR 0085 §8). The Dev PCs app and its harness compose that one adapter, and
/// no other app does (local ADR 0103 §1), and the contract
/// project holds contracts: the catalog types, the port, its null object and the
/// records a caller receives.</para>
/// </summary>
public class DevPcAdapterTests
{
    private const string Module = "Backlog.Modules.DevPc";
    private const string FoldedAdapter = "Backlog.Modules.DevPc.Adapters";

    /// <summary>The folder of the module that starts the processes and reads the CLIs' answers.</summary>
    private const string Cli = "Cli";
    private const string AdapterTests = "Backlog.Modules.DevPc.UnitTests";
    private const string Abstractions = "Backlog.Modules.DevPc.Contracts";
    private const string FormerAdapter = "Backlog.Infrastructure.DevPc";

    /// <summary>The only projects the module may see: its contracts and the kernel. Paths come
    /// from the host (local ADR 0103).</summary>
    private static readonly string[] AllowedModuleReferences = [Abstractions, "Backlog.SharedKernel"];

    [Fact]
    public void The_infrastructure_project_named_after_the_context_is_gone()
    {
        Assert.False(
            Repository.HoldsSource(PathOf("src", "Infrastructure", FormerAdapter)),
            $"src/Infrastructure/{FormerAdapter} is back; its rules belong in {Module} and its process calls in its {Cli}/ folder.");
        Assert.False(
            Repository.HoldsSource(PathOf("tests", FormerAdapter + ".UnitTests")),
            $"tests/{FormerAdapter}.UnitTests is back; the adapter's tests are {AdapterTests}.");
    }

    [Fact]
    public void The_tools_adapter_sits_in_the_module_and_not_in_the_desktop_head()
    {
        Assert.True(
            File.Exists(PathOf("src", "Modules", "DevPc", Module, Cli, "DevToolService.cs")),
            $"DevToolService.cs is not in src/Modules/DevPc/{Module}/{Cli}.");

        Assert.False(
            Repository.HoldsSource(PathOf("src", "Modules", "DevPc", FoldedAdapter)),
            $"src/Modules/DevPc/{FoldedAdapter} is back; its adapters folded into {Module} (local ADR 0085 §8).");

        Assert.False(
            File.Exists(PathOf("src", "App", "Backlog.Desktop", "Services", "DevToolService.cs")),
            "The desktop head still carries its own DevToolService.cs.");
    }

    /// <summary>The rules local ADR 0085 §10 names for this context sit in the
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

        Assert.DoesNotContain(declaration, AdapterSource(), StringComparison.Ordinal);
    }

    /// <summary>The service applies the module's rules rather than keeping its own
    /// copy: the status wording, the "Update all" sweep and the last-run checks
    /// were private methods of it.</summary>
    [Fact]
    public void The_service_keeps_no_private_copy_of_a_rule()
    {
        var service = File.ReadAllText(PathOf("src", "Modules", "DevPc", Module, Cli, "DevToolService.cs"));

        foreach (var moved in new[] { "string DescribeStatus(", "string AggregateStatus(", "string HostLabel(", "DevToolRunQueueItem.InUpdateAll" })
        {
            Assert.DoesNotContain(moved, service, StringComparison.Ordinal);
        }

        Assert.Contains("DevToolUpdateAll.RunAsync(", service, StringComparison.Ordinal);
        Assert.Contains("DevToolStatus.", service, StringComparison.Ordinal);

        var store = File.ReadAllText(PathOf("src", "Modules", "DevPc", Module, "FileSystem", "DevToolLastRunStore.cs"));
        Assert.Contains("DevToolLastRunRecord.IsWhole(", store, StringComparison.Ordinal);
        Assert.Contains("DevToolLastRunRecord.Redacted(", store, StringComparison.Ordinal);
    }

    /// <summary>Only the module's <c>Cli/</c> folder starts a process or asks the gallery: its
    /// rules, use cases and file stores do not. The one other reader of the network is the Dev PCs
    /// app's tool list, which falls back to GitHub (local ADR 0103 §3), over the client its
    /// composition hands it.</summary>
    [Fact]
    public void Only_the_cli_folder_starts_a_process()
    {
        var source = RulesSource();

        Assert.DoesNotContain("System.Diagnostics.Process", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessStartInfo", source, StringComparison.Ordinal);

        var networked = new DirectoryInfo(PathOf("src", "Modules", "DevPc", Module))
            .EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file) && !InFolder(file, Cli))
            .Where(file => File.ReadAllText(file.FullName).Contains("HttpClient", StringComparison.Ordinal))
            .Select(file => file.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["DevPcsComposition.cs", "ToolListReader.cs"], networked);
    }

    [Fact]
    public void The_module_references_only_its_contracts_and_the_kernel()
    {
        var project = ProjectOf(Module);

        AssertReferencesOnly(project, AllowedModuleReferences, Abstractions);

        var packages = XDocument.Load(project.FullName)
            .Descendants("PackageReference")
            .Select(package => (string?)package.Attribute("Include") ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(packages, package => package.Contains("Maui", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(packages, package => package.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Dev PC Management stands alone (local ADR 0103): it and its screens see no Work or
    /// Sessions module and not Backlog's file-system infrastructure.</summary>
    [Theory]
    [InlineData(Module)]
    [InlineData(Abstractions)]
    [InlineData("Backlog.Modules.DevPc.UI")]
    public void Dev_pc_management_references_no_work_or_sessions_module_and_no_file_system_infrastructure(string name)
    {
        var forbidden = Repository.ReferencedProjectNames(ProjectOf(name))
            .Where(reference =>
                reference.StartsWith("Backlog.Modules.Work", StringComparison.OrdinalIgnoreCase)
                || reference.StartsWith("Backlog.Modules.Sessions", StringComparison.OrdinalIgnoreCase)
                || string.Equals(reference, "Backlog.Infrastructure.FileSystem", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(forbidden.Count == 0, $"{name} references {string.Join(", ", forbidden)}.");
    }

    /// <summary>The modules are Dev PCs' alone (local ADR 0103 §1): no other project under
    /// <c>src/</c> references one.</summary>
    [Fact]
    public void Only_dev_pcs_and_the_dev_pc_modules_reference_dev_pc_management()
    {
        var referencing = Repository.ProjectsUnder("src")
            .Where(project => Repository.ReferencedProjectNames(project).Any(IsDevPcModule))
            .Select(project => Path.GetFileNameWithoutExtension(project.Name))
            .Where(name => !IsDevPcModule(name))
            .Order(StringComparer.Ordinal);

        Assert.Equal(["Backlog.DevPcs", "Backlog.DevPcs.WebHarness"], referencing);
    }

    private static bool IsDevPcModule(string project) =>
        project.StartsWith(Module, StringComparison.OrdinalIgnoreCase);

    /// <summary>The exhaustive-switch settings the switches over <c>DevToolKind</c>
    /// and <c>DevToolProvider</c> rely on — the adapter and the module have more of
    /// them than the contract does. They are set once in the root
    /// <c>Directory.Build.props</c> (BuildPolicyTests keeps a project from
    /// restating them), so what is checked here is that both inherit them: the
    /// root sets the pair and no nearer props file stands between either project
    /// and the root.</summary>
    [Theory]
    [InlineData(Module)]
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
        var harness = new DirectoryInfo(PathOf("src", "Harness", "Backlog.DevPcs.WebHarness"));
        Assert.True(harness.Exists, $"{harness.FullName} is not where the Dev PCs web harness lives any more.");

        var implementations = harness
            .EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Where(file => Implements.IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => Path.GetRelativePath(Repository.Root.FullName, file.FullName))
            .ToList();

        Assert.True(
            implementations.Count == 0,
            "The web harness declares its own IDevToolService. Compose the shared DevToolService from "
            + $"{Module} in its catalog-only configuration instead:\n" + string.Join('\n', implementations));

        var program = File.ReadAllText(Path.Combine(harness.FullName, "Program.cs"));
        Assert.Contains("DevToolService.CatalogOnly(", program, StringComparison.Ordinal);

        var references = Repository.ReferencedProjectNames(new FileInfo(Path.Combine(harness.FullName, "Backlog.DevPcs.WebHarness.csproj")));
        Assert.Contains(Module, references, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(FoldedAdapter, references, StringComparer.OrdinalIgnoreCase);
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
    /// one assembly that expands them is the module, whose adapter does, not the desktop head.</summary>
    [Fact]
    public void The_endpoint_placeholders_are_granted_to_the_adapter_and_not_the_desktop_head()
    {
        var project = XDocument.Load(PathOf("src", "Modules", "DevPc", Abstractions, $"{Abstractions}.csproj"));
        var granted = project.Descendants("InternalsVisibleTo")
            .Select(grant => (string?)grant.Attribute("Include") ?? string.Empty)
            .ToList();

        Assert.Contains(Module, granted);
        Assert.DoesNotContain(FoldedAdapter, granted);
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
                     $@"tests\{AdapterTests}\{AdapterTests}.csproj"
                 })
        {
            Assert.Contains(path, solution, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(path.Replace(@"\", @"\\"), filter, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(FormerAdapter, solution, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FormerAdapter, filter, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FoldedAdapter, solution, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FoldedAdapter, filter, StringComparison.OrdinalIgnoreCase);

        Assert.False(
            File.Exists(PathOf("tests", "Backlog.Desktop.UI.UnitTests", "DevToolTests.cs")),
            $"DevToolTests.cs belongs in tests/{AdapterTests} beside the code it covers.");
        Assert.True(File.Exists(PathOf("tests", AdapterTests, "DevToolTests.cs")));
    }

    /// <summary>
    /// The Dev PC screens send the module's use cases (local ADR 0085 §6) rather than call the tools
    /// port: a screen that injects <c>IDevToolService</c> reads only its <c>Changed</c> event, so
    /// every list, read and write goes through a handler and its pipeline.
    /// </summary>
    [Fact]
    public void The_dev_pc_screens_send_the_use_cases_rather_than_call_the_port()
    {
        var screens = new DirectoryInfo(PathOf("src", "Modules", "DevPc", "Backlog.Modules.DevPc.UI"));
        var offenders = new List<string>();
        var sending = 0;

        foreach (var file in Repository.SourceFilesUnder(screens, ".razor", ".cs"))
        {
            var text = File.ReadAllText(file.FullName);
            sending += SendsAUseCase.Matches(text).Count;

            foreach (Match injected in InjectsThePort.Matches(text))
            {
                var name = injected.Groups["name"].Value;
                foreach (Match call in new Regex($@"\b{name}\s*\??\.\s*(?<member>\w+)").Matches(text))
                {
                    if (call.Groups["member"].Value != "Changed")
                        offenders.Add($"{Repository.RelativePath(file)}: {name}.{call.Groups["member"].Value}");
                }
            }
        }

        Assert.True(sending >= 15, $"Only {sending} Dev PC use cases are sent from the screens; the rule would pass on nothing.");
        Assert.True(
            offenders.Count == 0,
            "A Dev PC screen calls the tools port; send the use case from Backlog.Modules.DevPc.Contracts instead:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>An injection of the tools port, in a component or a constructor.</summary>
    private static readonly Regex InjectsThePort = new(@"@inject\s+IDevToolService\s+(?<name>\w+)|IDevToolService\s+(?<name>\w+)\s*[,)]", RegexOptions.Compiled);

    /// <summary>An injected handler of one of the module's use cases.</summary>
    private static readonly Regex SendsAUseCase = new(@"@inject\s+(ICommandHandler|IQueryHandler)<", RegexOptions.Compiled);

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

    /// <summary>The module's adapter folders, <c>Cli/</c> and <c>FileSystem/</c>, read as one text.</summary>
    private static string AdapterSource() => SourceOf(Module, file => InFolder(file, Cli) || InFolder(file, "FileSystem"));

    /// <summary>The module outside its <c>Cli/</c> folder: its rules, use cases and file stores.</summary>
    private static string RulesSource() => SourceOf(Module, file => !InFolder(file, Cli));

    private static bool InFolder(FileInfo file, string folder) =>
        Path.GetRelativePath(PathOf("src", "Modules", "DevPc", Module), file.DirectoryName!)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Contains(folder, StringComparer.Ordinal);

    private static string SourceOf(string name, Func<FileInfo, bool> include)
    {
        var folder = new DirectoryInfo(PathOf("src", "Modules", "DevPc", name));
        return string.Join(
            '\n',
            folder.EnumerateFiles("*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(file) && include(file))
                .Select(file => File.ReadAllText(file.FullName)));
    }

    private static bool IsBuildOutput(FileInfo file) =>
        file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
        || file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}");

    private static string PathOf(params string[] segments) => Path.Combine([Repository.Root.FullName, .. segments]);
}
