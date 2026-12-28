using AngleSharp.Dom;

using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's Model page, reached the way a reader reaches it: a context
/// opened, its Model row picked. The page opens on
/// Diagram with a Diagram | Fields | Events bar and draws the file's classDiagram as
/// the aggregate's consistency-boundary band (local ADR 0090 §4); a split
/// <c>model.&lt;name&gt;.md</c> opens the same page, and a fence the reader cannot
/// arrange is drawn with mermaid.
/// </summary>
public sealed class DomainViewModelPageTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    /// <summary>The model page reads the folder off the renderer's thread, and under
    /// the whole solution's concurrent run one second was not always enough.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string Model = """
        # Model: Tasks

        ```meta
        type: model
        status: draft
        ```

        The structure.

        ## Model diagram

        ```mermaid
        classDiagram
            class Task {
                <<aggregate root>>
                +Id id
                +List~Id~ depends_on
                +List~String~ repo_ids
            }
            class SubItem {
                <<entity>>
            }
            Task "1" *-- "0..*" SubItem : contains
        ```

        ## Fields

        ### Links

        What does it point at?

        - `depends_on` — Tasks this one waits on. Rules: [a missing one still blocks](domain.invariants.md#invariant-a-dependency-naming-no-task-still-blocks).

        ## Relationship notes

        - `Task` is the only consistency boundary.
        """;

    private const string Invariants = """
        # Invariants

        ## Task

        ```meta
        type: invariants
        ```

        ### Readiness and dependencies

        #### Invariant: A dependency naming no task still blocks

        ```meta
        type: invariant
        ```

        A dependency whose task is gone still blocks.
        """;

    private const string Dependencies = """
        # Tasks

        ## Inbound dependents (known)

        | Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
        |---|---|---|---|---|
        | [Inbox](../inbox/domain.md#inbox-item) | OHS + Published Language (Inbox = supplier) | Publishes `ItemTriaged` | `.domain/inbox/domain.md#itemtriaged` | Relies on Tasks creating a draft task from a triaged item. |
        """;

    private const string Domain = """
        # Domain: Tasks

        ```meta
        status: draft
        ```

        What the tasks context is.

        ## Task

        ```meta
        type: aggregate
        status: draft
        ```

        **Task lifecycle**

        ```mermaid
        stateDiagram-v2
            state "In progress" as InProgress
            [*] --> Ready
            Ready --> InProgress : started (TaskProjected, not yet emitted)
        ```

        A refined, actionable item.

        ## Occurrence Spawning

        ```meta
        type: domain-service
        status: proposed
        ```

        Creates the next occurrence of a repeating task. Invocation semantics:
        called synchronously by the use case that completes the task.

        ## StatusChanged

        ```meta
        type: domain-event
        status: draft
        related: [.devbook/domain/tasks/domain.md#task]
        ```

        Published when a `Task` changes status.

        ### Payload

        - `task_id` - task identifier.

        ### Consumers

        - Monitoring & Dashboard.

        ## TaskProjected

        ```meta
        type: domain-event
        status: draft
        related: [.devbook/domain/tasks/domain.md#task]
        ```

        Published when work on a `Task` starts.
        """;

    private const string Repositories = """
        # Domain: Repository Management

        ```meta
        status: draft
        ```

        The repositories.

        ## Repository

        ```meta
        type: entity
        status: draft
        aliases: [repo_id, repo_ids]
        ```

        One registered repository.
        """;

    private const string Split = """
        # Model: Scheduling

        ```meta
        type: model
        status: draft
        ```

        The scheduling part.

        ## Schedule

        ```mermaid
        classDiagram
            class Schedule {
                <<value object>>
            }
        ```
        """;

    [Fact]
    public async Task The_Model_row_opens_on_Diagram_with_the_aggregate_in_its_band()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        // The menu draws after the view frame, and under the whole suite's load it lags.
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Tasks")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Model")), Patience);
        await ClickMenuItemAsync(component, "Model");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-model-band']")), Patience);
        Assert.Equal("model", component.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal(["Diagram", "Fields", "Events"], component.FindAll("[data-testid='domain-model-tabs'] [role='tab']").Select(tab => tab.TextContent.Trim()));
        Assert.Equal("true", component.Find("[data-testid='domain-model-tab-diagram']").GetAttribute("aria-selected"));
        Assert.Equal("SubItem", component.Find("[data-testid='domain-model-part']").GetAttribute("data-part"));
        Assert.Equal("Task model", component.Find("[data-testid='domain-model-title']").TextContent);

        // repo_ids names another context's entity by its alias; depends_on, with no
        // line and no stem, stays as written.
        Assert.Equal(
            ["depends_on", "Repository"],
            component.FindAll("[data-testid='domain-model-reference']").Select(r => r.GetAttribute("data-target")));
        Assert.Equal("Occurrence Spawning", component.Find("[data-testid='domain-model-service']").GetAttribute("data-name"));
        Assert.Empty(component.FindAll("[data-testid='domain-view-placeholder']"));
    }

    [Fact]
    public async Task Fields_and_Events_read_the_model_notes_and_the_contexts_domain_chapters()
    {
        await using var harness = CreateHarness();

        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/model.md"));

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-model-band']")), Patience);
        await view.InvokeAsync(() => view.Find("[data-testid='domain-model-tab-fields']").Click());

        // The model file's purpose groups, the invariant its bullet counts, and
        // what the root owns, read from the files as written.
        view.WaitForAssertion(() => Assert.Equal(["Links", "Other fields"], view.FindAll("[data-testid='domain-fields-group']").Select(c => c.GetAttribute("data-title"))), Patience);
        Assert.Equal("Task", view.Find("[data-testid='domain-model-title']").TextContent.Trim());
        Assert.Equal("1 rule", view.Find("[data-testid='domain-field'][data-name='depends_on'] [data-testid='domain-field-rules']").TextContent.Trim());
        Assert.Equal("SubItem", view.Find("[data-testid='domain-fields-owned-entities'] [data-testid='domain-fields-owned-part']").GetAttribute("data-name"));
        Assert.Contains("only consistency boundary", view.Find("[data-testid='domain-model-relationship-notes']").TextContent);
        var service = view.Find("[data-testid='domain-service-invocation']");
        Assert.Equal("Occurrence Spawning", service.GetAttribute("data-name"));
        Assert.Contains("Called synchronously", service.TextContent);

        await view.InvokeAsync(() => view.Find("[data-testid='domain-model-tab-events']").Click());

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-event']")), Patience);
        var statusChanged = view.Find("[data-testid='domain-event']");
        Assert.Equal("StatusChanged", statusChanged.GetAttribute("data-name"));
        Assert.Equal("documented", statusChanged.GetAttribute("data-delivery"));
        Assert.Contains("Task", statusChanged.QuerySelector("[data-testid='domain-event-raised-by']")!.TextContent);
        Assert.Contains("task_id", statusChanged.QuerySelector("[data-testid='domain-event-payload']")!.TextContent);
        Assert.Contains("Monitoring", statusChanged.QuerySelector("[data-testid='domain-event-consumers']")!.TextContent);

        var feed = view.Find("[data-testid='domain-events-feed']");
        Assert.Equal("Inbox", feed.GetAttribute("data-context"));
        Assert.Contains("ItemTriaged", feed.TextContent);
    }

    [Fact]
    public async Task A_split_model_file_opens_the_model_page_and_falls_back_to_mermaid_without_a_root()
    {
        await using var harness = CreateHarness();

        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "tasks/model.scheduling.md"));

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-model-diagram']")), Patience);
        Assert.Equal("model", view.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal("mermaid", view.Find("[data-testid='domain-model-diagram']").GetAttribute("data-rendered"));
        Assert.Single(view.FindAll("[data-testid='diagram-view']"));
    }

    /// <summary>requirements.md#requirement-fields-lists-each-class-when-no-root-is-drawn.</summary>
    [Fact]
    public async Task A_fence_with_no_aggregate_root()
    {
        // Given: a classDiagram naming no aggregate root that holds Device with two attributes.
        await using var harness = CreateHarness();
        var devices = Path.Combine(_temps[^1].Path, ".domain", "devices");
        Directory.CreateDirectory(devices);
        File.WriteAllText(Path.Combine(devices, "model.md"), """
            # Model: Devices

            ```meta
            type: model
            status: draft
            ```

            The devices.

            ## Model diagram

            ```mermaid
            classDiagram
                class Device {
                    +String name
                    +DateTime paired_at
                }
            ```
            """);
        var view = harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, "devices/model.md"));
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-model-tab-fields']")), Patience);

        // When
        await view.InvokeAsync(() => view.Find("[data-testid='domain-model-tab-fields']").Click());

        // Then
        view.WaitForAssertion(() => Assert.Equal("Device", Assert.Single(view.FindAll("[data-testid='domain-fields-class']")).GetAttribute("data-name")), Patience);
        var groups = view.FindAll("[data-testid='domain-fields-class'] [data-testid='domain-fields-group']");
        Assert.Equal(["date-time", "value"], groups.Select(group => group.GetAttribute("data-kind")).Order());
        Assert.Equal(
            ["name", "paired_at"],
            groups.SelectMany(group => group.QuerySelectorAll("[data-testid='domain-field']")).Select(field => field.GetAttribute("data-name")!).Order());
    }

    /// <summary>An event chip on a unit's lifecycle opens Model on that event's
    /// contract, "Contracts on Model" opens its Events tab, and Model opened from
    /// the menu still lands on Diagram.</summary>
    [Fact]
    public async Task An_event_chip_on_a_unit_opens_Model_on_that_events_contract()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Tasks")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Domain")), Patience);
        await ClickMenuItemAsync(component, "Domain");

        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='domain-flow-event'][data-event='TaskProjected'] button")), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='domain-flow-event'][data-event='TaskProjected'] button").Click());

        component.WaitForAssertion(() => Assert.Equal("model", component.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        component.WaitForAssertion(() => Assert.Equal("TaskProjected", component.Find("[data-testid='domain-event']").GetAttribute("data-name")), Patience);
        Assert.Equal("true", component.Find("[data-testid='domain-model-tab-events']").GetAttribute("aria-selected"));
        Assert.Equal("Would fire on", component.Find("[data-testid='domain-event-fires'] .domain-event__label").TextContent.Trim());
        Assert.Equal("Ready → In progress", component.Find("[data-testid='domain-event-move']").TextContent.Trim());

        // Model opened from the menu, after another page, lands on Diagram.
        await ClickMenuItemAsync(component, "Domain");
        component.WaitForAssertion(() => Assert.Equal("domain", component.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        await ClickMenuItemAsync(component, "Model");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-model-band']")), Patience);
        Assert.Equal("true", component.Find("[data-testid='domain-model-tab-diagram']").GetAttribute("aria-selected"));

        // Contracts on Model opens the Events tab on its first event.
        await ClickMenuItemAsync(component, "Domain");
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='domain-unit-link-model-events']")), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='domain-unit-link-model-events']").Click());
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='domain-model-tab-events']").GetAttribute("aria-selected")), Patience);
        Assert.Equal("StatusChanged", component.Find("[data-testid='domain-event']").GetAttribute("data-name"));
    }

    /// <summary>A move under Would fire on opens the Domain page on the unit whose
    /// chapter draws the lifecycle, on About, with that lifecycle focused — the
    /// way its own How it moves does.</summary>
    [Fact]
    public async Task A_move_an_event_fires_on_opens_its_lifecycle_on_the_Domain_page()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Tasks")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Model")), Patience);
        await ClickMenuItemAsync(component, "Model");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-model-band']")), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='domain-model-tab-events']").Click());
        await component.InvokeAsync(() => component.FindAll("[data-testid='domain-event-pick']").Single(pick => pick.TextContent.Trim() == "TaskProjected").Click());

        component.WaitForAssertion(() => Assert.Equal("Ready → In progress", component.Find("[data-testid='domain-event-move-link']").TextContent.Trim()), Patience);
        var focusedBefore = Focused(harness.Context).Count;
        await component.InvokeAsync(() => component.Find("[data-testid='domain-event-move-link']").Click());

        component.WaitForAssertion(() => Assert.Equal("domain", component.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        component.WaitForAssertion(() => Assert.Equal("task", component.Find("[data-testid='domain-unit']").GetAttribute("data-unit")), Patience);
        Assert.Equal("true", component.Find("[data-testid='domain-unit-about-tab']").GetAttribute("aria-selected"));
        component.WaitForAssertion(() => Assert.IsType<Microsoft.AspNetCore.Components.ElementReference>(Assert.Single(Focused(harness.Context).Skip(focusedBefore)).Arguments[0]), Patience);
    }

    // The FocusAsync calls the pages made: on the Domain page, a flow section.
    private static IReadOnlyList<JSRuntimeInvocation> Focused(BunitContext context) =>
        [.. context.JSInterop.Invocations.Where(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal))];

    /// <summary>One menu row, by the label a reader reads; null while it is not drawn.</summary>
    private static IElement? MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .SingleOrDefault(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    /// <summary>Presses one menu row, found and clicked in one dispatch so a load
    /// landing in between cannot take the row's handler away.</summary>
    private static Task ClickMenuItemAsync(IRenderedComponent<DevbookPane> component, string label) =>
        component.InvokeAsync(() => MenuItem(component, label)!.Click());

    private Harness CreateHarness()
    {
        var temp = new TemporaryDirectory("backlog-domain-view-model-page");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42"));

        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts and what joins them.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), Domain);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "model.md"), Model);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.invariants.md"), Invariants);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "dependencies.md"), Dependencies);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "model.scheduling.md"), Split);
        Directory.CreateDirectory(Path.Combine(root, ".domain", "repository-management"));
        File.WriteAllText(Path.Combine(root, ".domain", "repository-management", "domain.md"), Repositories);
        File.WriteAllText(Path.Combine(root, ".arc42", "03-context-and-scope.md"), "# Context and scope\n\nThe system in its surroundings.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" or ".arc42" })]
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

        return new Harness(context, repository.Alias, features);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias, IAppFeatureSettings Features) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias)).OpenSection("domain");

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
