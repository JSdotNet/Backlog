using System.Text;

using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Technology view's promises (<c>.devbook/domain/devbook/requirements.md#technology-view</c>),
/// one test per case, each over the technologies the case names.
/// <para>
/// Every test writes its own <c>.tech</c> layer files into a temporary clone and
/// renders the whole Technology panel over the real folder source and reader, so
/// what a case reads — a measure, a quadrant, a colour — is computed from the
/// chapters' own <c>depends-on</c>, never handed in.
/// </para>
/// </summary>
public sealed class TechnologyViewTests : IDisposable
{
    internal const string Shared = "shared.md";
    private const string Cloud = "cloud.md";

    private readonly List<TemporaryDirectory> _roots = [];

    // ---- The selection is shared across the views ----

    [Fact]
    public async Task From_Overview_to_Dependencies()
    {
        // Given: ASP.NET Core is selected in Overview.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "ASP.NET Core").Click();

        // When
        component.Find("[data-testid='technology-dependencies-tab']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Contains(
            "ASP.NET Core",
            component.Find("[data-testid='technology-dependencies-selected']").TextContent,
            StringComparison.Ordinal));
        Assert.Equal(Id(Shared, "ASP.NET Core"), component.Find("[data-testid='technology-dependencies-focus'] select").GetAttribute("value"));
    }

    [Fact]
    public async Task From_Clusters_back_to_Overview()
    {
        // Given: the reader picked Playwright in Clusters.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("SQLite", "library", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "clusters");
        Pill(component, Id(Shared, "Playwright")).Click();

        // When
        component.Find("[data-testid='technology-overview-tab']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Equal("Playwright", OverviewInspectorTitle(component)));
    }

    // ---- Used by counts the direct users ----

    [Fact]
    public async Task A_technology_three_others_sit_on()
    {
        // Given: Razor Components, Blazor Server and ASP.NET Core are the only
        // technologies whose depends-on names C# Language; ASP.NET Core also sits
        // under Razor Components, so a transitive count would read more.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, "C# Language")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "C# Language"), Id(Shared, "ASP.NET Core")]),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "C# Language"), Id(Shared, "Razor Components")]),
            Chapter("bUnit", "package", dependsOn: [Id(Shared, "Blazor Server")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "C# Language").Click();

        // Then
        Assert.Equal("C# Language", OverviewInspectorTitle(component));
        Assert.Equal("3", Facts(component)["Used by"]);
    }

    [Fact]
    public async Task A_leaf()
    {
        // Given: no technology's depends-on names Playwright.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Playwright").Click();

        // Then
        Assert.Equal("0", Facts(component)["Used by"]);
        Assert.Contains("Nothing depends on it", component.Find("[data-testid='technology-overview-panel'] [data-testid='technology-inspector-used-by']").TextContent, StringComparison.Ordinal);
    }

    // ---- Breaks if it changes counts the users transitively ----

    [Fact]
    public async Task A_user_reached_two_ways()
    {
        // Given: Blazor Server depends on Razor Components and on ASP.NET Core, and
        // Razor Components on ASP.NET Core; nothing else depends on any of them.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter("ASP.NET Core", "framework"),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core")]),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "Razor Components"), Id(Shared, "ASP.NET Core")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "ASP.NET Core").Click();

        // Then
        Assert.Equal("2", Facts(component)["Breaks if it changes"]);
    }

    // ---- Rests on counts the depends-on transitively ----

    [Fact]
    public async Task A_framework_three_deep()
    {
        // Given
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core"), Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Razor Components").Click();

        // Then
        Assert.Equal("3", Facts(component)["Rests on"]);
    }

    [Fact]
    public async Task A_foundation()
    {
        // Given: .NET Runtime declares no depends-on; another technology does.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, ".NET Runtime").Click();

        // Then
        Assert.Equal("0", Facts(component)["Rests on"]);
        Assert.Contains("Nothing — a foundation", component.Find("[data-testid='technology-overview-panel'] [data-testid='technology-inspector-sits-on']").TextContent, StringComparison.Ordinal);
    }

    // ---- Depth is the longest chain to a foundation ----

    [Fact]
    public async Task The_longest_of_two_paths()
    {
        // Given: ASP.NET Core depends on .NET Runtime directly and through C# Language.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "ASP.NET Core").Click();

        // Then
        Assert.Equal("2", Facts(component)["Depth"]);
    }

    // ---- Complexity is rests on plus depth, banded ----

    [Fact]
    public async Task Low()
    {
        // Given: ASP.NET Core rests on 2 technologies at a depth of 2.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "ASP.NET Core").Click();

        // Then
        Assert.Equal("4 · Low", Facts(component)["Complexity"]);
    }

    [Fact]
    public async Task Medium_at_the_lower_edge()
    {
        // Given: Razor Components rests on 3 technologies at a depth of 3.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Razor Components").Click();

        // Then
        Assert.Equal("6 · Medium", Facts(component)["Complexity"]);
    }

    [Fact]
    public async Task High_at_the_lower_edge()
    {
        // Given: Workbench rests on 6 technologies — a chain four deep and two
        // foundations beside it — at a depth of 4.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter("Base", "runtime"),
            Chapter("Tier one", "framework", dependsOn: [Id(Shared, "Base")]),
            Chapter("Tier two", "framework", dependsOn: [Id(Shared, "Tier one")]),
            Chapter("Tier three", "framework", dependsOn: [Id(Shared, "Tier two")]),
            Chapter("Fonts", "format"),
            Chapter("Icons", "format"),
            Chapter("Workbench", "tool", dependsOn: [Id(Shared, "Tier three"), Id(Shared, "Fonts"), Id(Shared, "Icons")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Workbench").Click();

        // Then
        Assert.Equal("6", Facts(component)["Rests on"]);
        Assert.Equal("4", Facts(component)["Depth"]);
        Assert.Equal("10 · High", Facts(component)["Complexity"]);
    }

    // ---- Colour follows the type family ----

    [Fact]
    public async Task Two_types_of_one_family()
    {
        // Given: a technology of type tool and one of type plugin.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Analyzers", "plugin", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "clusters");

        // Then
        Assert.Contains("tech-family--library-tool-plugin", ClustersMark(component, Id(Shared, "Playwright")).ClassList);
        Assert.Contains("tech-family--library-tool-plugin", ClustersMark(component, Id(Shared, "Analyzers")).ClassList);
    }

    [Fact]
    public async Task Two_families()
    {
        // Given: a technology of type skill and one of type agent.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Review skill", "skill", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Coding agent", "agent", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "clusters");

        // Then
        var skill = FamilyMark(ClustersMark(component, Id(Shared, "Review skill")));
        var agent = FamilyMark(ClustersMark(component, Id(Shared, "Coding agent")));
        Assert.NotEqual(skill, agent);
    }

    // ---- A technology not yet adopted is drawn hollow ----

    [Fact]
    public async Task A_candidate_beside_an_adopted_choice()
    {
        // Given
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime", status: "adopted"),
            Chapter("Background Workers", "framework", status: "candidate", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "clusters");

        // Then
        Assert.Contains("tech-clusters__dot--hollow", ClustersMark(component, Id(Shared, "Background Workers")).ClassList);
        Assert.DoesNotContain("tech-clusters__dot--hollow", ClustersMark(component, Id(Shared, ".NET Runtime")).ClassList);
    }

    // ---- A lens shows only what the chapter and the graph record ----

    [Fact]
    public async Task A_package_with_a_version()
    {
        // Given: a package chapter declares version: "2.2.0".
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("ModelContextProtocol", "package", version: "2.2.0", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "ModelContextProtocol").Click();

        // When
        component.Find("[data-testid='technology-inspector-open-lens']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Equal("2.2.0", LensRow(component, "package", "version")!.QuerySelector("dd")!.TextContent.Trim()));
    }

    [Fact]
    public async Task A_package_with_no_version()
    {
        // Given: a package chapter declares no version, but alternatives, so its lens is drawn.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("ModelContextProtocol", "package", alternatives: ["Raw JSON-RPC"], dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "ModelContextProtocol").Click();

        // When
        component.Find("[data-testid='technology-inspector-open-lens']").Click();

        // Then
        component.WaitForAssertion(() => Assert.NotNull(LensRow(component, "package", "alternatives")));
        Assert.Null(LensRow(component, "package", "version"));
        Assert.DoesNotContain("Version", LensCard(component, "package").QuerySelector("[data-testid='technology-lens']")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alternatives()
    {
        // Given: the GitHub CLI chapter declares alternatives: ["Octokit.NET", "raw REST calls"].
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("GitHub CLI", "tool", alternatives: ["Octokit.NET", "raw REST calls"], dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "GitHub CLI").Click();

        // When
        component.Find("[data-testid='technology-inspector-open-lens']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Equal(
            "Octokit.NET, raw REST calls",
            LensRow(component, "tool", "alternatives")!.QuerySelector("dd")!.TextContent.Trim()));
    }

    // ---- Status is changed from the inspector ----

    /// <summary>requirements.md#requirement-status-is-changed-from-the-inspector.
    /// The status the reader picks lands in the chapter as <c>rating</c>, the field
    /// devbook contract 38 gives <c>tech/</c> (DevbookMarkdownRatingWriter).</summary>
    [Fact]
    public async Task Adopting_a_trial()
    {
        // Given: Azure Cosmos DB is trial in cloud.md.
        await using var harness = CreateHarness(
            Layer(Shared, "Shared", Chapter(".NET Runtime", "runtime")),
            Layer(Cloud, "Cloud",
                Chapter("Azure Cosmos DB", "service", status: "trial", dependsOn: [Id(Shared, ".NET Runtime")]),
                Chapter("Azure Functions", "service", dependsOn: [Id(Cloud, "Azure Cosmos DB")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "Azure Cosmos DB").Click();
        await OpenViewAsync(component, "clusters");
        Assert.Contains("tech-clusters__dot--hollow", ClustersMark(component, Id(Cloud, "Azure Cosmos DB")).ClassList);

        // When
        component.Find("[data-testid='technology-clusters-side'] [data-testid='technology-inspector-state-select'] select").Change("adopted");

        // Then
        component.WaitForAssertion(
            () =>
            {
                var cloud = File.ReadAllText(Path.Combine(harness.TechFolder, Cloud));
                var cosmos = cloud[cloud.IndexOf("## Azure Cosmos DB", StringComparison.Ordinal)..cloud.IndexOf("## Azure Functions", StringComparison.Ordinal)];
                Assert.Contains("rating: adopted", cosmos, StringComparison.Ordinal);
            },
            TimeSpan.FromSeconds(5));
        component.WaitForAssertion(() => Assert.DoesNotContain("tech-clusters__dot--hollow", ClustersMark(component, Id(Cloud, "Azure Cosmos DB")).ClassList));
    }

    [Fact]
    public async Task A_status_that_landed_says_so_when_the_area_cannot_be_read_again()
    {
        await using var harness = CreateHarness(TrialLayer());
        var folders = UnreadableDevbookFolderSource.Install(harness.Context);
        var component = await harness.RenderOverviewAsync();
        Row(component, "Azure Cosmos DB").Click();

        folders.MakeContentUnreadable("backlog");
        await component.Find(OverviewStatusSelect).ChangeAsync(new() { Value = "adopted" });

        Assert.Contains("rating: adopted", await File.ReadAllTextAsync(Path.Combine(harness.TechFolder, Shared), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(
            "The status was saved, but the technology area could not be read again. The devbook folder moved while it was being read.",
            component.Find(OverviewStatusError).TextContent.Trim());
        Assert.NotNull(Row(component, "Azure Cosmos DB"));
    }

    [Fact]
    public async Task A_status_that_could_not_be_written_says_why_and_not_that_it_was_saved()
    {
        await using var harness = CreateHarness(TrialLayer());
        var component = await harness.RenderOverviewAsync();
        Row(component, "Azure Cosmos DB").Click();

        File.Delete(Path.Combine(harness.TechFolder, Shared));
        await component.Find(OverviewStatusSelect).ChangeAsync(new() { Value = "adopted" });

        var message = component.Find(OverviewStatusError).TextContent;
        Assert.Contains(Shared, message, StringComparison.Ordinal);
        Assert.DoesNotContain("was saved", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_that_fails_after_another_repository_opened_says_nothing_there()
    {
        await using var harness = CreateHarness(TrialLayer());
        var folders = UnreadableDevbookFolderSource.Install(harness.Context);
        var component = await harness.RenderOverviewAsync();
        Row(component, "Azure Cosmos DB").Click();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        folders.MakeContentUnreadable("backlog", release.Task);

        var picking = component.Find(OverviewStatusSelect).ChangeAsync(new() { Value = "adopted" });
        component.Render(parameters => parameters.Add(panel => panel.RepositoryAlias, "fork"));
        component.WaitForAssertion(() => Assert.Equal(".NET Runtime", OverviewInspectorTitle(component)));
        release.SetResult();
        await picking;

        Assert.Empty(component.FindAll(OverviewStatusError));
        Assert.NotNull(Row(component, "Azure Cosmos DB"));
    }

    private const string OverviewStatusSelect = "[data-testid='technology-overview-panel'] [data-testid='technology-inspector-state-select'] select";
    private const string OverviewStatusError = "[data-testid='technology-overview-panel'] [data-testid='technology-inspector-state-error']";

    private static (string File, string Text) TrialLayer() => Layer(Shared, "Shared",
        Chapter(".NET Runtime", "runtime"),
        Chapter("Azure Cosmos DB", "service", status: "trial", dependsOn: [Id(Shared, ".NET Runtime")]));

    [Fact]
    public async Task A_source_that_cannot_be_written()
    {
        // Given: the pane reads a branch snapshot.
        await using var harness = CreateHarness(true, Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Azure Cosmos DB", "service", status: "trial", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Azure Cosmos DB").Click();

        // Then
        var inspector = component.Find("[data-testid='technology-overview-panel'] [data-testid='technology-inspector']");
        Assert.Contains("trial", inspector.QuerySelector("[data-testid='technology-inspector-state-badge']")!.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Null(inspector.QuerySelector("[data-testid='technology-inspector-state-select']"));
    }

    // ---- Every pointer view has a list companion ----

    /// <summary>The companion's rows are native buttons with their own tab stop,
    /// so the keyboard reaches each one and Enter on it is its click: the browser
    /// turns that Enter into the click event, which bUnit cannot raise from a key
    /// press, so the test asserts the row is such a button and then raises the
    /// click the key produces.</summary>
    [Fact]
    public async Task Selecting_from_the_companion()
    {
        // Given: the reader opens Complexity.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, "C# Language")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "complexity");
        Assert.Equal("false", ComplexityPoint(component, usedBy: 1, restsOn: 0).GetAttribute("aria-pressed"));

        // When: the reader picks .NET Runtime from its list with the keyboard.
        var row = ComplexityRow(component, ".NET Runtime");
        Assert.Equal("BUTTON", row.TagName);
        Assert.Null(row.GetAttribute("tabindex"));
        Assert.Null(row.GetAttribute("disabled"));
        row.Click();

        // Then
        Assert.Equal("true", ComplexityPoint(component, usedBy: 1, restsOn: 0).GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Selecting_from_the_picture()
    {
        // Given: the reader opens Clusters.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("SQLite", "library", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "clusters");
        Assert.Equal("false", ClustersRow(component, Id(Shared, "SQLite")).GetAttribute("aria-pressed"));

        // When
        Pill(component, Id(Shared, "SQLite")).Click();

        // Then
        Assert.Equal("true", ClustersRow(component, Id(Shared, "SQLite")).GetAttribute("aria-pressed"));
    }

    // ---- A technology naming itself is not its own user ----

    [Fact]
    public async Task A_self_reference()
    {
        // Given: Playwright's depends-on names Playwright and .NET Runtime.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, "Playwright"), Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Playwright").Click();

        // Then
        Assert.Equal("0", Facts(component)["Used by"]);
        Assert.Equal("1", Facts(component)["Rests on"]);
    }

    // ---- The members of a cycle share one depth ----

    [Fact]
    public async Task Two_technologies_naming_each_other()
    {
        // Given
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "Blazor Server")]),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "Razor Components"), Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Razor Components").Click();
        var razor = Facts(component);
        Row(component, "Blazor Server").Click();
        var blazor = Facts(component);

        // Then
        Assert.Equal(("1", "2"), (razor["Depth"], razor["Rests on"]));
        Assert.Equal(("1", "2"), (blazor["Depth"], blazor["Rests on"]));
        Assert.Equal("Blazor Server", OverviewInspectorTitle(component));
    }

    // ---- A technology from another folder is measured, not counted ----

    [Fact]
    public async Task A_depends_on_into_another_folder()
    {
        // Given: Blazor Server's depends-on names .NET Runtime and an arc42/ chapter.
        const string Outside = ".arc42/04-solution-strategy.md#technology-choices";
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Outside])));
        var component = await harness.RenderOverviewAsync();

        // When
        Row(component, "Blazor Server").Click();

        // Then: Rests on reads 2, and the Overview's counts leave the chapter out;
        // the scatter and Clusters are looked at in the test after this one.
        Assert.Equal("2", Facts(component)["Rests on"]);
        Assert.Equal("2", TileValue(component, "technologies"));
        Assert.Equal("2", TileValue(component, "types"));
        Assert.Equal(["all", "framework", "runtime"], component.FindAll("[data-testid='technology-type-chip']").Select(chip => chip.GetAttribute("data-type")).ToArray());
    }

    /// <summary>The rest of the scenario "A depends-on into another folder": the
    /// arc42 chapter Blazor Server names is neither a point on the scatter nor a
    /// dot on the Clusters map.</summary>
    [Fact]
    public async Task Neither_the_scatter_nor_Clusters_draws_a_chapter_from_another_folder()
    {
        // Given: Blazor Server's depends-on names .NET Runtime and an arc42/ chapter, and Blazor Server is selected.
        const string Outside = ".arc42/04-solution-strategy.md#technology-choices";
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Outside])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "Blazor Server").Click();

        // When: the reader opens Complexity, then Clusters on All layers.
        await OpenViewAsync(component, "complexity");
        var scatterRows = ComplexityRowNames(component).Order(StringComparer.Ordinal).ToArray();
        var scatterPoints = component.FindAll("[data-testid='technology-complexity-point']").Count;
        await OpenViewAsync(component, "clusters");
        component.Find("[data-testid='technology-clusters-crumb-all']").Click();

        // Then
        Assert.Equal([".NET Runtime", "Blazor Server"], scatterRows);
        Assert.Equal(2, scatterPoints);
        Assert.Equal(2, component.FindAll("[data-testid='technology-clusters-dot']").Count);
        Assert.Empty(component.FindAll($"[data-testid='technology-clusters-dot'][data-id='{Outside}']"));
    }

    // ---- The Complexity quadrants split at 3.5 and 4.5 ----

    [Fact]
    public async Task Each_side_of_each_split()
    {
        // Given: .NET Runtime is used by 4 and rests on 0; Blazor Server is used by 4 and rests on 5.
        await using var harness = CreateHarness(Layer(Shared, "Shared", QuadrantStack(withHubUsers: true)));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        var rows = ComplexityTable(component);
        Assert.Equal(["4", "0", "Foundations"], rows[".NET Runtime"]);
        Assert.Equal(["4", "5", "Hubs"], rows["Blazor Server"]);
    }

    [Fact]
    public async Task Each_side_of_the_rests_on_split_below_the_used_by_split()
    {
        // Given: Razor Components is used by 3 and rests on 5; Playwright is used by 3 and rests on 4.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Rung one", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Rung two", "framework", dependsOn: [Id(Shared, "Rung one")]),
            Chapter("Rung three", "framework", dependsOn: [Id(Shared, "Rung two")]),
            Chapter("Rung four", "framework", dependsOn: [Id(Shared, "Rung three")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "Rung four")]),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, "Rung three")]),
            Chapter("Razor user one", "tool", dependsOn: [Id(Shared, "Razor Components")]),
            Chapter("Razor user two", "tool", dependsOn: [Id(Shared, "Razor Components")]),
            Chapter("Razor user three", "tool", dependsOn: [Id(Shared, "Razor Components")]),
            Chapter("Playwright user one", "tool", dependsOn: [Id(Shared, "Playwright")]),
            Chapter("Playwright user two", "tool", dependsOn: [Id(Shared, "Playwright")]),
            Chapter("Playwright user three", "tool", dependsOn: [Id(Shared, "Playwright")])));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        var rows = ComplexityTable(component);
        Assert.Equal(["3", "5", "Deep leaves"], rows["Razor Components"]);
        Assert.Equal(["3", "4", "Leaves"], rows["Playwright"]);
    }

    [Fact]
    public async Task The_quadrant_lines()
    {
        // Given: every quadrant holds a technology.
        await using var harness = CreateHarness(Layer(Shared, "Shared", QuadrantStack(withHubUsers: true)));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        Assert.Equal("Load-bearing. Upgrade on purpose, never in passing.", QuadrantMeaning(component, "foundations"));
        Assert.Equal("Cheap to change or replace.", QuadrantMeaning(component, "leaves"));
    }

    [Fact]
    public async Task An_empty_quadrant()
    {
        // Given: no technology is used by 4 or more and rests on 5 or more.
        await using var harness = CreateHarness(Layer(Shared, "Shared", QuadrantStack(withHubUsers: false)));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        Assert.EndsWith("None today.", QuadrantMeaning(component, "hubs"), StringComparison.Ordinal);
    }

    // ---- The used-by axis is square-root scaled ----

    [Fact]
    public async Task Half_way_across()
    {
        // Given: the most-used technology is used by 4; C# Language is used by 1.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Polly", "package", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Roslyn", "tool", dependsOn: [Id(Shared, "C# Language"), Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        Assert.Contains("--x: 50%", ComplexityPoint(component, usedBy: 1, restsOn: 1).GetAttribute("style"), StringComparison.Ordinal);
    }

    // ---- Technologies at one place are one point ----

    [Fact]
    public async Task Pressing_a_merged_point_twice()
    {
        // Given: Playwright and SQLite, in reading order, each used by 0 and resting on 1.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("Playwright", "tool", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("SQLite", "library", dependsOn: [Id(Shared, ".NET Runtime")])));
        var component = await harness.RenderOverviewAsync();

        // When: the reader opens Complexity.
        await OpenViewAsync(component, "complexity");

        // Then
        Assert.Equal("Playwright · SQLite", ComplexityPoint(component, usedBy: 0, restsOn: 1).QuerySelector(".tech-complexity__label")!.TextContent);

        // When: it is pressed.
        ComplexityPoint(component, usedBy: 0, restsOn: 1).Click();

        // Then
        Assert.Equal("true", ComplexityRow(component, "Playwright").GetAttribute("aria-pressed"));

        // When: it is pressed again.
        ComplexityPoint(component, usedBy: 0, restsOn: 1).Click();

        // Then
        Assert.Equal("true", ComplexityRow(component, "SQLite").GetAttribute("aria-pressed"));
        Assert.Equal("false", ComplexityRow(component, "Playwright").GetAttribute("aria-pressed"));
    }

    // ---- Dependencies shows a technology at its nearest hop ----

    [Fact]
    public async Task Reached_at_one_and_two_hops()
    {
        // Given: ASP.NET Core depends on .NET Runtime directly and through C# Language.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "dependencies");

        // When
        component.Find("[data-testid='technology-dependencies-focus'] select").Change(Id(Shared, "ASP.NET Core"));

        // Then
        var runtime = Assert.Single(component.FindAll($"[data-testid='technology-dependencies-card'][data-id='{Id(Shared, ".NET Runtime")}']"));
        var column = runtime.Closest("[data-testid='technology-dependencies-column']")!;
        Assert.Equal("SITS ON · 1 HOP", ColumnHead(column));
        Assert.Contains("also 2 hops", runtime.QuerySelector(".tech-deps__card-detail")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Via()
    {
        // Given: Razor Components depends only on ASP.NET Core, and ASP.NET Core on .NET Runtime.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "dependencies");

        // When
        component.Find("[data-testid='technology-dependencies-focus'] select").Change(Id(Shared, "Razor Components"));

        // Then
        var runtime = component.Find($"[data-testid='technology-dependencies-card'][data-id='{Id(Shared, ".NET Runtime")}']");
        Assert.Equal("SITS ON · 2 HOPS", ColumnHead(runtime.Closest("[data-testid='technology-dependencies-column']")!));
        Assert.Contains("via ASP.NET Core", runtime.QuerySelector(".tech-deps__card-detail")!.TextContent, StringComparison.Ordinal);
    }

    // ---- Dependencies groups by hop or by layer ----

    [Fact]
    public async Task Grouping_by_layer()
    {
        // Given: the reader selects ASP.NET Core in Dependencies.
        await using var harness = CreateHarness(
            Layer(Shared, "Shared",
                Chapter(".NET Runtime", "runtime"),
                Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
                Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])),
            Layer(Cloud, "Cloud",
                Chapter("Minimal APIs", "framework", dependsOn: [Id(Shared, "ASP.NET Core")]),
                Chapter("Container Apps", "service", dependsOn: [Id(Cloud, "Minimal APIs")])));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "dependencies");
        component.Find("[data-testid='technology-dependencies-focus'] select").Change(Id(Shared, "ASP.NET Core"));

        // When
        component.Find("[data-testid='technology-dependencies-group-option'][data-group='layer']").Click();

        // Then
        var columns = component.FindAll("[data-testid='technology-dependencies-column']");
        Assert.Equal(["SITS ON · SHARED", "USED BY · CLOUD"], columns.Select(ColumnHead).ToArray());
        var details = component.FindAll("[data-testid='technology-dependencies-card'] .tech-deps__card-detail").Select(detail => detail.TextContent).ToArray();
        Assert.Equal(4, details.Length);
        Assert.All(details, detail => Assert.Matches(@"\d hops?", detail));
    }

    // ---- At most ten paths to a foundation ----

    [Fact]
    public async Task More_paths_than_the_list_holds()
    {
        // Given: sixteen paths lead down from Blazor Server to a foundation — four
        // rungs, each with two ways down to the next.
        var chapters = new List<string>();
        chapters.Add(Chapter(".NET Runtime", "runtime"));
        for (var rung = 4; rung >= 1; rung--)
        {
            string[] below = rung == 4
                ? [Id(Shared, ".NET Runtime")]
                : [Id(Shared, $"Left {rung + 1}"), Id(Shared, $"Right {rung + 1}")];
            chapters.Add(Chapter($"Left {rung}", "framework", dependsOn: below));
            chapters.Add(Chapter($"Right {rung}", "framework", dependsOn: below));
        }

        chapters.Add(Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "Left 1"), Id(Shared, "Right 1")]));
        await using var harness = CreateHarness(Layer(Shared, "Shared", [.. chapters]));
        var component = await harness.RenderOverviewAsync();
        await OpenViewAsync(component, "dependencies");

        // When
        component.Find("[data-testid='technology-dependencies-focus'] select").Change(Id(Shared, "Blazor Server"));

        // Then
        Assert.Equal(10, component.FindAll("[data-testid='technology-dependencies-path']").Count);
        Assert.Contains("more lead down from Blazor Server", component.Find("[data-testid='technology-dependencies-more-paths']").TextContent, StringComparison.Ordinal);
        Assert.StartsWith("Blazor Server →", Normalize(component.Find("[data-testid='technology-dependencies-longest']").TextContent), StringComparison.Ordinal);
    }

    // ---- The Clusters trail keeps the last six ----

    [Fact]
    public async Task A_seventh_step()
    {
        // Given: the reader has followed six technologies in Clusters, from Step 1 down to Step 6.
        await using var harness = CreateHarness(Layer(Shared, "Shared", [.. StepChain(8)]));
        var component = await harness.RenderOverviewAsync();
        Row(component, "Step 1").Click();
        await OpenViewAsync(component, "clusters");
        for (var step = 2; step <= 6; step++)
        {
            ClustersRelated(component, "sits-on", $"Step {step}").Click();
        }

        Assert.Equal(["Step 1", "Step 2", "Step 3", "Step 4", "Step 5", "Step 6"], TrailNames(component));

        // When
        ClustersRelated(component, "sits-on", "Step 7").Click();

        // Then
        Assert.Equal(["Step 2", "Step 3", "Step 4", "Step 5", "Step 6", "Step 7"], TrailNames(component));
    }

    [Fact]
    public async Task Back()
    {
        // Given: the trail ends with Razor Components followed by ASP.NET Core.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core")]),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "Razor Components")])));
        var component = await harness.RenderOverviewAsync();
        Row(component, "Blazor Server").Click();
        await OpenViewAsync(component, "clusters");
        ClustersRelated(component, "sits-on", "Razor Components").Click();
        ClustersRelated(component, "sits-on", "ASP.NET Core").Click();
        Assert.Equal(["Blazor Server", "Razor Components", "ASP.NET Core"], TrailNames(component));

        // When
        component.Find("[data-testid='technology-clusters-back']").Click();

        // Then
        Assert.Equal("Razor Components", component.Find("[data-testid='technology-clusters-crumb-technology']").TextContent.Trim());
        Assert.Equal(["Blazor Server", "Razor Components"], TrailNames(component));
    }

    // ---- Type lenses shows one card per type in use ----

    [Fact]
    public async Task The_most_used_technology_of_a_type()
    {
        // Given: no framework is selected — .NET Runtime, the most used, is — and
        // ASP.NET Core is the framework the most others use.
        await using var harness = CreateHarness(Layer(Shared, "Shared", TypeLensStack()));
        var component = await harness.RenderOverviewAsync();
        Assert.Equal(".NET Runtime", OverviewInspectorTitle(component));

        // When
        component.Find("[data-testid='technology-type-lenses-tab']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Equal("ASP.NET Core", LensCardName(component, "framework")));
    }

    [Fact]
    public async Task The_selected_technology_s_own_card()
    {
        // Given: Razor Components, a framework, is selected.
        await using var harness = CreateHarness(Layer(Shared, "Shared", TypeLensStack()));
        var component = await harness.RenderOverviewAsync();
        Row(component, "Razor Components").Click();

        // When
        component.Find("[data-testid='technology-type-lenses-tab']").Click();

        // Then
        component.WaitForAssertion(() => Assert.Equal("Razor Components", LensCardName(component, "framework")));
    }

    // ---- The measures need no devbook database ----

    [Fact]
    public async Task No_database_yet()
    {
        // Given: a repository whose devbook database has not been built — nothing
        // composes one, and the folder holds no _meta index.
        await using var harness = CreateHarness(Layer(Shared, "Shared",
            Chapter(".NET Runtime", "runtime"),
            Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime"), Id(Shared, "C# Language")])));
        Assert.False(Directory.Exists(Path.Combine(harness.TechFolder, "_meta")));
        var database = DevbookDatabaseLocation.ForDevbookFolder(harness.TechFolder);
        Assert.True(database is null || !File.Exists(database), $"A devbook database exists at {database}.");

        // When
        var component = await harness.RenderOverviewAsync();

        // Then: Used by, Rests on and Depth.
        Assert.Equal(["2", "0", "0"], Measures(component, ".NET Runtime"));
        Assert.Equal(["1", "1", "1"], Measures(component, "C# Language"));
        Assert.Equal(["0", "2", "2"], Measures(component, "ASP.NET Core"));
    }

    // ---- The most complex and the widest stand beside the scatter ----

    [Fact]
    public async Task A_stack_of_twenty()
    {
        // Given: a stack of twenty technologies.
        await using var harness = CreateHarness(Layer(Shared, "Shared", [.. StepChain(20)]));
        var component = await harness.RenderOverviewAsync();

        // When
        await OpenViewAsync(component, "complexity");

        // Then
        Assert.Equal(6, component.FindAll("[data-testid='technology-complexity-most-complex'] .tech-complexity__hotspot-name").Count);
        Assert.Equal(5, component.FindAll("[data-testid='technology-complexity-blast-radius'] .tech-complexity__hotspot-name").Count);
    }

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            root.Dispose();
        }
    }

    // ---- Fixtures ----

    /// <summary>.NET Runtime under four users, one of them Blazor Server at the top
    /// of a chain five deep; with its users, Blazor Server is a hub and its users
    /// deep leaves, and the rest leaves.</summary>
    private static string[] QuadrantStack(bool withHubUsers)
    {
        var chapters = new List<string>
        {
            Chapter(".NET Runtime", "runtime"),
            Chapter("Rung one", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Rung two", "framework", dependsOn: [Id(Shared, "Rung one")]),
            Chapter("Rung three", "framework", dependsOn: [Id(Shared, "Rung two")]),
            Chapter("Rung four", "framework", dependsOn: [Id(Shared, "Rung three")]),
            Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "Rung four")]),
            Chapter("Polly", "package", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("SQLite", "library", dependsOn: [Id(Shared, ".NET Runtime")]),
            Chapter("Serilog", "library", dependsOn: [Id(Shared, ".NET Runtime")]),
        };

        if (withHubUsers)
        {
            for (var user = 1; user <= 4; user++)
            {
                chapters.Add(Chapter($"Blazor user {user}", "tool", dependsOn: [Id(Shared, "Blazor Server")]));
            }
        }

        return [.. chapters];
    }

    /// <summary>.NET Runtime most used; ASP.NET Core the framework most others use;
    /// Razor Components a framework one other uses.</summary>
    private static string[] TypeLensStack() =>
    [
        Chapter(".NET Runtime", "runtime"),
        Chapter("C# Language", "language", dependsOn: [Id(Shared, ".NET Runtime")]),
        Chapter("ASP.NET Core", "framework", dependsOn: [Id(Shared, ".NET Runtime")]),
        Chapter("Razor Components", "framework", dependsOn: [Id(Shared, "ASP.NET Core"), Id(Shared, ".NET Runtime")]),
        Chapter("Blazor Server", "framework", dependsOn: [Id(Shared, "ASP.NET Core"), Id(Shared, "Razor Components"), Id(Shared, ".NET Runtime")]),
    ];

    /// <summary>Step 1 on Step 2 on … on Step <paramref name="count"/>.</summary>
    private static IEnumerable<string> StepChain(int count) =>
        Enumerable.Range(1, count).Select(step => Chapter(
            $"Step {step}",
            "framework",
            dependsOn: step == count ? null : [Id(Shared, $"Step {step + 1}")]));

    internal static string Id(string file, string name) => $".tech/{file}#{Slug(name)}";

    /// <summary>The heading's anchor as the repository writes it: lower case,
    /// punctuation dropped, whitespace a hyphen.</summary>
    private static string Slug(string heading)
    {
        var slug = new StringBuilder();
        foreach (var character in heading.ToLowerInvariant())
        {
            if (char.IsWhiteSpace(character)) slug.Append('-');
            else if (char.IsLetterOrDigit(character) || character is '-' or '_') slug.Append(character);
        }

        return slug.ToString();
    }

    internal static string Chapter(
        string name,
        string type,
        string status = "adopted",
        string[]? dependsOn = null,
        string? version = null,
        string[]? alternatives = null)
    {
        var meta = new StringBuilder();
        meta.Append("status: ").Append(status).Append('\n');
        meta.Append("type: ").Append(type).Append('\n');
        if (version is not null) meta.Append("version: \"").Append(version).Append("\"\n");
        if (dependsOn is { Length: > 0 }) meta.Append("depends-on: [").Append(string.Join(", ", dependsOn.Select(id => $"\"{id}\""))).Append("]\n");
        if (alternatives is { Length: > 0 }) meta.Append("alternatives: [").Append(string.Join(", ", alternatives.Select(name => $"\"{name}\""))).Append("]\n");
        return $"## {name}\n```meta\n{meta}```\n\nWhat {name} is.\n\n";
    }

    internal static (string File, string Text) Layer(string file, string title, params string[] chapters) =>
        (file, $"# {title}\n```meta\nstatus: adopted\ntype: layer\n```\n\n{title} choices.\n\n" + string.Concat(chapters));

    // ---- Reading the page ----

    private static async Task OpenViewAsync(IRenderedComponent<TechnologyDevbookPanel> component, string view)
    {
        var panel = view switch
        {
            "clusters" => "technology-clusters",
            "complexity" => "technology-complexity-table-table",
            "dependencies" => "technology-dependencies",
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, null),
        };

        component.Find($"[data-testid='technology-{view}-tab']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-testid='{panel}']")));
        await component.InvokeAsync(() => { });
    }

    internal static AngleSharp.Dom.IElement Row(IRenderedComponent<TechnologyDevbookPanel> component, string name) =>
        component.FindAll("[data-testid='technology-row']")
            .Single(row => row.QuerySelector(".tech-overview__name")!.TextContent.Trim() == name);

    internal static string OverviewInspectorTitle(IRenderedComponent<TechnologyDevbookPanel> component) =>
        component.Find("[data-testid='technology-overview-panel'] .tech-inspector__title").TextContent.Trim();

    private static Dictionary<string, string> Facts(IRenderedComponent<TechnologyDevbookPanel> component) =>
        component.FindAll("[data-testid='technology-overview-panel'] [data-testid='technology-inspector-facts'] div")
            .ToDictionary(fact => fact.QuerySelector("dt")!.TextContent, fact => fact.QuerySelector("dd")!.TextContent.Trim());

    /// <summary>A row's Used by, Rests on and Depth, as the Overview's table lists them.</summary>
    private static string[] Measures(IRenderedComponent<TechnologyDevbookPanel> component, string name)
    {
        var row = component.FindAll("[data-testid='technology-table-table'] tbody tr")
            .Single(row => row.QuerySelector(".tech-overview__name")!.TextContent.Trim() == name);
        return [.. row.QuerySelectorAll("td").Skip(3).Take(3).Select(cell => cell.TextContent.Trim())];
    }

    private static string TileValue(IRenderedComponent<TechnologyDevbookPanel> component, string tile) =>
        component.Find($"[data-testid='technology-summary-{tile}'] .metric-tile__value").TextContent.Trim();

    /// <summary>The inspector's parts in the order they are drawn, by what each is.</summary>
    internal static string[] SectionOrder(AngleSharp.Dom.IElement inspector) =>
    [
        .. inspector.QuerySelectorAll(
                "[data-testid='technology-inspector-status'], [data-testid='technology-inspector-sits-on'], [data-testid='technology-inspector-used-by'], [data-testid='technology-lens']")
            .Select(part => part.GetAttribute("data-testid") switch
            {
                "technology-inspector-status" => "status",
                "technology-inspector-sits-on" => "sits-on",
                "technology-inspector-used-by" => "used-by",
                _ => "lens",
            }),
    ];

    private static AngleSharp.Dom.IElement LensCard(IRenderedComponent<TechnologyDevbookPanel> component, string type) =>
        component.Find($"[data-testid='technology-lens-card'][data-type='{type}']");

    private static string LensCardName(IRenderedComponent<TechnologyDevbookPanel> component, string type) =>
        LensCard(component, type).QuerySelector("[data-testid='technology-lens-card-name']")!.TextContent.Trim();

    private static AngleSharp.Dom.IElement? LensRow(IRenderedComponent<TechnologyDevbookPanel> component, string type, string row) =>
        LensCard(component, type).QuerySelector($"[data-testid='technology-lens-row'][data-row='{row}']");

    /// <summary>The mark Clusters draws a technology with: its dot on All layers,
    /// or the dot inside its pill in an open layer.</summary>
    private static AngleSharp.Dom.IElement ClustersMark(IRenderedComponent<TechnologyDevbookPanel> component, string id) =>
        component.FindAll($"[data-testid='technology-clusters-dot'][data-id='{id}']").FirstOrDefault()
        ?? component.Find($"[data-testid='technology-clusters-pill'][data-id='{id}'] .tech-clusters__dot");

    private static string FamilyMark(AngleSharp.Dom.IElement mark) =>
        Assert.Single(mark.ClassList, name => name.StartsWith("tech-family--", StringComparison.Ordinal));

    private static AngleSharp.Dom.IElement Pill(IRenderedComponent<TechnologyDevbookPanel> component, string id) =>
        component.Find($"[data-testid='technology-clusters-pill'][data-id='{id}']");

    private static AngleSharp.Dom.IElement ClustersRow(IRenderedComponent<TechnologyDevbookPanel> component, string id) =>
        component.Find($"[data-testid='technology-clusters-technology-row'][data-id='{id}']");

    private static AngleSharp.Dom.IElement ClustersRelated(IRenderedComponent<TechnologyDevbookPanel> component, string list, string name) =>
        component.FindAll($"[data-testid='technology-clusters-side'] [data-testid='technology-inspector-{list}'] [data-testid='technology-inspector-related']")
            .Single(button => button.TextContent.Trim().StartsWith(name, StringComparison.Ordinal));

    private static string[] TrailNames(IRenderedComponent<TechnologyDevbookPanel> component) =>
        [.. component.FindAll("[data-testid='technology-clusters-trail-step']").Select(step => step.TextContent.Trim())];

    private static AngleSharp.Dom.IElement ComplexityPoint(IRenderedComponent<TechnologyDevbookPanel> component, int usedBy, int restsOn) =>
        component.Find($"[data-testid='technology-complexity-point'][data-used-by='{usedBy}'][data-rests-on='{restsOn}']");

    private static AngleSharp.Dom.IElement ComplexityRow(IRenderedComponent<TechnologyDevbookPanel> component, string name) =>
        component.FindAll("[data-testid='technology-complexity-row']")
            .Single(row => row.QuerySelector(".tech-overview__name")!.TextContent.Trim() == name);

    private static string[] ComplexityRowNames(IRenderedComponent<TechnologyDevbookPanel> component) =>
        [.. component.FindAll("[data-testid='technology-complexity-row'] .tech-overview__name").Select(name => name.TextContent.Trim())];

    /// <summary>Each Complexity table row's used by, rests on and quadrant, by name.</summary>
    private static Dictionary<string, string[]> ComplexityTable(IRenderedComponent<TechnologyDevbookPanel> component) =>
        component.FindAll("[data-testid='technology-complexity-table-table'] tbody tr").ToDictionary(
            row => row.QuerySelector(".tech-overview__name")!.TextContent.Trim(),
            row => row.QuerySelectorAll("td").Skip(1).Select(cell => cell.TextContent.Trim()).ToArray());

    private static string QuadrantMeaning(IRenderedComponent<TechnologyDevbookPanel> component, string quadrant) =>
        component.Find($"[data-testid='technology-complexity-quadrant'][data-quadrant='{quadrant}'] .tech-complexity__quadrant-meaning").TextContent;

    private static string ColumnHead(AngleSharp.Dom.IElement column) =>
        Normalize(column.QuerySelector(".tech-deps__column-head > span:first-child")!.TextContent).ToUpperInvariant();

    private static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // ---- The harness ----

    private Harness CreateHarness(params (string File, string Text)[] layers) => CreateHarness(_roots, false, layers);

    private Harness CreateHarness(bool branch, params (string File, string Text)[] layers) => CreateHarness(_roots, branch, layers);

    /// <summary>The Technology panel over a temporary clone holding these layer files.</summary>
    /// <param name="roots">Where the temporary folder is kept until the test class disposes it.</param>
    /// <param name="branch">Whether the folder resolves as a branch snapshot, which is never written.</param>
    internal static Harness CreateHarness(List<TemporaryDirectory> roots, bool branch, params (string File, string Text)[] layers)
    {
        var temp = new TemporaryDirectory("backlog-technology-view-tests");
        roots.Add(temp);
        var repository = Path.Combine(temp.Path, "repo");
        var tech = Path.Combine(repository, ".tech");
        Directory.CreateDirectory(tech);

        File.WriteAllText(Path.Combine(tech, "technology-graph.md"), "# Technology graph\n```meta\nstatus: draft\n```\n\nRepository technology overview.\n");
        foreach (var (file, text) in layers)
        {
            File.WriteAllText(Path.Combine(tech, file), text);
        }

        var gitHubSettings = new GitHubSettingsStore(Path.Combine(temp.Path, "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog\nfork = someone/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(gitHubSettings.SetRepositories(repositories).Value);
        gitHubSettings.SetCloneDirectory("backlog", repository);
        gitHubSettings.SetCloneDirectory("fork", repository);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        IDevbookFolderSource folders = new DevbookFolderSource(gitHubSettings);
        if (branch) folders = new BranchSnapshotFolderSource(folders);

        context.Services.AddSingleton(folders);
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();

        return new Harness(context, tech);
    }

    /// <summary>The clone's folder, answered as the branch snapshot it would be read
    /// from on a device without one.</summary>
    // Differs from StubFolderSource: it wraps the real source over the clone, keeping its folders and paths, and restamps only the source as branch `main`.
    internal sealed class BranchSnapshotFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            inner.Resolve(key, repositoryAlias) with { Source = DevbookSourceKind.Branch, Branch = "main" };

        public void NotifyContentChanged() => inner.NotifyContentChanged();
    }

    internal sealed record Harness(BunitContext Context, string TechFolder) : IAsyncDisposable
    {
        /// <summary>Renders the panel and waits for the Overview's rows; the empty
        /// dispatch drains the pass that drew them before a test clicks.</summary>
        public async Task<IRenderedComponent<TechnologyDevbookPanel>> RenderOverviewAsync()
        {
            var component = Context.Render<TechnologyDevbookPanel>(parameters => parameters.Add(panel => panel.RepositoryAlias, "backlog"));
            component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='technology-row']")));
            await component.InvokeAsync(() => { });
            return component;
        }

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
