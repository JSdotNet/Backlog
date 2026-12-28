using AngleSharp.Dom;

using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's Context map page, reached the way a reader reaches it: the
/// Context map row picked (local ADR 0090 §4). Map
/// draws the contexts with a line per pair worded from each context's dependency
/// tables; List names them in reading order; a card opens its context's page.
/// </summary>
public sealed class DomainViewContextMapPageTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    /// <summary>The page reads the folder off the renderer's thread, and under the
    /// whole solution's concurrent run one second was not always enough.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string ContextMap = """
        # Backlog

        ```meta
        type: context-map
        status: draft
        ```

        ## Subdomain landscape

        | Bounded context | Subdomain type | Why |
        |---|---|---|
        | Tasks | Core | It owns the durable work model. |
        | Sync | Supporting | It keeps one person's data the same across devices. |

        ## Context map

        ```mermaid
        flowchart LR
            Tasks[Tasks]
            Sync[Sync]
            Sync -->|OHS + Published Language<br/>Task replica feed| Tasks
        ```

        ## Strategic rules

        - Sync carries other contexts' documents without interpreting them.
        """;

    private const string TasksContext = """
        # Tasks

        ```meta
        status: draft
        index: root
        type: context
        ```

        Tasks maintains a personal backlog of prompts and tasks.
        """;

    private const string TasksDependencies = """
        # Tasks

        ```meta
        type: dependencies
        status: draft
        ```

        ## Outbound dependencies

        | Depends on (context/module) | DDD pattern | Why |
        |---|---|---|
        | [Sync](../sync/context.md) | OHS + Published Language (Sync = supplier) | A task reaches the person's other devices as one whole document. |
        """;

    private const string SyncContext = """
        # Sync

        ```meta
        status: draft
        type: context
        ```

        Sync carries documents between devices.
        """;

    [Fact]
    public async Task The_Context_map_row_draws_the_map_with_each_line_worded_from_the_dependency_tables()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='context-map-page']")), Patience);
        Assert.Equal("context-map", component.Find("[data-testid='domain-view']").GetAttribute("data-page"));

        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='context-map-card']").Count), Patience);
        var line = component.Find("[data-testid='context-map-line']");
        Assert.Equal("Sync to Tasks: A task reaches the person's other devices as one whole document.", line.GetAttribute("aria-label"));
        Assert.DoesNotContain("OHS", component.Find("[data-testid='context-map-canvas']").InnerHtml, StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='domain-view-placeholder']"));

        await component.InvokeAsync(() => component.Find("[data-testid='context-map-page-tab-list']").Click());
        Assert.Equal(["Tasks", "Sync"], component.FindAll("[data-testid='context-map-list-card']").Select(card => card.GetAttribute("data-context")));
        Assert.Contains("without interpreting them", component.Find("[data-testid='context-map-list-rules']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>Pressing a reading moves the group between the Map | List row and a row
    /// above the page, so the pressed button is drawn anew; the focus goes with it
    /// rather than falling to the document (interaction-guidelines.md#focus-and-selection).</summary>
    [Fact]
    public async Task Unit_view_and_As_written_end_the_Map_and_List_row_rather_than_taking_a_row_above_it()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='context-map-card']")), Patience);

        var modes = Assert.Single(component.FindAll("[data-testid='domain-view-modes']"));
        Assert.NotNull(modes.Closest(".context-map-page__strip"));
        Assert.Equal("true", component.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));

        await component.InvokeAsync(() => component.Find("[data-testid='domain-view-mode-written']").Click());

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='context-map-page']")), Patience);
        modes = Assert.Single(component.FindAll("[data-testid='domain-view-modes']"));
        Assert.Null(modes.Closest(".context-map-page__strip"));
        Assert.Equal("true", component.Find("[data-testid='domain-view-mode-written']").GetAttribute("aria-pressed"));
        component.WaitForAssertion(() => Assert.Equal(Reference(component, "domain-view-mode-written"), LastFocused(harness.Context)), Patience);

        await component.InvokeAsync(() => component.Find("[data-testid='domain-view-mode-units']").Click());

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='context-map-card']")), Patience);
        modes = Assert.Single(component.FindAll("[data-testid='domain-view-modes']"));
        Assert.NotNull(modes.Closest(".context-map-page__strip"));
        component.WaitForAssertion(() => Assert.Equal(Reference(component, "domain-view-mode-units"), LastFocused(harness.Context)), Patience);
    }

    /// <summary>Pressing the reading already pressed moves nothing, so it owes no focus:
    /// a later redraw of the group on the same row — a reference to the context map
    /// followed from outside, which draws the page afresh — leaves the focus where the
    /// reader has it (interaction-guidelines.md#focus-and-selection).</summary>
    [Fact]
    public async Task Pressing_the_reading_already_pressed_leaves_no_focus_for_a_later_redraw_to_take()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='context-map-card']")), Patience);
        Assert.Equal("true", component.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));

        await component.InvokeAsync(() => component.Find("[data-testid='domain-view-mode-units']").Click());
        Assert.Equal("true", component.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));
        var focused = FocusCount(harness.Context);

        var page = component.FindComponent<DomainViewContextMapPage>().Instance;
        var view = component.FindComponent<DomainView>().Instance;
        var reference = DevbookReference.Parse(".domain/context-map.md#strategic-rules");
        Assert.NotNull(reference);
        var link = DevbookChapterLink.From(reference);
        Assert.NotNull(link);
        await component.InvokeAsync(() => view.OnNavigateToChapter.InvokeAsync(link));

        component.WaitForAssertion(() => Assert.NotSame(page, component.FindComponent<DomainViewContextMapPage>().Instance), Patience);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='context-map-card']")), Patience);
        Assert.NotNull(Assert.Single(component.FindAll("[data-testid='domain-view-modes']")).Closest(".context-map-page__strip"));
        Assert.Equal(focused, FocusCount(harness.Context));
    }

    private static int FocusCount(BunitContext context) =>
        context.JSInterop.Invocations.Count(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal));

    /// <summary>The element reference of a reading's button as drawn now, read off the
    /// button: bUnit writes <c>blazor:elementreference</c> blank once the button has been
    /// re-rendered, as TasksSessionRequestTests says of its queue trigger.</summary>
    private static string Reference(IRenderedComponent<DevbookPane> component, string testId)
    {
        var button = component.FindComponents<Backlog.UI.Components.Buttons.ToggleButton>().Single(found => found.Instance.TestId == testId).Instance;
        var field = typeof(Backlog.UI.Components.Buttons.ToggleButton).GetField("_element", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        var id = Assert.IsType<Microsoft.AspNetCore.Components.ElementReference>(field.GetValue(button)).Id;
        Assert.False(string.IsNullOrEmpty(id));
        return id;
    }

    /// <summary>The element the last FocusAsync was aimed at.</summary>
    private static string? LastFocused(BunitContext context) =>
        context.JSInterop.Invocations
            .LastOrDefault(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal))
            .Arguments is [Microsoft.AspNetCore.Components.ElementReference reference, ..] ? reference.Id : null;

    /// <summary>The Zoom: a card follows its context's dependencies.md, which has no
    /// row of its own, so the pane selects the context's row — the one page that
    /// opens on its neighbours, the same page the reader's own pick of the row opens.</summary>
    [Theory]
    [InlineData("Tasks", "tasks")]
    [InlineData("Sync", "sync")]
    public async Task Picking_a_card_opens_that_contexts_one_page_as_the_menu_does(string id, string slug)
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='context-map-card']").Count), Patience);

        await component.InvokeAsync(() => component.Find($"[data-testid='context-map-card'][data-context='{id}']").Click());

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-context-page']")), Patience);
        Assert.Equal("context", component.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Empty(component.FindAll("[data-testid='domain-context-page'] [role='tab']"));
        Assert.Single(component.FindAll("[data-testid='domain-context-page'] > [data-testid='domain-neighbours']"));
        Assert.Equal($"{slug}/context.md", component.FindComponent<DomainView>().Instance.SelectedPath);

        // The reader's own pick of the same row afterwards opens the same page.
        await ClickMenuItemAsync(component, "Context Map");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='context-map-page']")), Patience);
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, id)), Patience);
        await ClickMenuItemAsync(component, id);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-context-page']")), Patience);
        Assert.Single(component.FindAll("[data-testid='domain-context-page'] > [data-testid='domain-neighbours']"));
    }

    /// <summary>The repository's own map, read the way the page reads it: every
    /// context it names is a card with its folder, and every line says why in the
    /// words of a dependency table's row: the source context's, or the other's.</summary>
    [Fact]
    public async Task The_repositorys_own_map_names_a_folder_for_every_context_and_words_its_lines()
    {
        // Since devbook contract 39 the map is the C4 workspace's, read through the catalog.
        await using var harness = CreateHarness(RepositoryRoot.Root.FullName, withWorkspace: true);
        var view = await harness.Context.Services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken);
        Assert.Null(view.Error);
        var catalog = await DomainContextMapSource.CatalogAsync(harness.Context.Services.GetRequiredService<C4DevbookStore>(), harness.RepositoryAlias);

        var read = DomainViewContextMapPage.Read(view, catalog);

        Assert.Null(read.Problem);
        // Five core and six supporting contexts, the two generic ones, and the Calendar
        // composition (local ADR 0097 §12, local ADR 0085 §1 and §2).
        Assert.Equal(14, read.Map.Contexts.Count);
        Assert.Contains(read.Map.Contexts, context => context.Slug == "brain");
        // Goals folded into Work (local ADR 0097 §12): no card is Goals'.
        Assert.DoesNotContain(read.Map.Contexts, context => context.Slug == "goals");
        // The Calendar is a composition, not a context (local ADR 0085 §2): its element's
        // Composition tag shows it as one, outside the parts of the product, and its
        // page states no subdomain type.
        Assert.True(read.Map.Contexts.Single(context => context.Slug == "calendar").IsComposition);
        Assert.Equal(13, read.Map.PartCount);
        var kinds = DomainViewContextPage.Kinds(view, catalog);
        Assert.False(kinds.ContainsKey("calendar"));
        Assert.True(kinds["work"].IsCore);
        // Capture, Inbox, Work, Brain and Devbook are the core contexts (local ADR 0097 §12).
        var parts = read.Map.Contexts.Where(context => !context.IsComposition).ToList();
        Assert.Equal(["brain", "capture", "devbook", "inbox", "work"], parts.Where(context => context.IsCore).Select(context => context.Slug!).Order(StringComparer.Ordinal));
        Assert.Equal(6, parts.Count(context => context.Kind == "supporting"));
        // Every card is a context folder: the change journal, a landscape row of the
        // retired context-map.md with no folder, is no element any context.md names.
        Assert.All(read.Map.Contexts, context => Assert.NotNull(context.Slug));
        var unworded = read.Map.Lines.Where(line => line.Wording.Length == 0).Select(read.Map.Describe).ToList();
        Assert.True(unworded.Count == 0, "Lines no dependency row words: " + string.Join("; ", unworded));
    }

    /// <summary>Every context folder of the repository's own devbook is listed —
    /// as a row of the Domain menu, as a context the view loads, and as a card on the
    /// Context map, a composition's marked as one — whatever the map's table and fence happen to name. On 12
    /// Nov 2026 the view showed 12 of the 16 then on disk.</summary>
    [Fact]
    public async Task Every_context_folder_of_the_repositorys_own_devbook_is_listed()
    {
        var domain = Path.Combine(RepositoryRoot.Root.FullName, ".devbook", "domain");
        var folders = Directory.EnumerateDirectories(domain)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !name.StartsWith('_') && !name.StartsWith('.'))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.Contains("work", folders);
        // Goals' chapters live in Work's folder (local ADR 0097 §12).
        Assert.DoesNotContain("goals", folders);

        await using var harness = CreateHarness(RepositoryRoot.Root.FullName, withWorkspace: true);
        var services = harness.Context.Services;

        var view = await services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken);
        Assert.Null(view.Error);
        Assert.Equal(folders, view.Contexts.Select(context => context.Slug).Order(StringComparer.OrdinalIgnoreCase));

        var catalog = await DomainContextMapSource.CatalogAsync(services.GetRequiredService<C4DevbookStore>(), harness.RepositoryAlias);
        var read = DomainViewContextMapPage.Read(view, catalog);
        Assert.Null(read.Problem);
        // Every folder is a card, a composition's among them (local ADR 0085 §2).
        Assert.Equal(folders, read.Map.Contexts.Select(context => context.Slug).OfType<string>().Order(StringComparer.OrdinalIgnoreCase));

        var tree = await services.GetRequiredService<DevbookMenu>().LoadAsync(["domain"], harness.RepositoryAlias, TestContext.Current.CancellationToken);
        var root = Assert.Single(tree.Roots);
        Assert.True(root.Available, root.Message);
        var rows = root.Children
            .Where(node => node.Kind == DevbookMenuNodeKind.Folder)
            .Select(node => node.Key.TrimEnd('/').Split('/')[^1])
            .Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(folders, rows);
    }

    private const string Languages = """


        ## Published languages and contracts

        | Contract owner | Published language / contract | Used by |
        |---|---|---|
        | Tasks | `.devbook/domain/tasks/domain.md#taskcompleted` | Sync |
        | Tasks | `.devbook/domain/tasks/domain.md#taskprojected` | Sync |
        | Sync | `SyncRoutes` | Tasks |
        """;

    private const string TasksDomain = """
        # Domain: Tasks

        ## Task

        ```meta
        type: aggregate
        ```

        A refined, actionable item.

        ### TaskCompleted

        ```meta
        type: domain-event
        ```

        Raised when a task is done.
        """;

    private const string TasksModel = """
        # Model: Tasks

        ```meta
        type: model
        ```

        ## Model diagram

        ```mermaid
        classDiagram
            class Task {
                <<aggregate root>>
            }
        ```
        """;

    /// <summary>A published language's owner opens that context's Model on Events
    /// when the contract names an event its domain files document.</summary>
    [Fact]
    public async Task An_owner_naming_a_documented_event_opens_its_contexts_model_on_events()
    {
        await using var harness = CreateHarness(withModel: true);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='context-map-page']")), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='context-map-page-tab-list']").Click());

        var owners = component.FindAll("[data-testid='context-map-contract-owner']");
        Assert.Equal(["Tasks", "Tasks", "Sync"], owners.Select(owner => owner.TextContent.Trim()));
        Assert.Equal(["events", "context", "context"], owners.Select(owner => owner.GetAttribute("data-opens")));
        // The name says which event opens, in the words its row shows it.
        var shown = component.FindAll("[data-testid='context-map-contract-row']")[0].QuerySelector("[data-testid='context-map-contract']")!.TextContent.Trim();
        Assert.Equal($"Tasks: {shown} on Model", owners[0].GetAttribute("aria-label"));

        var read = DomainViewContextMapPage.Read(await harness.Context.Services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken));
        var tasks = read.Map.Contexts.Single(context => context.Slug == "tasks");
        Assert.Equal(".domain/tasks/model.md#taskcompleted", DomainViewContextMapPage.EventsOf(read, tasks, read.Map.Contracts[0])?.Raw);
        Assert.Null(DomainViewContextMapPage.EventsOf(read, tasks, read.Map.Contracts[1]));

        await component.InvokeAsync(() => component.Find("[data-testid='context-map-contract-owner'][data-opens='events']").Click());

        component.WaitForAssertion(() => Assert.Equal("model", component.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='domain-model-tab-events']").GetAttribute("aria-selected")), Patience);
    }

    /// <summary>An owner whose contract names no event its model documents — or
    /// whose context has no Model file — opens its context page, as its card does.</summary>
    [Fact]
    public async Task An_owner_naming_no_documented_event_opens_its_context_page()
    {
        await using var harness = CreateHarness(withModel: true);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='context-map-page']")), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='context-map-page-tab-list']").Click());

        await component.InvokeAsync(() => component.FindAll("[data-testid='context-map-contract-owner'][data-opens='context']")
            .Single(owner => owner.TextContent.Trim() == "Sync").Click());

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-context-page']")), Patience);
        Assert.Equal("sync/context.md", component.FindComponent<DomainView>().Instance.SelectedPath);
    }

    private const string Workspace = """
        workspace "Backlog" {
            !identifiers hierarchical
            model {
                backlog = softwareSystem "Backlog" {
                    desktop = container "Desktop App" {
                        tasks = component "Tasks" "The durable work model." "" "Core"
                        shell = component "Shell" "Hosts the panes."
                    }
                    sync = container "Sync Service" "Device sync." "" "Supporting"
                }
                backlog.sync -> backlog.desktop.tasks "OHS + Published Language: hands over the task replica feed"
                backlog.desktop.shell -> backlog.desktop.tasks "Offers the pane"
            }
        }
        """;

    private const string TasksContextC4 = """
        # Tasks

        ```meta
        status: draft
        index: root
        type: context
        c4: [backlog.desktop.tasks]
        ```

        Tasks maintains a personal backlog of prompts and tasks.
        """;

    private const string SyncContextC4 = """
        # Sync

        ```meta
        status: draft
        type: context
        c4: [backlog.sync]
        ```

        Sync carries documents between devices.
        """;

    /// <summary>Once each context.md names its C4 element, the map is the workspace's:
    /// its cards the named elements, classed by their tags, and its lines the
    /// relationships between them with their DDD pattern — even while
    /// context-map.md, whose fence draws no such pattern, is still on disk.</summary>
    [Fact]
    public async Task With_a_workspace_the_map_is_drawn_from_the_c4_elements_each_context_names()
    {
        await using var harness = CreateHarness(withWorkspace: true);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='context-map-card']").Count), Patience);
        component.WaitForAssertion(() => Assert.Equal(["sync", "tasks"], component.FindAll("[data-testid='context-map-card']").Select(card => card.GetAttribute("data-context")).Order(StringComparer.Ordinal)), Patience);
        Assert.Equal("core", component.Find("[data-testid='context-map-card'][data-context='tasks']").GetAttribute("data-kind"));

        var line = component.Find("[data-testid='context-map-line']");
        Assert.Equal("OHS + Published Language", line.GetAttribute("data-pattern"));
        Assert.Equal("Sync to Tasks (OHS + Published Language): A task reaches the person's other devices as one whole document.", line.GetAttribute("aria-label"));

        // The rules still come from the map while it is there.
        await component.InvokeAsync(() => component.Find("[data-testid='context-map-page-tab-list']").Click());
        Assert.Contains("without interpreting them", component.Find("[data-testid='context-map-list-rules']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>After the migration deletes context-map.md the Domain view still
    /// loads, the menu keeps its Context map row, the row draws the workspace's map,
    /// and a context's page takes its subdomain class from its element's tag.</summary>
    [Fact]
    public async Task With_context_map_md_removed_the_row_still_draws_the_workspaces_map()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false);

        var view = await harness.Context.Services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken);
        Assert.Null(view.Error);
        Assert.Equal(["sync", "tasks"], view.Contexts.Select(context => context.Slug).Order(StringComparer.Ordinal));

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Context Map")), Patience);
        await ClickMenuItemAsync(component, "Context Map");
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='context-map-card']").Count), Patience);
        Assert.Empty(component.FindAll("[data-testid='domain-view-context-map-problem']"));
        Assert.Equal("OHS + Published Language", component.Find("[data-testid='context-map-line']").GetAttribute("data-pattern"));

        await component.InvokeAsync(() => component.Find("[data-testid='context-map-card'][data-context='tasks']").Click());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-context-page']")), Patience);
        component.WaitForAssertion(() => Assert.Contains("Core", component.Find("[data-testid='domain-context-page']").TextContent, StringComparison.Ordinal), Patience);
    }

    private const string Concepts = """
        # 08. Cross-cutting Concepts

        ```meta
        type: chapter
        ```

        ## Strategic rules

        ```meta
        related: [.devbook/architecture/05-building-block-view.md]
        ```

        - Sync carries documents between devices without reading them. See [Tasks](../domain/tasks/context.md).
        """;

    /// <summary>Once context-map.md is gone, List reads the strategic rules from the
    /// chapter migration 039 moved them to, and a link in them resolves from there.</summary>
    [Fact]
    public async Task With_context_map_md_removed_the_rules_come_from_chapter_8()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, withConcepts: true);

        var view = await harness.Context.Services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken);
        var read = DomainViewContextMapPage.Read(view, await DomainContextMapSource.CatalogAsync(harness.Context.Services.GetRequiredService<C4DevbookStore>(), harness.RepositoryAlias));
        Assert.Null(read.Problem);
        Assert.Equal(".arc42/08-crosscutting-concepts.md", read.DocumentPath);
        Assert.Single(read.Map.RuleCards);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Context Map")), Patience);
        await ClickMenuItemAsync(component, "Context Map");
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("[data-testid='context-map-card']").Count), Patience);
        await component.InvokeAsync(() => component.Find("[data-testid='context-map-page-tab-list']").Click());
        Assert.Contains("without reading them", component.Find("[data-testid='context-map-list-rules']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>With neither a workspace nor a context map, the contexts still load
    /// and the menu offers no Context map row to open on an empty map; the page,
    /// reached anyway, says why.</summary>
    [Fact]
    public async Task With_neither_a_workspace_nor_a_context_map_there_is_no_map_row()
    {
        await using var harness = CreateHarness(withContextMap: false);

        var view = await harness.Context.Services.GetRequiredService<DomainDevbookStore>().LoadAsync(harness.RepositoryAlias, TestContext.Current.CancellationToken);
        Assert.Null(view.Error);
        Assert.Equal(2, view.Contexts.Count);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Tasks")), Patience);
        Assert.Null(MenuItem(component, "Context Map"));

        var read = DomainViewContextMapPage.Read(view);
        Assert.Contains("no context-map.md", read.Problem, StringComparison.Ordinal);
    }

    /// <summary>A workspace no context.md names an element of has no map to draw, so
    /// the Domain area opens on its first context rather than on a page that says so.</summary>
    [Fact]
    public async Task With_context_map_md_removed_and_no_context_naming_an_element_domain_opens_on_the_first_context()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, tasksContext: TasksContext, syncContext: SyncContext);

        await AssertOpensOnAsync(harness, "sync/context.md");
    }

    /// <summary>Only the file's own block puts a context on the map; a section's
    /// <c>c4</c> is that section's.</summary>
    [Fact]
    public async Task With_context_map_md_removed_a_sections_element_is_no_map_either()
    {
        var sectioned = SyncContext + "\n\n## Feed\n\n```meta\nc4: [backlog.sync]\n```\n";
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, tasksContext: TasksContext, syncContext: sectioned);

        await AssertOpensOnAsync(harness, "sync/context.md");
    }

    /// <summary>One context is a map of one card, so it is not offered.</summary>
    [Fact]
    public async Task With_context_map_md_removed_and_one_context_domain_opens_on_that_context()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, withSync: false);

        await AssertOpensOnAsync(harness, "tasks/context.md");
    }

    /// <summary>A folder with no chapter in it, a dot-folder and an underscored one
    /// make no second context.</summary>
    [Fact]
    public async Task With_context_map_md_removed_a_folder_that_is_no_context_makes_no_map_of_one()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, withSync: false);
        var domain = Path.Combine(_temps[^1].Path, ".domain");
        Directory.CreateDirectory(Path.Combine(domain, "assets"));
        foreach (var name in (string[])[".notes", "_meta"])
        {
            Directory.CreateDirectory(Path.Combine(domain, name));
            File.WriteAllText(Path.Combine(domain, name, "context.md"), SyncContextC4);
        }

        var tree = await LoadDomainAsync(harness);

        Assert.Contains(tree.Children, node => node.Path == "tasks/context.md");
        Assert.DoesNotContain(tree.Children, node => node.Path == "context-map.md");
    }

    /// <summary>One context of two naming its element is a map: the row stays.</summary>
    [Fact]
    public async Task With_context_map_md_removed_one_context_of_two_naming_an_element_keeps_the_row()
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, syncContext: SyncContext);

        var tree = await LoadDomainAsync(harness);

        Assert.Equal("context-map.md", tree.Children[0].Path);
    }

    /// <summary>A context whose only chapter draws no row of its own, or only a
    /// split's, is still a card on the map.</summary>
    [Theory]
    [InlineData("features.feed.md")]
    [InlineData("dependencies.md")]
    public async Task With_context_map_md_removed_a_context_with_no_context_md_counts_as_one(string chapter)
    {
        await using var harness = CreateHarness(withWorkspace: true, withContextMap: false, withSync: false);
        var sync = Path.Combine(_temps[^1].Path, ".domain", "sync");
        Directory.CreateDirectory(sync);
        File.WriteAllText(Path.Combine(sync, chapter), "# Sync\n");

        var tree = await LoadDomainAsync(harness);

        Assert.Equal("context-map.md", tree.Children[0].Path);
    }

    /// <summary>The Domain root of the menu, as <see cref="DevbookMenu"/> answers it.</summary>
    private static async Task<DevbookMenuNode> LoadDomainAsync(Harness harness)
    {
        var tree = await harness.Context.Services.GetRequiredService<DevbookMenu>().LoadAsync(["domain"], harness.RepositoryAlias, TestContext.Current.CancellationToken);
        return Assert.Single(tree.Roots);
    }

    /// <summary>Asserts that the pane lands on the context page at
    /// <paramref name="path"/> with no Context Map row above it.</summary>
    private static async Task AssertOpensOnAsync(Harness harness, string path)
    {
        var domain = await LoadDomainAsync(harness);
        Assert.DoesNotContain(domain.Children, node => node.Path == "context-map.md");

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-context-page']")), Patience);
        Assert.Equal(path, component.FindComponent<DomainView>().Instance.SelectedPath);
        Assert.Null(MenuItem(component, "Context Map"));
    }

    /// <summary>One menu row, by the label a reader reads; null while it is not drawn.</summary>
    private static IElement? MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .SingleOrDefault(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    /// <summary>Presses one menu row, found and clicked in one dispatch so a load
    /// landing in between cannot take the row's handler away.</summary>
    private static Task ClickMenuItemAsync(IRenderedComponent<DevbookPane> component, string label) =>
        component.InvokeAsync(() => MenuItem(component, label)!.Click());

    /// <param name="withModel">Whether Tasks has a domain.md raising an event and a
    /// model.md, and the map a Published languages table Tasks and Sync own.</param>
    /// <param name="withWorkspace">Whether an architecture folder holds a C4 workspace
    /// and each context.md names its element in it (devbook contract 39).</param>
    /// <param name="withContextMap">Whether context-map.md is still beside the contexts.</param>
    /// <param name="withConcepts">Whether the architecture folder holds chapter 8, with
    /// the published languages and strategic rules migration 039 moved there.</param>
    /// <param name="tasksContext">Tasks' context.md, where not the one <paramref name="withWorkspace"/> picks.</param>
    /// <param name="syncContext">Sync's context.md, where not the one <paramref name="withWorkspace"/> picks.</param>
    /// <param name="withSync">Whether there is a Sync context beside Tasks.</param>
    private Harness CreateHarness(string? cloneDirectory = null, bool withModel = false, bool withWorkspace = false, bool withContextMap = true, bool withConcepts = false, string? tasksContext = null, string? syncContext = null, bool withSync = true)
    {
        var temp = new TemporaryDirectory("backlog-domain-view-context-map-page");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        if (withSync) Directory.CreateDirectory(Path.Combine(root, ".domain", "sync"));

        if (withContextMap) File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), withModel ? ContextMap + Languages : ContextMap);
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "context.md"), tasksContext ?? (withWorkspace ? TasksContextC4 : TasksContext));
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "dependencies.md"), TasksDependencies);
        if (withSync) File.WriteAllText(Path.Combine(root, ".domain", "sync", "context.md"), syncContext ?? (withWorkspace ? SyncContextC4 : SyncContext));
        if (withWorkspace)
        {
            Directory.CreateDirectory(Path.Combine(root, ".arc42"));
            File.WriteAllText(Path.Combine(root, ".arc42", "workspace.dsl"), Workspace);
            if (withConcepts) File.WriteAllText(Path.Combine(root, ".arc42", "08-crosscutting-concepts.md"), Concepts);
        }
        if (withModel)
        {
            File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), TasksDomain);
            File.WriteAllText(Path.Combine(root, ".domain", "tasks", "model.md"), TasksModel);
        }

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = cloneDirectory ?? root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" || (withWorkspace && folder.Key is ".arc42") })]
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
        if (withWorkspace) context.Services.AddSingleton<C4DevbookStore>();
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
