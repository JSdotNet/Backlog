using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Insights module's provider adapters live in its own adapters project, one
/// folder per technology, and nowhere else (local ADR 0074 §2).
/// <para>
/// They started in <c>Backlog.Modules.Insights.UI/Adapters</c>, which made the pane
/// unhostable without all three provider clients and put HTTP-backed code in a screen
/// project. They then moved into the infrastructure project each one maps from, which
/// made GitHub, Claude and Azure Foundry each see the Insights context. Now they sit in
/// <c>Backlog.Modules.Insights.Adapters</c> under <c>GitHub/</c>, <c>Claude/</c> and
/// <c>AzureFoundry/</c>, over clients that see no module. What this stops is the drift
/// back either way: an adapter added to the UI project because the folder is still
/// there, or to a provider project because its client is next door.
/// </para>
/// </summary>
public sealed class InsightsAdapterPlacementTests
{
    private const string InsightsAdapters = "Backlog.Modules.Insights.Adapters";
    private const string InsightsUi = "Backlog.Modules.Insights.UI";
    private const string InsightsAbstractions = "Backlog.Modules.Insights.Abstractions";

    private static readonly string[] Providers =
    [
        "Backlog.Infrastructure.GitHub",
        "Backlog.Infrastructure.Claude",
        "Backlog.Infrastructure.AzureFoundry",
    ];

    public static TheoryData<string, string, string> ProviderAdapters => new()
    {
        { "GitHubActivitySource", "IActivitySource", "GitHub" },
        { "GitHubActivityBaselineSource", "IActivityBaselineSource", "GitHub" },
        { "CopilotSpendSource", "ICopilotSpendSource", "GitHub" },
        { "SettingsRepositoryDirectory", "IRepositoryDirectory", "GitHub" },
        { "GitHubDriftIssueSource", "IDriftIssueSource", "GitHub" },
        { "ClaudeSpendSource", "IClaudeSpendSource", "Claude" },
        { "AzureFoundrySpendSource", "IAzureFoundrySpendSource", "AzureFoundry" },
    };

    public static TheoryData<string> ProviderProjects => [.. Providers];

    [Theory]
    [MemberData(nameof(ProviderAdapters))]
    public void A_provider_adapter_lives_in_the_insights_adapters_folder_of_its_technology(
        string adapter, string port, string technology)
    {
        var declaration = Declaration(adapter, port);

        var elsewhere = SourceFiles(ProjectFolder("src", "Modules", "Insights", InsightsUi))
            .Concat(Providers.SelectMany(provider => SourceFiles(ProjectFolder("src", "Infrastructure", provider))))
            .Where(file => declaration.IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => file.FullName)
            .ToList();

        Assert.True(elsewhere.Count == 0, $"{adapter} is still declared outside {InsightsAdapters}: " + string.Join(", ", elsewhere));

        var home = SourceFiles(ProjectFolder("src", "Modules", "Insights", InsightsAdapters, technology))
            .Where(file => declaration.IsMatch(File.ReadAllText(file.FullName)))
            .ToList();

        Assert.True(
            home.Count == 1,
            $"Expected {adapter} answering {port} declared once in {InsightsAdapters}/{technology}, found {home.Count}.");
    }

    [Fact]
    public void The_adapters_project_sees_the_insights_published_surface_and_the_providers_only()
    {
        var references = Repository.ReferencedProjectNames(Project("src", "Modules", "Insights", InsightsAdapters)).ToList();

        Assert.Contains(InsightsAbstractions, references, StringComparer.OrdinalIgnoreCase);
        foreach (var provider in Providers)
        {
            Assert.Contains(provider, references, StringComparer.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("Backlog.Modules.Insights", references, StringComparer.OrdinalIgnoreCase);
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
            ProjectFolder("src", "Infrastructure", provider, "Insights").Exists,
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
    public void AddInsightsAdapters_is_declared_once_in_the_adapters_project()
    {
        var registration = new FileInfo(Path.Combine(
            ProjectFolder("src", "Modules", "Insights", InsightsUi).FullName, "Extensions", "InsightsAdapterRegistration.cs"));

        Assert.False(registration.Exists, $"{registration.FullName} still exists.");

        var declared = SourceFiles(new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src")))
            .Where(file => Regex.IsMatch(File.ReadAllText(file.FullName), @"\bIServiceCollection\s+AddInsightsAdapters\s*\("))
            .Select(file => Path.GetRelativePath(Repository.Root.FullName, file.FullName).Replace('\\', '/'))
            .ToList();

        Assert.Equal([$"src/Modules/Insights/{InsightsAdapters}/InsightsAdaptersRegistration.cs"], declared);
    }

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
