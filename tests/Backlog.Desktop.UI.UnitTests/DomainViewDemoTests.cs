using AngleSharp.Dom;

using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's Demo readings (local ADR 0090 §4): a page that owns a click demo
/// adds a Demo option to its Reading group after Unit view and As written, and
/// choosing it shows the demo in a DemoView in the page's place. Which demos a page
/// owns: the demo beside the file by name, and those its chapters' <c>demo</c>
/// fields name, once each, with their places.
/// </summary>
public sealed class DomainViewDemoTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string ContextDemo = "<!doctype html><html><body>tasks context demo</body></html>";
    private const string FeaturesDemo = "<!doctype html><html><body>tasks features demo</body></html>";
    private const string RequirementsDemo = "<!doctype html><html><body>tasks requirements demo</body></html>";

    private const string Context = """
        # Tasks

        ```meta
        type: context
        status: draft
        index: root
        ```

        The tasks context.
        """;

    private const string Domain = """
        # Domain: Tasks

        ```meta
        type: domain
        status: draft
        ```

        What the tasks context is.

        ## Task

        ```meta
        type: aggregate
        status: draft
        ```

        A refined, actionable item.
        """;

    // The Capture chapter names a place in the features demo under the other
    // spelling of the same folder: still one demo, with that place as its chip.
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
        demo: [.devbook/domain/tasks/features.demo.html#walkthrough/capture]
        ```

        Write a task down.
        """;

    // Owns requirements.demo.html by name and names the features demo by field:
    // two demos, so each button says which.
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
        demo: [.devbook/domain/tasks/features.demo.html#walkthrough/capture]
        ```

        ### Requirement: A captured task keeps its words

        ```meta
        type: requirement
        status: draft
        ```

        The system SHALL keep a captured task's words as written.
        """;

    private const string GuestPageDemo = "<!doctype html><html><body>guest page demo</body></html>";

    // A demo the design folder holds, named twice — the second spelling with ./ —
    // and a path whose .. leads out of .devbook/ to a file that is there.
    private const string GuestsContext = """
        # Guests

        ```meta
        type: context
        status: draft
        index: root
        demo: [.devbook/design/guest-page.demo.html#bring, ./.devbook/design/guest-page.demo.html#host, .devbook/../outside.demo.html]
        ```

        Who comes to the barbecue.
        """;

    private const string Group = "[data-testid='domain-view-modes']";
    private const string DemoOption = Group + " [data-testid='domain-view-demo']";

    [Fact]
    public async Task The_Features_page_shows_a_Demo_button_that_shows_its_demo_with_the_places_its_chapters_name()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view']")), Patience);
        await ClickMenuItemAsync(component, "Tasks");
        component.WaitForAssertion(() => Assert.NotNull(MenuItem(component, "Features")), Patience);
        await ClickMenuItemAsync(component, "Features");

        // The third option of the one Reading group, not a strip of its own.
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view'] " + DemoOption)), Patience);
        Assert.Empty(component.FindAll("[data-testid='domain-view-demos']"));
        Assert.Equal(
            ["Unit view", "As written", "Demo"],
            component.Find(Group).QuerySelectorAll("button").Select(option => option.TextContent.Trim()));
        var button = component.Find(DemoOption);
        Assert.Equal("false", button.GetAttribute("aria-pressed"));
        Assert.Equal(".domain/tasks/features.demo.html", button.GetAttribute("data-path"));
        Assert.Empty(component.FindAll("[data-testid='demo-view']"));
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view'] .domain-features")), Patience);

        await component.InvokeAsync(() => component.Find(DemoOption).Click());

        // The demo is the page now: the board is gone, and the one frame fills the view.
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-view'] > [data-testid='demo-view']")), Patience);
        Assert.Equal(["domain-view-modes", "demo-view"], PageParts(component));
        Assert.Contains("demo-view--fill", component.Find("[data-testid='demo-view']").ClassList);
        Assert.Contains("domain-view--demo", component.Find("[data-testid='domain-view']").ClassList);
        Assert.Equal(["false", "false", "true"], component.Find(Group).QuerySelectorAll("button").Select(option => option.GetAttribute("aria-pressed")));
        Assert.Equal(".domain/tasks/features.demo.html", component.Find(".demo-view__path").TextContent.Trim());
        Assert.Equal(["walkthrough/capture"], component.FindAll("[data-testid='demo-view-place']").Select(place => place.TextContent.Trim()));
        component.WaitForAssertion(() => Assert.Single(harness.Context.JSInterop.Invocations["backlogDemos.load"]), Patience);
        Assert.Equal(FeaturesDemo, Assert.Single(harness.Context.JSInterop.Invocations["backlogDemos.load"]).Arguments[2]);

        // Unit view brings the page back.
        await component.InvokeAsync(() => component.Find("[data-testid='domain-view-mode-units']").Click());
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='demo-view']")), Patience);
        Assert.Equal("true", component.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));
        Assert.Equal("false", component.Find(DemoOption).GetAttribute("aria-pressed"));
    }

    /// <summary>requirements.md#requirement-a-click-demo-shows-with-its-page: the
    /// page's one demo is offered on it. "On no other" is the reader moving on to a
    /// page no demo pairs with, which <see cref="A_page_without_a_demo_shows_no_strip"/>
    /// does.</summary>
    [Fact]
    public async Task A_page_s_own_demo()
    {
        // Given: the tasks context holds features.md and features.demo.html.
        await using var harness = CreateHarness();

        // When
        var view = RenderView(harness, "tasks/features.md");

        // Then
        view.WaitForAssertion(() => Assert.Equal("features", view.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        view.WaitForAssertion(() => Assert.Equal("Demo", Assert.Single(view.FindAll("[data-testid='domain-view-demo']")).TextContent.Trim()), Patience);
    }

    [Fact]
    public async Task A_contexts_folder_shows_the_contexts_own_demo()
    {
        await using var harness = CreateHarness();

        var view = RenderView(harness, "tasks");

        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);
        Assert.Equal("context", view.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal("Demo", view.Find(DemoOption).TextContent.Trim());

        await view.InvokeAsync(() => view.Find(DemoOption).Click());

        view.WaitForAssertion(() => Assert.Equal(".domain/tasks/demo.html", view.Find(".demo-view__path").TextContent.Trim()), Patience);
        Assert.Equal(["domain-view-modes", "demo-view"], PageParts(view));
        view.WaitForAssertion(() => Assert.Equal(ContextDemo, Assert.Single(harness.Context.JSInterop.Invocations["backlogDemos.load"]).Arguments[2]), Patience);
    }

    /// <summary>.devbook/domain/devbook/requirements.md#requirement-a-click-demo-shows-with-its-page: a
    /// chapter's <c>demo</c> field may name a demo another devbook folder holds, by its
    /// repository-relative path; one file named two ways is one demo.</summary>
    [Fact]
    public async Task A_page_offers_a_demo_another_devbook_folder_holds()
    {
        await using var harness = CreateHarness();

        var view = RenderView(harness, "guests");

        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);
        Assert.Equal(".devbook/design/guest-page.demo.html", view.Find(DemoOption).GetAttribute("data-path"));

        await view.InvokeAsync(() => view.Find(DemoOption).Click());

        view.WaitForAssertion(() => Assert.Equal(["bring", "host"], view.FindAll("[data-testid='demo-view-place']").Select(place => place.TextContent.Trim())), Patience);
        view.WaitForAssertion(() => Assert.Equal(GuestPageDemo, Assert.Single(harness.Context.JSInterop.Invocations["backlogDemos.load"]).Arguments[2]), Patience);
    }

    [Fact]
    public async Task A_page_owning_several_demos_shows_a_button_for_each_named_by_its_file()
    {
        await using var harness = CreateHarness();

        var view = RenderView(harness, "tasks/requirements.md");

        view.WaitForAssertion(() => Assert.Equal(2, view.FindAll(DemoOption).Count), Patience);
        Assert.Equal(
            ["Unit view", "As written", "Demo · requirements", "Demo · features"],
            view.Find(Group).QuerySelectorAll("button").Select(option => option.TextContent.Trim()));

        await view.InvokeAsync(() => view.FindAll(DemoOption)[1].Click());

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='demo-view']")), Patience);
        Assert.Equal(".devbook/domain/tasks/features.demo.html", view.Find(".demo-view__path").TextContent.Trim());
        Assert.Equal(["walkthrough/capture"], view.FindAll("[data-testid='demo-view-place']").Select(place => place.TextContent.Trim()));
        Assert.Equal(["false", "false", "false", "true"], view.Find(Group).QuerySelectorAll("button").Select(option => option.GetAttribute("aria-pressed")));

        // The other demo swaps in: never two at once, and one option pressed.
        await view.InvokeAsync(() => view.FindAll(DemoOption)[0].Click());

        view.WaitForAssertion(() => Assert.Equal(".domain/tasks/requirements.demo.html", Assert.Single(view.FindAll(".demo-view__path")).TextContent.Trim()), Patience);
        Assert.Single(view.FindAll("[data-testid='demo-view']"));
        Assert.Equal(["false", "false", "true", "false"], view.Find(Group).QuerySelectorAll("button").Select(option => option.GetAttribute("aria-pressed")));
    }

    /// <summary>Focus follows the pressed option when the group is redrawn
    /// (interaction-guidelines.md#focus-and-selection), a demo's as the readings'.</summary>
    [Fact]
    public async Task Choosing_a_demo_leaves_focus_on_its_option()
    {
        await using var harness = CreateHarness();
        harness.Context.JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);

        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);

        await view.InvokeAsync(() => view.Find(DemoOption).Click());

        view.WaitForAssertion(() => Assert.Single(harness.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"]), Patience);
        var focused = Assert.IsType<ElementReference>(harness.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"][0].Arguments[0]);
        Assert.Equal(DemoOptionReference(view), focused.Id);
    }

    /// <summary>Another row while a demo shows: the demo belonged to the page it
    /// came from, so the view falls back to the reading under it — Unit view, or
    /// As written when that was the last one chosen, which still holds across rows.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Moving_to_another_row_while_a_demo_shows_falls_back_to_the_reading_under_it(bool asWritten)
    {
        await using var harness = CreateHarness();

        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);
        if (asWritten)
        {
            await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-written']").Click());
            view.WaitForAssertion(() => Assert.Equal("true", view.Find("[data-testid='domain-view-mode-written']").GetAttribute("aria-pressed")), Patience);
        }
        await view.InvokeAsync(() => view.Find(DemoOption).Click());
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='demo-view']")), Patience);

        view.Render(parameters => parameters.Add(v => v.SelectedPath, "tasks/requirements.md"));

        view.WaitForAssertion(() => Assert.Equal(2, view.FindAll(DemoOption).Count), Patience);
        Assert.Empty(view.FindAll("[data-testid='demo-view']"));
        Assert.DoesNotContain("domain-view--demo", view.Find("[data-testid='domain-view']").ClassList);
        Assert.Equal(asWritten ? "false" : "true", view.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));
        Assert.Equal(asWritten ? "true" : "false", view.Find("[data-testid='domain-view-mode-written']").GetAttribute("aria-pressed"));
        Assert.All(view.FindAll(DemoOption), option => Assert.Equal("false", option.GetAttribute("aria-pressed")));
    }

    /// <summary>Another row can be drawn while the window closes, when the window's services can no
    /// longer be asked for anything.</summary>
    [Fact]
    public async Task Another_row_still_offers_its_demos_once_the_windows_services_are_gone()
    {
        await using var harness = CreateHarness();
        var window = new ClosingWindow();
        window.Add(harness.Context.Services, DevbookChapterFileReader.Disk);
        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);

        window.Close();
        view.Render(parameters => parameters.Add(v => v.SelectedPath, "tasks/requirements.md"));

        view.WaitForAssertion(() => Assert.Equal(2, view.FindAll(DemoOption).Count), Patience);
        await ClosingWindow.AssertNoRedrawFailedAsync(harness.Context);
    }

    /// <summary>Moved from a page with a demo to one without, the demo option goes
    /// with the page it belonged to rather than staying in the next one's group.</summary>
    [Theory]
    [InlineData("tasks/domain.md", "domain")]
    [InlineData("context-map.md", "context-map")]
    public async Task A_page_without_a_demo_shows_no_demo_option(string selectedPath, string page)
    {
        await using var harness = CreateHarness();

        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);

        view.Render(parameters => parameters.Add(v => v.SelectedPath, selectedPath));

        view.WaitForAssertion(() => Assert.Equal(page, view.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        view.WaitForAssertion(() => Assert.Empty(view.FindAll("[data-testid='domain-view-demo']")), Patience);
        Assert.Empty(view.FindAll("[data-testid='domain-view-demos']"));
    }

    /// <summary>With the Behaviour view on, the Behaviour row stands for the features
    /// and requirements files it replaces: their demos, each once, are its Demo options
    /// after the graph's own Behaviour option, never Unit view or As written, and never
    /// the context's own demo. A chosen one takes the page's place; Behaviour brings the
    /// graph back, and another row falls back from it.</summary>
    [Fact]
    public async Task The_Behaviour_row_offers_the_demos_of_its_features_and_requirements_files()
    {
        await using var harness = CreateHarness(behaviourView: true);

        var view = RenderView(harness, "tasks/@behaviour");

        view.WaitForAssertion(() => Assert.Equal(2, view.FindAll(DemoOption).Count), Patience);
        Assert.Equal("behaviour", view.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal(
            ["Behaviour", "Demo · features", "Demo · requirements"],
            view.Find(Group).QuerySelectorAll("button").Select(option => option.TextContent.Trim()));
        Assert.Equal(["true", "false", "false"], view.Find(Group).QuerySelectorAll("button").Select(option => option.GetAttribute("aria-pressed")));
        Assert.Empty(view.FindAll("[data-testid='domain-view-mode-units'], [data-testid='domain-view-mode-written']"));
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-behaviour']")), Patience);

        await view.InvokeAsync(() => view.FindAll(DemoOption)[0].Click());

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-view'] > [data-testid='demo-view']")), Patience);
        Assert.Equal(["domain-view-modes", "demo-view"], PageParts(view));
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour']"));
        Assert.Equal(".domain/tasks/features.demo.html", view.Find(".demo-view__path").TextContent.Trim());
        Assert.Equal(["walkthrough/capture"], view.FindAll("[data-testid='demo-view-place']").Select(place => place.TextContent.Trim()));
        view.WaitForAssertion(() => Assert.Equal(FeaturesDemo, Assert.Single(harness.Context.JSInterop.Invocations["backlogDemos.load"]).Arguments[2]), Patience);
        Assert.Equal(["false", "true", "false"], view.Find(Group).QuerySelectorAll("button").Select(option => option.GetAttribute("aria-pressed")));

        await view.InvokeAsync(() => view.Find("[data-testid='domain-view-mode-behaviour']").Click());

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-behaviour']")), Patience);
        Assert.Empty(view.FindAll("[data-testid='demo-view']"));
        Assert.Equal("true", view.Find("[data-testid='domain-view-mode-behaviour']").GetAttribute("aria-pressed"));

        await view.InvokeAsync(() => view.FindAll(DemoOption)[1].Click());
        view.WaitForAssertion(() => Assert.Equal(".domain/tasks/requirements.demo.html", view.Find(".demo-view__path").TextContent.Trim()), Patience);

        view.Render(parameters => parameters.Add(v => v.SelectedPath, "tasks/domain.md"));

        view.WaitForAssertion(() => Assert.Equal("domain", view.Find("[data-testid='domain-view']").GetAttribute("data-page")), Patience);
        view.WaitForAssertion(() => Assert.Empty(view.FindAll("[data-testid='demo-view']")), Patience);
        Assert.Empty(view.FindAll(DemoOption));
    }

    /// <summary>A claim opened from the Quality tab on the Behaviour row keeps the
    /// group it has today — Unit view · As written, for reading the claim's Proof fold —
    /// and offers none of the row's demos while the claim is held. Let go of, the row
    /// offers Behaviour and its demos again.</summary>
    [Fact]
    public async Task A_claim_held_on_the_Behaviour_row_keeps_its_group_without_demos()
    {
        await using var harness = CreateHarness(behaviourView: true);
        var view = RenderView(harness, "tasks/@behaviour");
        view.WaitForAssertion(() => Assert.Equal(2, view.FindAll(DemoOption).Count), Patience);

        view.Render(parameters => parameters.Add(v => v.Focus,
            new DevbookFocus("requirement-a-captured-task-keeps-its-words", 1) { File = "tasks/requirements.md", OpenProof = true }));

        view.WaitForAssertion(() => Assert.Equal(
            ["Unit view", "As written"],
            view.Find(Group).QuerySelectorAll("button").Select(option => option.TextContent.Trim())), Patience);
        Assert.Empty(view.FindAll("[data-testid='domain-view-mode-behaviour']"));

        view.Render(parameters => parameters.Add(v => v.Focus, (DevbookFocus?)null));

        view.WaitForAssertion(() => Assert.Equal(
            ["Behaviour", "Demo · features", "Demo · requirements"],
            view.Find(Group).QuerySelectorAll("button").Select(option => option.TextContent.Trim())), Patience);
    }

    /// <summary>A demo read that fails in a way nobody planned for still leaves the
    /// page: no Demo option, the page's own reading, and the view standing.</summary>
    [Fact]
    public async Task A_demo_read_that_throws_still_shows_the_page_without_a_demo_option()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<DevbookChapterFileReader>(new ThrowingChapterFileReader());

        var view = RenderView(harness, "tasks/features.md");

        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='domain-view'] .domain-features")), Patience);
        Assert.Equal("features", view.Find("[data-testid='domain-view']").GetAttribute("data-page"));
        Assert.Equal("true", view.Find("[data-testid='domain-view-mode-units']").GetAttribute("aria-pressed"));
        Assert.Empty(view.FindAll("[data-testid='domain-view-demo']"));
        Assert.Empty(view.FindAll("[data-testid='demo-view']"));
    }

    [Fact]
    public async Task New_window_on_the_shown_demo_opens_it_at_the_place_picked()
    {
        await using var harness = CreateHarness();
        var windows = new RecordingDemoWindows();
        harness.Context.Services.AddSingleton<IDevbookDemoWindows>(windows);

        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);
        await view.InvokeAsync(() => view.Find(DemoOption).Click());
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='demo-view-window']")), Patience);
        await view.InvokeAsync(() => Assert.Single(view.FindAll("[data-testid='demo-view-place']")).Click());

        await view.InvokeAsync(() => view.Find("[data-testid='demo-view-window']").Click());

        Assert.Equal(
            [(harness.RepositoryAlias, "tasks/features.md", ".domain/tasks/features.demo.html", (string?)"walkthrough/capture")],
            windows.Opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_host_that_opens_no_windows_offers_no_New_window_on_the_demo(bool registered)
    {
        await using var harness = CreateHarness();
        if (registered) harness.Context.Services.AddSingleton<IDevbookDemoWindows>(new RecordingDemoWindows(canOpen: false));

        var view = RenderView(harness, "tasks/features.md");
        view.WaitForAssertion(() => Assert.Single(view.FindAll(DemoOption)), Patience);
        await view.InvokeAsync(() => view.Find(DemoOption).Click());
        view.WaitForAssertion(() => Assert.Single(view.FindAll("[data-testid='demo-view']")), Patience);

        Assert.Empty(view.FindAll("[data-testid='demo-view-window']"));
    }

    /// <summary>The windows a demo's New window asked for, in order.</summary>
    private sealed class RecordingDemoWindows(bool canOpen = true) : IDevbookDemoWindows
    {
        public List<(string Alias, string Page, string Demo, string? Place)> Opened { get; } = [];

        public bool CanOpen => canOpen;

        public void Open(string repositoryAlias, string page, string demoPath, string? place) =>
            Opened.Add((repositoryAlias, page, demoPath, place));

        public void SetTitle(string title)
        {
        }
    }

    /// <summary>A demo file read that throws what no read is expected to.</summary>
    private sealed class ThrowingChapterFileReader : DevbookChapterFileReader
    {
        internal override Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) =>
            path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                ? throw new InvalidOperationException("The demo cannot be read.")
                : base.ReadAllTextAsync(path, cancellationToken);
    }

    /// <summary>The element reference of the demo option as drawn now, read off the
    /// button: bUnit writes <c>blazor:elementreference</c> blank once the button has
    /// been re-rendered, as DomainViewContextMapPageTests says of the readings.</summary>
    private static string DemoOptionReference(IRenderedComponent<DomainView> view)
    {
        var button = view.FindComponents<Backlog.UI.Components.Buttons.ToggleButton>().Single(found => found.Instance.TestId == "domain-view-demo").Instance;
        var field = typeof(Backlog.UI.Components.Buttons.ToggleButton).GetField("_element", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        var id = Assert.IsType<ElementReference>(field.GetValue(button)).Id;
        Assert.False(string.IsNullOrEmpty(id));
        return id;
    }

    /// <summary>What the view draws, by test id, one level down: the group and
    /// whatever stands in the page's place.</summary>
    private static IReadOnlyList<string?> PageParts<TComponent>(IRenderedComponent<TComponent> component) where TComponent : IComponent =>
        [.. component.Find("[data-testid='domain-view']").Children.Select(child => child.GetAttribute("data-testid"))];

    private static IRenderedComponent<DomainView> RenderView(Harness harness, string selectedPath) =>
        harness.Context.Render<DomainView>(parameters => parameters
            .Add(v => v.RepositoryAlias, harness.RepositoryAlias)
            .Add(v => v.SelectedPath, selectedPath));

    /// <summary>One menu row, by the label a reader reads; null while it is not drawn.</summary>
    private static IElement? MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .SingleOrDefault(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    /// <summary>Presses one menu row, found and clicked in one dispatch so a load
    /// landing in between cannot take the row's handler away.</summary>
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
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    private Harness CreateHarness(bool behaviourView = false)
    {
        var temp = new TemporaryDirectory("backlog-domain-view-demos");
        _temps.Add(temp);
        var root = temp.Path;
        var tasks = Path.Combine(root, ".domain", "tasks");
        Directory.CreateDirectory(tasks);
        Directory.CreateDirectory(Path.Combine(root, ".arc42"));

        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts and what joins them.\n");
        File.WriteAllText(Path.Combine(tasks, "context.md"), Context);
        File.WriteAllText(Path.Combine(tasks, "domain.md"), Domain);
        File.WriteAllText(Path.Combine(tasks, "features.md"), Features);
        File.WriteAllText(Path.Combine(tasks, "requirements.md"), Requirements);
        File.WriteAllText(Path.Combine(tasks, "demo.html"), ContextDemo);
        File.WriteAllText(Path.Combine(tasks, "features.demo.html"), FeaturesDemo);
        File.WriteAllText(Path.Combine(tasks, "requirements.demo.html"), RequirementsDemo);
        File.WriteAllText(Path.Combine(root, ".arc42", "03-context-and-scope.md"), "# Context and scope\n\nThe system in its surroundings.\n");
        var guests = Path.Combine(root, ".domain", "guests");
        var design = Path.Combine(root, ".devbook", "design");
        Directory.CreateDirectory(guests);
        Directory.CreateDirectory(design);
        File.WriteAllText(Path.Combine(guests, "context.md"), GuestsContext);
        File.WriteAllText(Path.Combine(design, "guest-page.demo.html"), GuestPageDemo);
        File.WriteAllText(Path.Combine(root, "outside.demo.html"), "<!doctype html><html><body>not a devbook demo</body></html>");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        // The Features and Requirements pages read with the Behaviour view off, which replaces them.
        Assert.Null(features.SetEnabled(DevbookFeatures.BehaviourView, behaviourView));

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

        return new Harness(context, repository.Alias);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias)).OpenSection("domain");

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
