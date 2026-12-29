using Backlog.Desktop.UI.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which window a jump lands in (local ADR 0098 §5), asked of the shell's one piece of code for
/// it over a real registry, a real Brain folder source and the shell's own registrations.
/// </summary>
public sealed class ShellWindowJumpsTests
{
    private const string Chapter = ".devbook/architecture/05-building-block-view.md#shell";

    /// <summary>Every surface with a link into a repository, a Devbook window included.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("tasks")]
    [InlineData("atlas")]
    [InlineData("devbook")]
    [InlineData("brain")]
    public async Task A_repository_chapter_opens_one_more_devbook_window_every_time(string? from)
    {
        await using var host = new Host();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(from, "devbook", ("scope", "BACKLOG"), ("chapter", Chapter)));
        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(from, "devbook", ("scope", "BACKLOG"), ("chapter", Chapter)));

        Assert.Equal(2, host.Windows.Opened.Count);
        Assert.All(host.Windows.Opened, opened => Assert.Equal(("devbook", host.Alias, Chapter), (opened.SurfaceId, opened.Query["scope"], opened.Query["chapter"])));
        Assert.Empty(host.Windows.Focused);
    }

    /// <summary>The callers ask for the Devbook on the Brain, since no module may name the
    /// Brain's surface; the Inbox asks for an area.</summary>
    [Theory]
    [InlineData("tasks", "devbook", "work/plan.md")]
    [InlineData("roadmap", "devbook", "work/plan.md")]
    [InlineData("inbox", "devbook", "_inbox/")]
    [InlineData("events", "devbook", "work/plan.md")]
    [InlineData("review", "devbook", "work/plan.md")]
    [InlineData("atlas", "devbook", "work/plan.md")]
    [InlineData("devbook", "devbook", "work/plan.md")]
    [InlineData("notifications", "brain", "work/plan.md")]
    public async Task A_brain_note_opens_in_the_one_brain_window(string from, string surface, string note)
    {
        await using var host = new Host();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(from, surface, ("scope", "brain"), ("chapter", note)));

        Assert.Equal(["brain"], host.Windows.Focused);
        Assert.Equal([new("chapter", note)], Assert.Single(host.Windows.Opened).Query);
    }

    [Theory]
    [InlineData("brain", "brain")]
    [InlineData("tasks", "roadmap")]
    [InlineData("devbook", "tasks")]
    public async Task Any_other_jump_stays_in_its_window(string from, string surface)
    {
        await using var host = new Host();

        Assert.Equal(ShellWindowJump.Here, await host.FollowAsync(from, surface));

        Assert.Empty(host.Windows.Calls);
    }

    /// <summary>local ADR 0098 §4</summary>
    [Theory]
    [InlineData("factory")]
    [InlineData("devbook", "tab=factory")]
    [InlineData("factory", "scope=BACKLOG")]
    public async Task A_tab_asked_for_opens_one_more_devbook_window_on_it(string surface, params string[] asked)
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("factory", true);

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("devbook", surface, [.. asked.Select(pair => (pair.Split('=')[0], pair.Split('=')[1]))]));

        var opened = Assert.Single(host.Windows.Opened);
        Assert.Equal(("devbook", "factory"), (opened.SurfaceId, opened.Query["tab"]));
        Assert.Equal(asked is ["scope=BACKLOG"] ? host.Alias : null, opened.Query.GetValueOrDefault("scope"));
    }

    [Fact]
    public async Task A_chapter_asked_for_with_a_tab_wins()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("factory", true);

        await host.FollowAsync("tasks", "devbook", ("scope", "BACKLOG"), ("chapter", Chapter), ("tab", "factory"));

        Assert.Equal(["chapter", "scope"], Assert.Single(host.Windows.Opened).Query.Keys.Order());
    }

    /// <summary>.devbook/domain/devbook/requirements.md#requirement-a-repository-with-only-a-supplied-tab-opens-in-a-devbook-window</summary>
    [Fact]
    public async Task A_repository_with_only_a_supplied_tab_opens()
    {
        await using var host = new Host();
        host.Services.LeaveNoDevbookFolder();

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("tasks", "devbook", ("scope", host.Alias)));
        _ = host.Features.SetEnabled("factory", true);
        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("tasks", "devbook", ("scope", host.Alias)));
        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("tasks", "factory", ("scope", host.Alias)));

        Assert.Equal([null, "factory"], host.Windows.Opened.Select(opened => opened.Query.GetValueOrDefault("tab")));
    }

    [Fact]
    public async Task A_chapter_of_a_repository_with_only_a_supplied_tab_is_refused()
    {
        await using var host = new Host();
        host.Services.LeaveNoDevbookFolder();
        _ = host.Features.SetEnabled("factory", true);

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("tasks", "devbook", ("scope", host.Alias), ("chapter", Chapter)));

        Assert.Empty(host.Windows.Opened);
    }

    [Fact]
    public async Task The_factory_asked_for_on_the_brain_is_the_brain()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("factory", true);

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("tasks", "factory", ("scope", "brain")));

        Assert.Equal(["brain"], host.Windows.Focused);
        Assert.Empty(Assert.Single(host.Windows.Opened).Query);
    }

    /// <summary>Asked with nothing named, as the header's two buttons ask.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("devbook")]
    public async Task The_devbook_and_the_brain_asked_for_with_nothing_named_open_their_windows_with_nothing_chosen(string? from)
    {
        await using var host = new Host();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(from, "devbook"));
        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(from, "brain"));

        Assert.Equal(["devbook", "brain"], host.Windows.Opened.Select(opened => opened.SurfaceId));
        Assert.All(host.Windows.Opened, opened => Assert.Empty(opened.Query));
        Assert.Equal(["brain"], host.Windows.Focused);
    }

    /// <summary>Scenario: A task's reference to a repository not configured here, and the same for a
    /// Brain that is not there.</summary>
    [Theory]
    [InlineData("elsewhere", "No repository called elsewhere is configured, so this reference cannot be opened.")]
    [InlineData("brain", "The Brain is not available here, so this note cannot be opened.")]
    public async Task What_is_not_available_says_so_and_opens_no_window(string scope, string said)
    {
        await using var host = new Host(brain: false);

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("tasks", "devbook", ("scope", scope), ("chapter", "a.md")));

        Assert.Equal((said, ShellWindowJumps.UnavailableTestId), host.Said);
        Assert.Empty(host.Windows.Calls);
    }

    [Fact]
    public async Task A_Brain_that_is_not_available_says_so_when_no_note_was_named()
    {
        await using var host = new Host(brain: false);

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("tasks", "brain"));

        Assert.Equal(("The Brain is not available here.", ShellWindowJumps.UnavailableTestId), host.Said);
    }

    [Theory]
    [InlineData("backlog", "The Devbook window could not be opened.")]
    [InlineData("brain", "The Brain window could not be opened.")]
    public async Task A_window_that_could_not_be_opened_is_said(string scope, string said)
    {
        await using var host = new Host(opens: false);

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("tasks", "devbook", ("scope", scope), ("chapter", "a.md")));

        Assert.Equal((said, ShellWindowJumps.OpenFailedTestId), host.Said);
    }

    /// <summary>Scenario: Flag on, Flag off, and Atlas already open on another scope — what the
    /// host's windows are asked for.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_brains_atlas_opens_in_one_window_on_the_brain(bool lobesAtlas)
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled(DevbookFeatures.LobesAtlas, lobesAtlas);

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("brain", "atlas"));

        Assert.Equal(["atlas"], host.Windows.FocusedAny);
        Assert.Equal([new("scope", "brain")], Assert.Single(host.Windows.Opened).Query);
        // With the flag off the Atlas always draws the Brain, so there is nothing to turn.
        Assert.Equal([lobesAtlas], host.Windows.Shows);
    }

    /// <summary>A link to the atlas followed elsewhere: the Lobes atlas takes the window it was
    /// followed in, and the Brain's own is only ever in its one window.</summary>
    [Theory]
    [InlineData(true, ShellWindowJump.Here)]
    [InlineData(false, ShellWindowJump.Elsewhere)]
    public async Task An_atlas_asked_for_outside_the_brain_follows_the_flag(bool lobesAtlas, ShellWindowJump lands)
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled(DevbookFeatures.LobesAtlas, lobesAtlas);

        foreach (var from in new[] { null, "devbook" })
        {
            Assert.Equal(lands, await host.FollowAsync(from, "atlas"));
        }

        Assert.Equal(lobesAtlas ? [] : ["atlas", "atlas"], host.Windows.FocusedAny);
        Assert.DoesNotContain(true, host.Windows.Shows);
        Assert.All(host.Windows.Opened, opened => Assert.Equal([new("scope", "brain")], opened.Query));
    }

    [Fact]
    public async Task A_task_followed_from_the_brain_shows_in_the_main_window_and_brings_it_forward()
    {
        await using var host = new Host();
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("brain", "tasks", ("entry", "42")));

        Assert.Equal("42", Assert.Single(host.Asked).Value("entry"));
        Assert.Equal(["main"], host.Windows.Calls);
        Assert.Null(host.Said);
    }

    /// <summary>The Events window is never turned: nothing but the main window is asked for.</summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-the-events-window-stays-on-its-event-after-a-link</remarks>
    [Fact]
    public async Task A_task_followed_from_an_event()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("events", true);
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("events", "tasks", ("entry", "42")));

        var asked = Assert.Single(host.Asked);
        Assert.Equal(("tasks", "42"), (asked.SurfaceId, asked.Value("entry")));
        Assert.Equal(["main"], host.Windows.Calls);
        Assert.Null(host.Said);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-events-window-stays-on-its-event-after-a-link</summary>
    [Fact]
    public async Task A_Talk_note_followed_from_an_event()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("events", true);
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("events", "inbox", ("item", "7")));

        var asked = Assert.Single(host.Asked);
        Assert.Equal(("inbox", "7"), (asked.SurfaceId, asked.Value("item")));
        Assert.Equal(["main"], host.Windows.Calls);
        Assert.Null(host.Said);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-there-is-one-events-window</summary>
    [Fact]
    public async Task Asked_for_again_without_an_event()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("events", true);
        await host.FollowAsync(null, "events", ("event", Techorama));

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(null, "events"));

        Assert.Equal(["events", "events"], host.Windows.Focused);
        Assert.Empty(host.Windows.Opened[^1].Query);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-there-is-one-events-window</summary>
    [Fact]
    public async Task Asked_for_again_on_an_event()
    {
        await using var host = new Host();
        _ = host.Features.SetEnabled("events", true);
        await host.FollowAsync(null, "events", ("event", Techorama));

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("tasks", "events", ("event", NdcOslo)));

        Assert.Equal(["events", "events"], host.Windows.Focused);
        Assert.Equal([new("event", NdcOslo)], host.Windows.Opened[^1].Query);
    }

    /// <summary>Asked for with no query, so the open window keeps the chips pressed in it.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-there-is-one-calendar-window</remarks>
    [Fact]
    public async Task The_Calendar_is_asked_for_again()
    {
        await using var host = new Host();
        await host.FollowAsync(null, "calendar");

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(null, "calendar"));

        Assert.Equal(["calendar", "calendar"], host.Windows.Focused);
        Assert.All(host.Windows.Opened, opened => Assert.Empty(opened.Query));
    }

    /// <summary>The Calendar window is never turned: nothing but the main window is asked for.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-pressing-a-task-opens-it-in-tasks</remarks>
    [Fact]
    public async Task A_task_followed_from_the_calendar_shows_in_the_main_window()
    {
        await using var host = new Host();
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("calendar", "tasks", ("entry", "42")));

        var asked = Assert.Single(host.Asked);
        Assert.Equal(("tasks", "42"), (asked.SurfaceId, asked.Value("entry")));
        Assert.Equal(["main"], host.Windows.Calls);
    }

    /// <summary>Asked for with no query, so the open window keeps its tab and its chips.</summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-there-is-one-insights-window</remarks>
    [Fact]
    public async Task Insights_asked_for_again_is_the_same_window_and_no_tab()
    {
        await using var host = new Host();
        await host.FollowAsync(null, "insights");

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync(null, "insights"));

        Assert.Equal(["insights", "insights"], host.Windows.Focused);
        Assert.All(host.Windows.Opened, opened => Assert.Empty(opened.Query));
    }

    private const string Techorama = "2f7a1f34-5a0f-4d0e-8a6e-6c1f3f1a7b01";
    private const string NdcOslo = "5b0f8f0e-7d5c-4a3e-9a55-0d0f3e3c2b11";

    [Fact]
    public async Task In_a_browser_tab_the_main_window_shows_the_task_and_the_brain_tab_says_so()
    {
        await using var host = new Host(browser: true);
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("brain", "tasks", ("entry", "42")));

        Assert.Single(host.Asked);
        Assert.Empty(host.Windows.Calls);
        Assert.Equal(("Shown in the main window. Switch to it to see it.", ShellWindowJumps.MainWindowTestId), host.Said);
    }

    [Fact]
    public async Task In_a_browser_with_no_main_window_the_brain_tab_says_the_task_was_not_shown()
    {
        await using var host = new Host(browser: true);

        Assert.Equal(ShellWindowJump.Refused, await host.FollowAsync("brain", "tasks", ("entry", "42")));

        Assert.Equal("The main window could not show this.", host.Said?.Message);
    }

    /// <summary>A start at sign-in leaves the main window without a page until it is shown.</summary>
    [Fact]
    public async Task A_main_window_that_has_drawn_nothing_yet_is_shown_first_and_then_shows_the_task()
    {
        await using var host = new Host();

        var following = host.FollowAsync("brain", "tasks", ("entry", "42"));
        Assert.Equal(["main"], host.Windows.Calls);
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await following.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal("42", Assert.Single(host.Asked).Value("entry"));
    }

    /// <summary>The main window shows one surface, so the last press is the one shown, and
    /// the first says nothing went wrong.</summary>
    [Fact]
    public async Task Two_presses_before_the_main_window_has_drawn_show_the_last_and_warn_of_nothing()
    {
        await using var host = new Host();

        var first = host.FollowAsync("brain", "tasks", ("entry", "41"));
        var second = host.FollowAsync("brain", "tasks", ("entry", "42"));
        host.AttachMainWindow();

        Assert.Equal(
            [ShellWindowJump.Elsewhere, ShellWindowJump.Elsewhere],
            await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal("42", Assert.Single(host.Asked).Value("entry"));
        Assert.Null(host.Said);
    }

    /// <param name="reloaded">Whether the tab was loaded anew on Settings, which leaves the page
    /// it showed before attached until the browser's circuit is let go.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_main_window_on_settings_goes_back_to_the_shell_and_shows_the_task(bool reloaded)
    {
        await using var host = new Host(browser: true);
        var shownByTheOldPage = 0;
        if (reloaded)
        {
            host.MainWindow.Attach(_ =>
            {
                shownByTheOldPage++;
                return Task.FromResult(true);
            });
        }

        var wentBack = 0;
        using var settings = host.MainWindow.AttachPage(_ =>
        {
            wentBack++;
            host.AttachMainWindow();
            return Task.CompletedTask;
        });

        Assert.Equal(ShellWindowJump.Elsewhere, await host.FollowAsync("brain", "tasks", ("entry", "42")));

        Assert.Equal((1, 0), (wentBack, shownByTheOldPage));
        Assert.Equal("42", Assert.Single(host.Asked).Value("entry"));
    }

    [Fact]
    public async Task Settings_followed_from_a_window_opens_in_the_main_window_and_brings_it_forward()
    {
        await using var host = new Host();
        host.AttachMainPage();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.ShowSettingsAsync(BrainCard));

        Assert.Equal([BrainCard], host.WentTo);
        Assert.Equal(["main"], host.Windows.Calls);
        Assert.Null(host.Said);
    }

    [Fact]
    public async Task In_a_browser_tab_the_main_window_opens_settings_and_the_pressed_tab_says_so()
    {
        await using var host = new Host(browser: true);
        host.AttachMainPage();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.ShowSettingsAsync(BrainCard));

        Assert.Equal([BrainCard], host.WentTo);
        Assert.Empty(host.Windows.Calls);
        Assert.Equal(("Settings opened in the main window. Switch to it to see it.", ShellWindowJumps.MainWindowTestId), host.Said);
    }

    /// <param name="closed">Whether a main window was there and its page is gone, rather than none
    /// having been there.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_no_main_window_the_pressed_tab_says_settings_could_not_open(bool closed)
    {
        await using var host = new Host(browser: true);
        if (closed) host.MainWindow.AttachPage(_ => throw new ObjectDisposedException("page"));

        Assert.Equal(ShellWindowJump.Refused, await host.ShowSettingsAsync(BrainCard));

        Assert.Equal(("The main window could not open Settings.", ShellWindowJumps.MainWindowTestId), host.Said);
    }

    [Fact]
    public async Task A_main_window_that_has_drawn_nothing_yet_is_shown_first_and_then_opens_settings()
    {
        await using var host = new Host();

        var first = host.ShowSettingsAsync("settings");
        var second = host.ShowSettingsAsync(BrainCard);
        Assert.Equal(["main", "main"], host.Windows.Calls);
        host.AttachMainPage();

        Assert.Equal(
            [ShellWindowJump.Elsewhere, ShellWindowJump.Elsewhere],
            await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal([BrainCard], host.WentTo);
        Assert.Equal(["main", "main"], host.Windows.Calls);
        Assert.Null(host.Said);
    }

    /// <summary>A reloaded tab leaves its old page attached for a while, and a page's shell attaches
    /// after the page.</summary>
    [Fact]
    public async Task The_main_page_attached_last_opens_settings()
    {
        await using var host = new Host();
        var old = new List<string>();
        host.MainWindow.AttachPage(address =>
        {
            old.Add(address);
            return Task.CompletedTask;
        });
        host.AttachMainPage();
        host.AttachMainWindow();

        Assert.Equal(ShellWindowJump.Elsewhere, await host.ShowSettingsAsync(BrainCard));

        Assert.Equal([BrainCard], host.WentTo);
        Assert.Empty(old);
        Assert.Empty(host.Asked);
    }

    private const string BrainCard = "settings/storage#brain-folder";

    private sealed class Host : IAsyncDisposable
    {
        private readonly DevbookPaneBrainHarness _harness = DevbookPaneBrainHarness.Create();
        private readonly ToastChannel _toasts = new();

        /// <param name="brain">Whether a Brain is composed.</param>
        /// <param name="opens">Whether the host manages to open a window.</param>
        /// <param name="browser">Whether the windows are a browser's tabs.</param>
        public Host(bool brain = true, bool opens = true, bool browser = false)
        {
            Windows = new RecordingShellWindows(Task.FromResult(opens)) { CanActivateMainWindow = !browser };
            var services = _harness.Context.Services;
            services.AddShellSurfaces();
            services.AddSingleton<IShellWindows>(Windows);
            services.AddSingleton(MainWindow);
            services.AddSingleton<IToastChannel>(_toasts);
            if (!brain) services.Remove(services.Single(descriptor => descriptor.ServiceType == typeof(IBrainFolderSource)));
        }

        public RecordingShellWindows Windows { get; }

        public MainWindowSurfaces MainWindow { get; } = new();

        public List<SurfaceRequest> Asked { get; } = [];

        public string Alias => _harness.RepositoryAlias;

        public IServiceProvider Services => _harness.Context.Services;

        public AppFeatureSettingsStore Features => (AppFeatureSettingsStore)_harness.Context.Services.GetRequiredService<IAppFeatureSettings>();

        /// <summary>The one toast shown, or null.</summary>
        public (string Message, string? TestId)? Said => _toasts.Visible.Select(toast => ((string, string?)?)(toast.Message, toast.TestId)).SingleOrDefault();

        public void AttachMainWindow() => MainWindow.Attach(request =>
        {
            Asked.Add(request);
            return Task.FromResult(true);
        });

        /// <summary>The addresses the main window's page was sent to.</summary>
        public List<string> WentTo { get; } = [];

        public void AttachMainPage() => MainWindow.AttachPage(address =>
        {
            WentTo.Add(address);
            return Task.CompletedTask;
        });

        public Task<ShellWindowJump> ShowSettingsAsync(string address) =>
            new ShellWindowJumps(_harness.Context.Services).ShowSettingsAsync(address);

        public Task<ShellWindowJump> FollowAsync(string? from, string surfaceId, params (string Key, string Value)[] query) =>
            new ShellWindowJumps(_harness.Context.Services).FollowAsync(
                new SurfaceRequest(surfaceId, query.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)),
                from);

        public async ValueTask DisposeAsync()
        {
            TestDatabases.Release(_harness.Root);
            await _harness.DisposeAsync();
        }
    }
}
