using AngleSharp.Dom;

using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's Behaviour page (<c>.devbook/domain/devbook/features.md#behaviour-view</c>),
/// reached the way a reader reaches it: the <c>behaviour-view</c> flag on, a context opened,
/// its Behaviour row picked. Off, the menu lists Features and Requirements as before; switched
/// while the pane is open, the menu is drawn again.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DomainViewBehaviourPageTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string Features = """
        # Features

        ```meta
        type: features
        status: draft
        ```

        ## Capture

        ```meta
        type: feature
        status: draft
        ```

        Write a task down in one line.

        ## Steps

        ```meta
        type: feature
        status: draft
        ```

        Break a task into steps.
        """;

    private const string Requirements = """
        # Requirements

        ```meta
        type: requirements
        status: draft
        ```

        ## Capture

        ```meta
        type: requirements
        status: draft
        related: [.devbook/domain/tasks/features.md#capture]
        ```

        ### Requirement: A captured task keeps its words

        ```meta
        type: requirement
        status: draft
        tests: [seam:dotnet:Tasks.CaptureSeamTests.Capturing_keeps_the_words]
        ```

        The system SHALL keep a captured task's words as written.

        #### Scenario: Capturing keeps the words

        - **Given** the capture box is open
        - **When** the person writes *Buy milk*
        - **Then** the task reads *Buy milk*

        ### Requirement: A captured task lands in the inbox

        ```meta
        type: requirement
        status: draft
        ```

        The system SHALL put a captured task in the inbox.
        """;

    private const string Scenarios = """
        # Scenarios

        ```meta
        type: scenarios
        status: draft
        ```

        ## Capture a task

        ```meta
        type: scenario
        status: draft
        related: [.domain/tasks/features.md#capture]
        ```

        A person writes a task down.

        ### Write it down

        - **Given** the capture box is open
        - **When** the person writes *Buy milk*
        - **Then** the inbox lists *Buy milk*
        """;

    [Fact]
    public async Task With_the_flag_on_the_Behaviour_row_opens_the_graph_on_the_Features_root()
    {
        await using var harness = CreateHarness(behaviourView: true);
        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Behaviour")), Patience);
        Assert.Null(MenuItem(component, "Features"));
        Assert.Null(MenuItem(component, "Requirements"));

        await ClickMenuItemAsync(component, "Behaviour");

        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='domain-behaviour-feature']").Count), Patience);
        Assert.Equal("behaviour", component.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal("features", component.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
        Assert.Equal(
            ["Features 2", "Requirements 2", "Journeys 0"],
            component.FindAll("[data-testid='domain-behaviour-roots'] button").Select(root => string.Join(' ', root.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Empty(component.FindAll("[data-testid='domain-view-modes']"));
        Assert.Empty(component.FindAll("[data-testid='domain-view-placeholder']"));
    }

    [Fact]
    public async Task With_the_flag_off_the_menu_lists_Features_and_Requirements_as_before()
    {
        await using var harness = CreateHarness(behaviourView: false);
        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Features")), Patience);
        Assert.NotNull(MenuItem(component, "Requirements"));
        Assert.Null(MenuItem(component, "Behaviour"));
    }

    [Fact]
    public async Task Switching_the_flag_on_while_the_pane_is_open_draws_the_menu_again()
    {
        await using var harness = CreateHarness(behaviourView: false);
        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Features")), Patience);

        await component.InvokeAsync(() => Assert.Null(harness.Features.SetEnabled(DevbookFeatures.BehaviourView, true)));

        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Behaviour")), Patience);
        Assert.Null(MenuItem(component, "Features"));
    }

    [Fact]
    public async Task A_followed_requirement_opens_the_Requirements_root_unfolded_to_it()
    {
        await using var harness = CreateHarness(behaviourView: true);
        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/@behaviour")
            .Add(v => v.Focus, new DevbookFocus("requirement-a-captured-task-keeps-its-words", 1) { File = "tasks/requirements.md" }));

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-behaviour-requirement-body']")), Patience);
        Assert.Equal("requirements", view.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
        Assert.Equal(
            "tasks/requirements.md#requirement-a-captured-task-keeps-its-words",
            view.Find("[data-testid='domain-behaviour-requirement-body']").ParentElement!.Closest("[data-testid='domain-behaviour-requirement']")!.GetAttribute("data-key"));
        Assert.Equal(["Capture"], view.FindAll("[data-testid='domain-behaviour-caption']").Select(caption => caption.TextContent.Trim().TrimStart('F').Trim()));
    }

    [Theory]
    [InlineData("tasks/requirements.md", "requirements")]
    [InlineData("tasks/features.md", "features")]
    public async Task A_followed_file_with_no_heading_opens_the_root_it_names(string file, string root)
    {
        await using var harness = CreateHarness(behaviourView: true);
        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/@behaviour")
            .Add(v => v.Focus, new DevbookFocus(string.Empty, 1) { File = file }));

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-behaviour']")), Patience);
        Assert.Equal(root, view.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
    }

    /// <summary>The Behaviour page draws no Proof fold, so a claim opened from the
    /// Quality tab reads its requirements file as written, as it does with the flag
    /// off; Unit view then leads back to the Behaviour page. Scenario "Opening a
    /// claim from Quality with the behaviour view on" of
    /// requirements.md#a-claims-proof-is-read-on-its-chapter.</summary>
    [Fact]
    public async Task Opening_a_claim_from_Quality_with_the_behaviour_view_on()
    {
        // Given
        await using var harness = CreateHarness(behaviourView: true);
        var component = harness.Render().OpenSection("quality");
        component.WaitForAssertion(() => Assert.Contains(
            component.FindAll("[data-testid='devbook-quality-claim']"),
            claim => claim.TextContent.Contains("A captured task lands in the inbox", StringComparison.Ordinal)), Patience);

        // When
        await component.InvokeAsync(() => component.FindAll("[data-testid='devbook-quality-claim']")
            .Single(claim => claim.TextContent.Contains("A captured task lands in the inbox", StringComparison.Ordinal))
            .QuerySelector("[data-testid='devbook-quality-claim-proof']")!.Click());

        // Then
        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='domain-view-modes']"));
            Assert.Single(component.FindAll("[data-testid='domain-view-written']"));
            var toggles = component.FindAll("[data-testid='devbook-proof-fold-toggle']");
            Assert.Equal(2, toggles.Count);
            Assert.Equal(
                ["false", "true"],
                toggles.Select(toggle => toggle.GetAttribute("aria-expanded")));
            Assert.EndsWith("tasks/requirements.md#requirement-a-captured-task-lands-in-the-inbox", toggles[1].GetAttribute("data-chapter"), StringComparison.Ordinal);
        }, Patience);

        // When
        await component.InvokeAsync(() => component.Find("[data-testid='domain-view-mode-units']").Click());

        // Then
        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='domain-behaviour']"));
            Assert.Empty(component.FindAll("[data-testid='domain-view-written']"));
        }, Patience);
    }

    [Fact]
    public async Task A_trace_that_cannot_be_read_keeps_the_journeys()
    {
        await using var harness = CreateHarness(behaviourView: true, withJourney: true, traceThrows: true);
        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/@behaviour"));

        view.WaitForAssertion(() => Assert.Contains(
            "Journeys 1",
            view.FindAll("[data-testid='domain-behaviour-roots'] button").Select(button => string.Join(' ', button.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))), Patience);
        Assert.Equal("none", view.Find("[data-testid='domain-behaviour']").GetAttribute("data-source"));
    }

    [Theory]
    [InlineData("evidence/release", "evidence/release holds no trace")]
    [InlineData("", "the evidence source is turned off")]
    public async Task Beside_a_committed_run_the_page_follows_the_repository_s_evidence_setting(string evidenceRef, string says)
    {
        await using var harness = CreateHarness(behaviourView: true, withJourney: true);
        var gitHub = harness.Context.Services.GetRequiredService<GitHubSettingsStore>();
        var run = Path.Combine(gitHub.Current.Find(harness.RepositoryAlias)!.CloneDirectory!, ".domain", "tasks", "scenarios", "capture-a-task");
        Directory.CreateDirectory(run);
        File.WriteAllText(Path.Combine(run, "run.json"), """
            { "version": 3, "signature": "abc12345", "ranAt": "2026-10-07T08:30:00Z",
              "parts": [ { "title": "Write it down", "anchor": "write-it-down", "outcome": "passed" } ], "shots": {} }
            """);
        Assert.IsType<Ok>(gitHub.SetEvidenceSource(harness.RepositoryAlias, evidenceRef, null).Value);

        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/@behaviour"));

        view.WaitForAssertion(() => Assert.EndsWith(
            says,
            view.Find("[data-testid='domain-behaviour-source']").TextContent.Trim(),
            StringComparison.Ordinal), Patience);
    }

    private static IElement? MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .SingleOrDefault(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    private static async Task ClickMenuItemAsync(IRenderedComponent<DevbookPane> component, string label)
    {
        var until = DateTime.UtcNow + Patience;
        while (true)
        {
            var pressed = await component.InvokeAsync(() =>
            {
                if (MenuItem(component, label) is not { } item) return false;
                item.Click();
                return true;
            });
            if (pressed) return;
            Assert.True(DateTime.UtcNow < until, $"The menu row {label} never came back.");
            await Task.Delay(25);
        }
    }

    private Harness CreateHarness(bool behaviourView, bool withJourney = false, bool traceThrows = false)
    {
        var temp = new TemporaryDirectory("backlog-domain-view-behaviour-page");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts and what joins them.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "context.md"), "# Tasks\n\n```meta\ntype: context\nstatus: draft\n```\n\nThe tasks context.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), "# Domain: Tasks\n\n```meta\ntype: domain\nstatus: draft\n```\n\nWhat the tasks context is.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "features.md"), Features);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "requirements.md"), Requirements);
        if (withJourney) File.WriteAllText(Path.Combine(root, ".domain", "tasks", "scenarios.md"), Scenarios);

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        Assert.Null(features.SetEnabled(DevbookFeatures.BehaviourView, behaviourView));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" })]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        if (withJourney)
        {
            context.Services.AddSingleton(sp => new DevbookScenarioStore(sp.GetRequiredService<IDevbookFolderSource>()));
        }

        if (traceThrows)
        {
            context.Services.AddSingleton(sp => new DevbookTraceStore(new UnreadableEvidence(sp.GetRequiredService<IDevbookFolderSource>())));
        }

        return new Harness(context, repository.Alias, features);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    /// <summary>A folder source whose evidence ref cannot be read: the trace read
    /// throws, as a moved or locked evidence snapshot does.</summary>
    // Differs from StubFolderSource: wraps the harness's real source and throws from PrepareEvidenceAsync.
    private sealed class UnreadableEvidence(IDevbookFolderSource inner) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
            throw new IOException("The evidence snapshot moved while it was being read.");
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias, IAppFeatureSettings Features) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias)).OpenSection("domain");

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
