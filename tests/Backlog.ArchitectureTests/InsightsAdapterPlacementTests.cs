using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Insights module's provider adapters live in the module, one folder per
/// technology, and nowhere else (local ADR 0085 §8).
/// <para>
/// They started in <c>Backlog.Modules.Insights.UI/Adapters</c>, which made the pane
/// unhostable without all three provider clients and put HTTP-backed code in a screen
/// project. They then moved into the infrastructure project each one maps from, which
/// made GitHub and Claude each see the Insights context. They then sat in
/// <c>Backlog.Modules.Insights.Adapters</c>, which folded into the module: now they sit in
/// <c>Backlog.Modules.Insights</c> under <c>GitHub/</c> and <c>Claude/</c>,
/// over clients that see no module. What this stops is the drift
/// back either way: an adapter added to the UI project because the folder is still
/// there, or to a provider project because its client is next door.
/// </para>
/// </summary>
public sealed class InsightsAdapterPlacementTests
{
    private const string InsightsModule = "Backlog.Modules.Insights";
    private const string FoldedAdapters = "Backlog.Modules.Insights.Adapters";
    private const string InsightsUi = "Backlog.Modules.Insights.UI";
    private const string InsightsAbstractions = "Backlog.Modules.Insights.Contracts";

    private static readonly string[] Providers =
    [
        "Backlog.Infrastructure.GitHub",
        "Backlog.Infrastructure.Claude",
    ];

    public static TheoryData<string, string, string> ProviderAdapters => new()
    {
        { "GitHubActivitySource", "IActivitySource", "GitHub" },
        { "GitHubActivityBaselineSource", "IActivityBaselineSource", "GitHub" },
        { "CopilotSpendSource", "ICopilotSpendSource", "GitHub" },
        { "SettingsRepositoryDirectory", "IRepositoryDirectory", "GitHub" },
        { "GitHubDriftIssueSource", "IDriftIssueSource", "GitHub" },
        { "ClaudeSpendSource", "IClaudeSpendSource", "Claude" },
    };

    public static TheoryData<string> ProviderProjects => [.. Providers];

    [Theory]
    [MemberData(nameof(ProviderAdapters))]
    public void A_provider_adapter_lives_in_the_insights_folder_of_its_technology(
        string adapter, string port, string technology)
    {
        var declaration = Declaration(adapter, port);

        var elsewhere = SourceFiles(ProjectFolder("src", "Modules", "Insights", InsightsUi))
            .Concat(Providers.SelectMany(provider => SourceFiles(ProjectFolder("src", "Infrastructure", provider))))
            .Where(file => declaration.IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => file.FullName)
            .ToList();

        Assert.True(elsewhere.Count == 0, $"{adapter} is still declared outside {InsightsModule}: " + string.Join(", ", elsewhere));

        var home = SourceFiles(ProjectFolder("src", "Modules", "Insights", InsightsModule, technology))
            .Where(file => declaration.IsMatch(File.ReadAllText(file.FullName)))
            .ToList();

        Assert.True(
            home.Count == 1,
            $"Expected {adapter} answering {port} declared once in {InsightsModule}/{technology}, found {home.Count}.");
    }

