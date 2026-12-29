using Backlog.Desktop.Composition;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.Extensions;
using Bunit;
using Backlog.Infrastructure.GitHub;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class HomeDevbookPaneTests
{
    /// <summary>.devbook/domain/devbook/requirements.md#requirement-the-devbook-button-opens-a-new-window-every-time</summary>
    [Fact]
    public async Task Pressed_twice_with_a_repository_in_scope()
    {
        // Given: the main window shows the Board, scoped to a repository.
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        await component.ClickAsync("[data-testid='repository-filter-option']");
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var scope = Assert.Single(state.SelectedRepositoryAliases);

        // When
        await component.ClickAsync(DevbookButton);
        await component.ClickAsync(DevbookButton);

        // Then: two windows with nothing chosen, and the Board where it was.
        component.WaitForAssertion(() => Assert.Equal(["devbook", "devbook"], windows.Opened.Select(opened => opened.SurfaceId)));
        Assert.All(windows.Opened, opened => Assert.Empty(opened.Query));
        Assert.Empty(windows.Focused);
        AssertTheBoardStays(component);
        Assert.Equal([scope], state.SelectedRepositoryAliases);
    }

    /// <summary>.devbook/domain/brain/requirements.md#requirement-the-brain-button-opens-the-brain-window</summary>
    [Fact]
    public async Task Pressed_while_the_Brain_window_is_open()
    {
        // Given: the main window shows the Board, and its button opened the Brain window.
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<IBrainFolderSource>(new BrainFolderSource(() => null));
        var component = RenderBoard(harness, windows);
        await component.ClickAsync(BrainButton);

        // When
        await component.ClickAsync(BrainButton);

        // Then: each press asked for the one Brain window, on no note.
        component.WaitForAssertion(() => Assert.Equal(["brain", "brain"], windows.Focused));
        Assert.All(windows.Opened, opened => Assert.Empty(opened.Query));
        AssertTheBoardStays(component);
    }

    /// <summary>.devbook/domain/brain/requirements.md#requirement-the-brain-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Brain_window_opens()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        AssertTheBrainButtonReads("Open the Brain", component);

        windows.SetOpen("brain", true);

        component.WaitForAssertion(() => AssertTheBrainButtonReads("Show the Brain window", component));
    }

    /// <summary>.devbook/domain/brain/requirements.md#requirement-the-brain-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Brain_window_closes()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("brain", true);
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        AssertTheBrainButtonReads("Show the Brain window", component);

        windows.SetOpen("brain", false);

        component.WaitForAssertion(() => AssertTheBrainButtonReads("Open the Brain", component));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-button-opens-the-calendar-window</summary>
    [Fact]
    public async Task Pressed_while_the_main_window_shows_the_Board()
    {
        // Given: the main window on the Board, scoped to a repository.
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        await component.ClickAsync("[data-testid='repository-filter-option']");
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var scope = Assert.Single(state.SelectedRepositoryAliases);

        // When
        await component.ClickAsync(CalendarButton);
        await component.ClickAsync(CalendarButton);

        // Then: each press asked for the one Calendar window, and this window stays as it was.
        component.WaitForAssertion(() => Assert.Equal(["calendar", "calendar"], windows.Focused));
        Assert.All(windows.Opened, opened => Assert.Empty(opened.Query));
        Assert.Empty(component.FindAll("[data-testid='calendar-view'], [data-testid='calendar-surface']"));
        AssertTheBoardStays(component);
        Assert.Equal([scope], state.SelectedRepositoryAliases);
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Calendar_window_opens()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        Assert.Equal("Open the Calendar", component.Find(CalendarButton).GetAttribute("title"));

        windows.SetOpen("calendar", true);

        component.WaitForAssertion(() => Assert.Equal("Show the Calendar window", component.Find(CalendarButton).GetAttribute("title")));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Calendar_window_closes()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("calendar", true);
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        Assert.Equal("Show the Calendar window", component.Find(CalendarButton).GetAttribute("title"));

        windows.SetOpen("calendar", false);

        component.WaitForAssertion(() => Assert.Equal("Open the Calendar", component.Find(CalendarButton).GetAttribute("title")));
    }

    /// <summary>A quiet option that leaves this window, first in its group, and never a toggle or a pop-out.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#shell-header</remarks>
    [Fact]
    public async Task The_calendar_button_is_a_quiet_option_that_is_never_pressed()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("calendar", true);
        await using var harness = CreateHarness();

        var component = RenderBoard(harness, windows);

        var button = component.Find(CalendarButton);
        Assert.Equal("BUTTON", button.TagName);
        Assert.Equal("Calendar", button.TextContent.Trim());
        Assert.Contains("header-group__option--quiet", button.ClassList);
        Assert.NotNull(button.QuerySelector(".header-group__leaves[aria-hidden='true']"));
        Assert.False(button.HasAttribute("aria-pressed"));
        Assert.Null(button.Closest(".header-surface-item"));
        Assert.Empty(component.FindAll("[data-testid='calendar-pop-out']"));
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-events-button-opens-the-events-window</summary>
    [Fact]
    public async Task Pressed_while_the_Events_window_is_open()
    {
        // Given: the main window shows the Board, and its button opened the Events window.
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness(events: true);
        var component = RenderBoard(harness, windows);
        await component.ClickAsync(EventsButton);

        // When
        await component.ClickAsync(EventsButton);

        // Then: each press asked for the one Events window, on no event.
        component.WaitForAssertion(() => Assert.Equal(["events", "events"], windows.Focused));
        Assert.All(windows.Opened, opened => Assert.Empty(opened.Query));
        Assert.Empty(component.FindAll("[data-testid='events-surface']"));
        AssertTheBoardStays(component);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-events-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Events_window_opens()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness(events: true);
        var component = RenderBoard(harness, windows);
        Assert.Equal("Open Events", component.Find(EventsButton).GetAttribute("title"));

        windows.SetOpen("events", true);

        component.WaitForAssertion(() => Assert.Equal("Show the Events window", component.Find(EventsButton).GetAttribute("title")));
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-events-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Events_window_closes()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("events", true);
        await using var harness = CreateHarness(events: true);
        var component = RenderBoard(harness, windows);
        Assert.Equal("Show the Events window", component.Find(EventsButton).GetAttribute("title"));

        windows.SetOpen("events", false);

        component.WaitForAssertion(() => Assert.Equal("Open Events", component.Find(EventsButton).GetAttribute("title")));
    }

    /// <summary>A quiet option that leaves this window, before Devbook, and never a toggle or a pop-out.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#shell-header</remarks>
    [Fact]
    public async Task The_events_button_is_a_quiet_option_that_is_never_pressed()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("events", true);
        await using var harness = CreateHarness(events: true);

        var component = RenderBoard(harness, windows);

        var button = component.Find(EventsButton);
        Assert.Equal("BUTTON", button.TagName);
        Assert.StartsWith("Events", button.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Contains("header-group__option--quiet", button.ClassList);
        Assert.NotNull(button.QuerySelector(".header-group__leaves[aria-hidden='true']"));
        Assert.NotNull(button.QuerySelector("[data-testid='events-feature-status']"));
        Assert.False(button.HasAttribute("aria-pressed"));
        Assert.Null(button.Closest(".header-surface-item"));
        Assert.Empty(component.FindAll("[data-testid='events-pop-out'], [data-testid='events-pane-option']"));
        Assert.Equal(
            [null, "calendar-window-button", "events-window-button", "insights-window-button", "devbook-window-button", "dev-pcs-link"],
            component.Find("[data-testid='window-links']").Children.Select(child => child.GetAttribute("data-testid")));
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-pane-is-withdrawn-while-the-area-is-off</summary>
    [Fact]
    public async Task With_events_off_the_header_has_no_events_button()
    {
        await using var harness = CreateHarness(events: false);

        var component = RenderBoard(harness, new RecordingShellWindows());

        Assert.NotNull(component.Find(DevbookButton));
        Assert.Empty(component.FindAll(EventsButton));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-insights-button-opens-the-insights-window</summary>
    [Fact]
    public async Task Insights_pressed_while_the_main_window_shows_the_Roadmap()
    {
        // Given: the main window on the Roadmap, scoped to a repository.
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        await component.ClickAsync("[data-testid='repository-filter-option']");
        await component.ClickAsync("[data-testid='roadmap-view-option']");
        component.WaitForElement("[data-testid='roadmap-band']");
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var scope = Assert.Single(state.SelectedRepositoryAliases);

        // When
        await component.ClickAsync(InsightsButton);
        await component.ClickAsync(InsightsButton);

        // Then: each press asked for the one Insights window, on no tab, and this window stays as it was.
        component.WaitForAssertion(() => Assert.Equal(["insights", "insights"], windows.Focused));
        Assert.All(windows.Opened, opened => Assert.Empty(opened.Query));
        Assert.Empty(component.FindAll("[data-testid='insights-surface']"));
        Assert.NotEmpty(component.FindAll("[data-testid='workspace'] [data-testid='roadmap-band']"));
        Assert.Equal("true", component.Find("[data-testid='roadmap-view-option']").GetAttribute("aria-pressed"));
        Assert.Equal([scope], state.SelectedRepositoryAliases);
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-insights-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Insights_window_opens()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        Assert.Equal("Open Insights", component.Find(InsightsButton).GetAttribute("title"));

        windows.SetOpen("insights", true);

        component.WaitForAssertion(() => Assert.Equal("Show the Insights window", component.Find(InsightsButton).GetAttribute("title")));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-insights-buttons-tooltip-says-whether-its-window-is-open</summary>
    [Fact]
    public async Task The_Insights_window_closes()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("insights", true);
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        Assert.Equal("Show the Insights window", component.Find(InsightsButton).GetAttribute("title"));

        windows.SetOpen("insights", false);

        component.WaitForAssertion(() => Assert.Equal("Open Insights", component.Find(InsightsButton).GetAttribute("title")));
    }

    /// <summary>A quiet option that leaves this window, and never a toggle or a pop-out.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#shell-header</remarks>
    [Fact]
    public async Task The_insights_button_is_a_quiet_option_that_is_never_pressed()
    {
        var windows = new RecordingShellWindows();
        windows.SetOpen("insights", true);
        await using var harness = CreateHarness();

        var component = RenderBoard(harness, windows);

        var button = component.Find(InsightsButton);
        Assert.Equal("BUTTON", button.TagName);
        Assert.Equal("Insights", button.TextContent.Trim());
        Assert.Contains("header-group__option--quiet", button.ClassList);
        Assert.NotNull(button.QuerySelector(".header-group__leaves[aria-hidden='true']"));
        Assert.Null(button.QuerySelector("svg"));
        Assert.False(button.HasAttribute("aria-pressed"));
        Assert.Null(button.Closest(".header-surface-item"));
        Assert.Empty(component.FindAll("[data-testid='insights-pop-out'], [data-testid='insights-toggle-button']"));
    }

    /// <summary>The ↗ beside the Brain chip leaves the scope as it was, and the chip opens no window.</summary>
    /// <remarks>Rule: .devbook/domain/brain/requirements.md#requirement-the-brain-button-opens-the-brain-window</remarks>
    [Fact]
    public async Task The_Brain_chip_scopes_and_the_arrow_beside_it_opens_the_window()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<IBrainFolderSource>(new BrainFolderSource(() => null));
        var component = RenderBoard(harness, windows);
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        await component.ClickAsync("[data-testid='repository-filter-option']");
        var repository = Assert.Single(state.SelectedRepositoryAliases);

        await component.ClickAsync(BrainButton);

        component.WaitForAssertion(() => Assert.Equal(["brain"], windows.Focused));
        Assert.Equal([repository], state.SelectedRepositoryAliases);
        Assert.Equal("false", component.Find("[data-testid='brain-scope-option']").GetAttribute("aria-pressed"));

        await component.ClickAsync("[data-testid='brain-scope-option']");

        Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases);
        Assert.Equal(["brain"], windows.Focused);
        AssertTheBoardStays(component);
    }

    /// <summary>With nothing scoped and with another surface over the view, both are there,
    /// Devbook named by its word and the Brain's ↗ by what its press does, and neither is a toggle.</summary>
    [Fact]
    public async Task The_devbook_and_brain_buttons_are_always_there_and_never_pressed()
    {
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, new RecordingShellWindows());

        AssertButtons();
        await component.ClickAsync("[data-testid='inbox-pane-option']");
        component.WaitForElement("[data-testid='inbox-surface']");
        AssertButtons();

        void AssertButtons()
        {
            Assert.Equal("Devbook", component.Find(DevbookButton).TextContent.Trim());
            Assert.NotNull(component.Find(DevbookButton).QuerySelector("[aria-hidden='true']"));
            Assert.Equal("Open the Brain", component.Find(BrainButton).GetAttribute("aria-label"));
            Assert.Equal("↗", component.Find(BrainButton).QuerySelector("[aria-hidden='true']")?.TextContent);

            foreach (var selector in new[] { DevbookButton, BrainButton })
            {
                var button = component.Find(selector);
                Assert.Equal("BUTTON", button.TagName);
                Assert.False(button.HasAttribute("aria-pressed"));
                Assert.False(button.HasAttribute("disabled"));
                Assert.Null(button.Closest(".header-surface-item"));
            }

            Assert.Empty(component.FindAll("[data-testid='devbook-pop-out'], [data-testid='brain-pop-out']"));
        }
    }

    /// <summary>The button stays where no Brain is composed, so its press has to answer.</summary>
    [Fact]
    public async Task Pressing_Brain_on_a_host_without_one_says_so_and_opens_no_window()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);

        await component.ClickAsync(BrainButton);

        component.WaitForAssertion(() => Assert.Single(harness.Context.Services.GetRequiredService<ToastChannel>().Visible));
        Assert.Empty(windows.Opened);
        AssertTheBoardStays(component);
    }

    private const string DevbookButton = "[data-testid='devbook-window-button']";

    private const string BrainButton = "[data-testid='brain-window-button']";

    private const string CalendarButton = "[data-testid='calendar-window-button']";
    private const string EventsButton = "[data-testid='events-window-button']";
    private const string InsightsButton = "[data-testid='insights-window-button']";

    /// <summary>Both the tooltip and the accessible name read <paramref name="expected"/>.</summary>
    private static void AssertTheBrainButtonReads(string expected, IRenderedComponent<Home> component)
    {
        var button = component.Find(BrainButton);
        Assert.Equal(expected, button.GetAttribute("title"));
        Assert.Equal(expected, button.GetAttribute("aria-label"));
    }

    private static IRenderedComponent<Home> RenderBoard(Harness harness, RecordingShellWindows windows)
    {
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        harness.Context.Services.AddSingleton<IShellWindows>(windows);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");
        component.Find("[data-testid='board-view-option']").Click();
        component.WaitForElement("[data-testid='task-board']");
        return component;
    }

    private static void AssertTheBoardStays(IRenderedComponent<Home> component)
    {
        Assert.NotEmpty(component.FindAll("[data-testid='workspace'] [data-testid='task-board']"));
        Assert.Equal("true", component.Find("[data-testid='board-view-option']").GetAttribute("aria-pressed"));
        Assert.Empty(component.FindAll("[data-testid='devbook-stack']"));
    }

    /// <summary>Pressing any of the buttons takes the focus out of the open entry, which otherwise
    /// closes it. The stand-in for <c>backlogFocusOutside</c> answers for the pressed control
    /// against the rendered page, so the selectors the pane sends decide.</summary>
    /// <remarks>.devbook/domain/work/requirements.task.md#requirement-tasks-stays-as-it-was-beside-the-devbook-and-the-brain</remarks>
    [Fact]
    public async Task Pressing_a_button_that_opens_a_window_beside_an_open_entry_keeps_it_open()
    {
        await using var harness = CreateHarness(events: true);
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        harness.Context.Services.AddSingleton<IShellWindows>(new RecordingShellWindows());
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");
        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var row = state.Rows[^1];
            state.OnRawTextInput(row, "# Read the task chapter\n`task`\n");
            await state.EndEditAsync(row);
            await state.SelectAsync(row);
        });

        var focused = string.Empty;
        bool FocusIsOutside(JSRuntimeInvocation invocation) =>
            !invocation.Arguments.Cast<string>().Any(selector => component.FindAll(selector).Any(region => region.Matches(focused)));
        harness.Context.JSInterop.Setup<bool>("backlogFocusOutside", FocusIsOutside).SetResult(true);
        harness.Context.JSInterop.Setup<bool>("backlogFocusOutside", invocation => !FocusIsOutside(invocation)).SetResult(false);

        foreach (var button in new[] { DevbookButton, BrainButton, CalendarButton, EventsButton, InsightsButton })
        {
            await FocusOutToAsync(button);
            await component.ClickAsync(button);
            Assert.Equal("Read the task chapter", state.SelectedRow?.PreviewTitle);
        }

        // A header control that opens no window is still leaving the entry.
        await FocusOutToAsync("[data-testid='inbox-pane-option']");
        component.WaitForAssertion(() => Assert.Null(state.SelectedRow));

        Task FocusOutToAsync(string control)
        {
            focused = control;
            // Found on the dispatcher: a re-render between the find and the event makes the handler id stale.
            return component.InvokeAsync(() =>
                component.Find("[data-testid='backlog-pane']").TriggerEventAsync("onfocusout", new FocusEventArgs()));
        }
    }

    /// <summary>A reference opens even with nothing scoped in the header, where this window
    /// has no repository of its own to read. Every press opens one more window, also on a
    /// chapter another window shows.</summary>
    [Fact]
    public async Task Pressing_an_entry_s_devbook_reference_opens_one_more_devbook_window_each_time()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        harness.Context.Services.AddSingleton<IShellWindows>(windows);

        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");

        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var alias = Assert.Single(state.Repositories).Alias;

        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var row = state.Rows[^1];
            state.OnRawTextInput(row, $"# Read the task chapter\n`task` `repo:{alias}`\n\nRead it first.\n");
            await state.EndEditAsync(row);
            await state.SetDevbookReferencesAsync(row, [Reference]);
            await state.SelectAsync(row);
        });

        component.WaitForElement(ReferenceChip);
        await component.ClickAsync(ReferenceChip);
        await component.ClickAsync(ReferenceChip);

        component.WaitForAssertion(() => Assert.Equal(2, windows.Opened.Count));
        Assert.All(windows.Opened, opened =>
        {
            Assert.Equal("devbook", opened.SurfaceId);
            Assert.Equal((alias, Reference), (opened.Query[DevbookSurfaceQuery.Scope], opened.Query[DevbookSurfaceQuery.Chapter]));
        });
        Assert.Empty(windows.Focused);

        // The list stays, and so does its scope.
        Assert.Empty(component.FindAll("[data-testid='devbook-surface']"));
        Assert.NotEmpty(component.FindAll("[data-testid='backlog-pane']"));
        Assert.Empty(state.SelectedRepositoryAliases);
    }

    private const string Reference = ".devbook/domain/tasks/domain.md#task";

    /// <summary>local ADR 0098 §4: read by its older id anywhere but in the stored last screen,
    /// the Factory is a new Devbook window on its tab, which asks for a repository.</summary>
    [Fact]
    public async Task The_older_factory_id_opens_a_devbook_window_on_the_tab_and_leaves_the_board()
    {
        var windows = new RecordingShellWindows();
        await using var harness = CreateHarness();
        var component = RenderBoard(harness, windows);
        harness.Context.Services.SetFactory(true);

        await component.InvokeAsync(() => harness.Context.Services.GetRequiredService<ISurfaceNavigator>().Show("factory"));

        component.WaitForAssertion(() => Assert.Equal("devbook", Assert.Single(windows.Opened).SurfaceId));
        Assert.Equal(new Dictionary<string, string> { ["tab"] = "factory" }, windows.Opened[0].Query);
        AssertTheBoardStays(component);
    }

    private const string ReferenceChip = "[data-testid='entry-devbook-reference'] button.devbook-chip__label";

    private static Harness CreateHarness(bool events = false)
    {
        var temp = new TemporaryDirectory("backlog-home-tests");
        var root = temp.Path;
        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        _ = featureSettings.SetEnabled(TasksFeatures.GitHubIntegration, false);
        _ = featureSettings.SetEnabled("events", events);

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories);
        var configuredRepository = repository with
        {
            CloneDirectory = WriteClone(Path.Combine(root, "clone")),
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHubSettings.SetRepositories([configuredRepository]).Value);

        var gitHub = new GitHubIntegration(gitHubSettings, new StubGitHubClient(), new StubProbe());
        var devbookFolderSource = new DevbookFolderSource(gitHubSettings, store);

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddShellSurfaces();
        context.Services.AddSingleton(new ShellNavigationStore(Path.Combine(root, "shell", "shell-navigation.json")));
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(gitHub)));
        context.Services.AddSingleton<IAppUpdateService, UnsupportedAppUpdateService>();
        context.Services.AddSingleton<IDevbookFolderSource>(devbookFolderSource);
        // The Roadmap module the way a host wires it: a real plan document under the
        // same storage root, so the band draws what was stored rather than a fixture.
        PlanCalls.AddTo(context.Services, sp =>
            TasksTestHost.PlanningFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        // The band gathers an item's linked and tagged work through this port before it
        // opens the editor, so a host that composes the band composes the rollup with it.
        context.Services.AddSingleton<IRoadmapItemRollup>(sp =>
            new Backlog.Modules.Work.FileSystem.RoadmapItemRollupService(
                TasksTestHost.EntriesFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        context.Services.AddSingleton<IImportedPlanSource>(sp =>
            TasksTestHost.ImportedPlansFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapWorkChanges>(TasksTestHost.WorkChanges());
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        context.Services.AddSingleton<IRoadmapActualHours>(new ScriptedActualHours());
        context.Services.AddSingleton<IRoadmapViewPreferences>(new Backlog.Modules.Work.FileSystem.RoadmapViewPreferences(null));
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<Arc42DevbookStore>();
        // Every Devbook panel now renders its selected chapter through the
        // shared editing surface, and that surface writes. A host that composes
        // the pane composes the writer with it.
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        // A chapter the pane opens is drawn with its compare control, which asks
        // the file's history; a stub with none keeps that control out of the way.
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        context.Services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddScoped(sp => TasksTestHost.StateFor(
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            sp.GetRequiredService<GitHubIntegration>(),
            TasksCopilotCli.Unavailable,
            toasts: sp.GetRequiredService<IToastChannel>()));
        // Home answers the Inbox's Capture button through the module's runner and
        // injects it hard, so a host that renders Home composes the module and
        // picks where its sources are kept, the same as the application hosts do.
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton<ICaptureRunLog>(
            new CaptureRunLogStore(Path.Combine(root, "capture", "capture-runs.json")));
        context.Services.AddSingleton<ICaptureTargetLedger>(
            new CaptureTargetLedgerStore(Path.Combine(root, "capture", "capture-targets.json")));
        context.Services.AddCaptureModule();
        InboxTestHost.AddCaptureDelivery(context.Services);

        TasksTestHost.AddToastChannel(context.Services);
        // The Inbox pane the shell now composes: its state over the in-memory
        // module, the same terms as the Tasks state above.
        _ = InboxTestHost.AddInboxState(context.Services);

        return new Harness(temp, context);
    }

    /// <summary>
    /// A clone holding the one chapter these tests open —
    /// <c>.devbook/domain/tasks/domain.md</c>, with its <c>Task</c> chapter — beside
    /// what a pane opens on by itself: instruction files at the root and the
    /// domain folder's context map.
    /// <para>
    /// It used to be this repository's own worktree. The pane then walked the live
    /// <c>.devbook/</c> — close to two hundred chapters — and drew the fifty-kilobyte
    /// tasks chapter on the thread pool with no database to read it from, so under
    /// a loaded suite the first render landed after the wait had given up. The tests
    /// are about the shell following a reference, not about how large this
    /// repository's devbook has grown.
    /// </para>
    /// </summary>
    private static string WriteClone(string clone)
    {
        WriteFile(clone, "AGENTS.md", "# Agents\n\nHow agents work in this repository.\n");
        WriteFile(clone, "CLAUDE.md", "# Claude\n\nRead AGENTS.md first.\n");
        WriteFile(clone, ".devbook/domain/context-map.md", "# Context Map\n\n```meta\nstatus: draft\n```\n\nOne bounded context: tasks.\n");
        WriteFile(
            clone,
            ".devbook/domain/tasks/domain.md",
            "# Tasks\n\n```meta\ntype: domain\nstatus: draft\n```\n\nThe tasks context's model.\n\n"
            + "## Task\n\n```meta\ntype: aggregate\nstatus: draft\n```\n\nA refined, actionable item in the personal backlog.\n");
        return clone;
    }

    private static void WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private sealed record Harness(TemporaryDirectory Temp, BunitContext Context) : IAsyncDisposable
    {
        /// <summary>
        /// Awaited disposal, because the editing surface this harness renders
        /// writes its last pending save on the way out. A synchronous
        /// <c>Dispose</c> hands that save to the renderer's dispatcher and returns
        /// before it lands, so the folder delete that follows could arrive while
        /// the file was still being replaced — a locked temp file on a slow
        /// machine and a green suite on a fast one.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            TestDatabases.Release(Temp.Path);
            Temp.Dispose();
        }
    }
}