    [Fact]
    public void The_module_sees_the_insights_published_surface_and_the_providers_and_no_screen()
    {
        Assert.False(
            Repository.HoldsSource(ProjectFolder("src", "Modules", "Insights", FoldedAdapters).FullName),
            $"src/Modules/Insights/{FoldedAdapters} is back; its adapters folded into {InsightsModule} (local ADR 0085 §8).");

        var references = Repository.ReferencedProjectNames(Project("src", "Modules", "Insights", InsightsModule)).ToList();

        Assert.Contains(InsightsAbstractions, references, StringComparer.OrdinalIgnoreCase);
        foreach (var provider in Providers)
        {
            Assert.Contains(provider, references, StringComparer.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(InsightsUi, references, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(ProviderProjects))]
    public void A_provider_project_keeps_its_client_and_sees_no_insights_project(string provider)
    {
        var references = Repository.ReferencedProjectNames(Project("src", "Infrastructure", provider)).ToList();

        Assert.DoesNotContain(
            references,
            reference => reference.StartsWith("Backlog.Modules.Insights", StringComparison.OrdinalIgnoreCase));
        Assert.False(
            Repository.HoldsSource(ProjectFolder("src", "Infrastructure", provider, "Insights").FullName),
            $"{provider} still has an Insights/ folder.");
    }

    [Fact]
    public void The_dashboard_ui_references_no_provider_adapter()
    {
        var references = Repository.ReferencedProjectNames(Project("src", "Modules", "Insights", InsightsUi)).ToList();

        foreach (var provider in Providers)
        {
            Assert.DoesNotContain(provider, references, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void AddInsightsAdapters_is_declared_once_in_the_module()
    {
        var registration = new FileInfo(Path.Combine(
            ProjectFolder("src", "Modules", "Insights", InsightsUi).FullName, "Extensions", "InsightsAdapterRegistration.cs"));

        Assert.False(registration.Exists, $"{registration.FullName} still exists.");

        var declared = SourceFiles(new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src")))
            .Where(file => Regex.IsMatch(File.ReadAllText(file.FullName), @"\bIServiceCollection\s+AddInsightsAdapters\s*\("))
            .Select(file => Path.GetRelativePath(Repository.Root.FullName, file.FullName).Replace('\\', '/'))
            .ToList();

        Assert.Equal([$"src/Modules/Insights/{InsightsModule}/Extensions/InsightsAdaptersRegistration.cs"], declared);
    }

    /// <summary>
    /// The Insights screens send the module's use cases (local ADR 0085 §6) rather than call its
    /// derivations: no part injects <c>IProductivityInsights</c>, <c>ICostInsights</c> or another
    /// derivation, so every read and every refresh goes through a handler and its pipeline.
    /// </summary>
    [Fact]
    public void The_insights_screens_send_the_use_cases_rather_than_call_the_derivations()
    {
        var screens = ProjectFolder("src", "Modules", "Insights", InsightsUi);
        var offenders = new List<string>();
        var sending = 0;

        foreach (var file in Repository.SourceFilesUnder(screens, ".razor", ".cs"))
        {
            var text = File.ReadAllText(file.FullName);
            sending += SendsAUseCase.Matches(text).Count;

            foreach (Match injected in InjectsADerivation.Matches(text))
                offenders.Add($"{Repository.RelativePath(file)}: {injected.Groups["port"].Value}");
        }

        Assert.True(sending >= 18, $"Only {sending} Insights use cases are sent from the screens; the rule would pass on nothing.");
        Assert.True(
            offenders.Count == 0,
            "An Insights screen injects a derivation; send the use case from Backlog.Modules.Insights.Contracts instead:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>An injection of one of the module's derivations, in a component or a constructor.</summary>
    private static readonly Regex InjectsADerivation = new(
        @"(@inject\s+|[(,]\s*)(?<port>I(Productivity|Session|Cost|Task|HoursWorked|Drift|Attention)Insights)\s+\w+",
        RegexOptions.Compiled);

    /// <summary>An injected handler of one of the module's use cases.</summary>
    private static readonly Regex SendsAUseCase = new(@"@inject\s+(ICommandHandler|IQueryHandler)<", RegexOptions.Compiled);

    private static Regex Declaration(string adapter, string port) =>
        new($@"\bclass\s+{adapter}\b[^{{]*:\s*[^{{]*\b{port}\b", RegexOptions.Singleline);

    private static FileInfo Project(params string[] segments)
    {
        var folder = ProjectFolder(segments);
        var project = new FileInfo(Path.Combine(folder.FullName, folder.Name + ".csproj"));

        Assert.True(project.Exists, $"{project.FullName} is not where this rule expects it.");
        return project;
    }

    private static DirectoryInfo ProjectFolder(params string[] segments) =>
        new(Path.Combine([Repository.Root.FullName, .. segments]));

    private static IEnumerable<FileInfo> SourceFiles(DirectoryInfo folder) =>
        folder.Exists
            ? folder.EnumerateFiles("*.cs", SearchOption.AllDirectories)
                .Where(f => !f.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            : [];
}
