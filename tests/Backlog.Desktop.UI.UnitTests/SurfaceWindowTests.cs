using System.Text.Json;

using Backlog.Desktop.Composition;
using Backlog.Desktop.Composition.Shell;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Calendar;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Calendar.FileSystem;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.UI;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A popped-out window (local ADR 0098 §5, §6 and §9): the slim header over one
/// surface from the catalog, "not available" for an id the catalog does not offer,
/// a jump that switches what the window shows, and Show in main window.
/// <para>
/// Rendered over two surfaces of the test's own rather than the Devbook, so what is
/// asserted is the window and not whatever a real pane needs to draw.
/// </para>
/// </summary>
public sealed class SurfaceWindowTests
{
    private const string WindowKey = "window-1";

    [Fact]
    public async Task The_header_shows_the_surface_title_the_scope_chips_and_show_in_main_window_and_no_ask_ai()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?note=remembered&scope=docs&unregistered=dropped");

        Assert.Equal("Alpha", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
        Assert.Equal(
            ["backlog", "docs"],
            window.FindAll("[data-testid='surface-window-scope-option']").Select(chip => chip.TextContent.Trim()));
        Assert.Single(window.FindAll("[data-testid='surface-window-brain-scope-option']"));
        Assert.Equal("Show in main window", window.Find("[data-testid='surface-window-show-in-main']").TextContent.Trim());

        // No view switch: that is the main window's.
        Assert.Empty(window.FindAll("[data-testid='view-switch']"));

        // The surface, handed only the keys it registered — and the window's scope
        // follows the one the query named.
        var surface = window.Find("[data-testid='alpha-surface'] [data-testid='alpha-body']");
        Assert.Equal("note=remembered;scope=docs", surface.GetAttribute("data-query"));
        Assert.Equal(["docs"], host.Pane.State.SelectedRepositoryAliases);
        Assert.Equal("Alpha", host.Windows.Titles[WindowKey]);
    }

    /// <summary>A window served as a web page — a harness tab, a browser pane — has no
    /// title bar for <c>SetTitle</c>, so the page title names the surface, and follows
    /// a jump to another.</summary>
    [Fact]
    public async Task The_page_title_names_the_surface_and_follows_a_jump()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        Assert.Equal("Alpha - Backlog", PageTitleOf(host, window));

        window.Find("[data-testid='alpha-jump']").Click();

        window.WaitForAssertion(() => Assert.Equal("Beta - Backlog", PageTitleOf(host, window)));
    }

    private static string PageTitleOf(Host host, IRenderedComponent<SurfaceWindow> window)
    {
        var content = window.FindComponent<Microsoft.AspNetCore.Components.Web.PageTitle>().Instance.ChildContent;
        Assert.NotNull(content);
        return host.Pane.Context.Render(content).Markup.Trim();
    }

    [Theory]
    [InlineData("no-such-surface")]
    [InlineData("proposals")]
    public async Task An_id_the_catalog_does_not_offer_shows_not_available_and_opens_no_surface(string surfaceId)
    {
        using var host = await CreateHostAsync();
        var window = host.Render(surfaceId);

        Assert.Equal("This surface is not available.", window.Find("[data-testid='surface-window-unavailable']").TextContent.Trim());
        Assert.Empty(window.FindAll("[data-testid='alpha-body']"));
        Assert.Empty(window.FindAll("[data-testid='beta-body']"));
        Assert.Empty(window.FindAll("[data-testid='surface-window-show-in-main']"));
    }

    [Fact]
    public async Task A_jump_inside_the_window_switches_the_surface_it_shows_and_its_title()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        window.Find("[data-testid='alpha-jump']").Click();

        window.WaitForAssertion(() =>
        {
            Assert.Empty(window.FindAll("[data-testid='alpha-body']"));
            Assert.Equal("item=7", window.Find("[data-testid='beta-surface'] [data-testid='beta-body']").GetAttribute("data-query"));
            Assert.Equal("Beta", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
        });
        Assert.Equal("Beta", host.Windows.Titles[WindowKey]);

        // The main window was not asked: the jump stayed in this window.
        Assert.Empty(host.MainWindowRequests);
    }

    [Fact]
    public async Task A_jump_to_a_surface_the_catalog_cannot_show_in_a_window_goes_to_the_main_window()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("beta");

        window.Find("[data-testid='beta-jump']").Click();

        window.WaitForAssertion(() => Assert.Equal(["tasks"], host.MainWindowRequests.Select(request => request.SurfaceId)));
        Assert.NotEmpty(window.FindAll("[data-testid='beta-body']"));
        Assert.Equal(1, host.Windows.Activations);
    }

    /// <summary>A surface registered as the Brain is draws its title and nothing else in the
    /// header: no scope chips, the Brain's among them, and no Show in main window.</summary>
    [Fact]
    public async Task A_window_without_repository_controls_draws_its_title_alone()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("solo", "?note=kept");

        Assert.Equal("Solo", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
        Assert.Empty(window.FindAll("[data-testid='surface-window-scope-option']"));
        Assert.Empty(window.FindAll("[data-testid='surface-window-brain-scope-option']"));
        Assert.Empty(window.FindAll("[data-testid='surface-window-show-in-main']"));
        Assert.Equal("note=kept", QueryOf(window, "solo"));
        Assert.Equal("Solo", host.Windows.Titles[WindowKey]);
    }

    [Fact]
    public async Task An_address_with_an_older_name_shows_the_surface_that_reads_it()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?note=kept&scope=solo");

        Assert.Equal("note=kept", QueryOf(window, "solo"));
        Assert.Equal(("solo", "note=kept"), host.Windows.LastShowing);
    }

    [Fact]
    public async Task What_the_head_asks_of_an_open_window_shows_in_it()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("solo", "?note=first");

        await host.Windows.Attached[WindowKey](new SurfaceRequest("solo", new Dictionary<string, string> { ["note"] = "second" }));

        window.WaitForAssertion(() => Assert.Equal("note=second", QueryOf(window, "solo")));

        await host.Pane.Context.DisposeComponentsAsync();
        Assert.Empty(host.Windows.Attached);
    }

    [Fact]
    public async Task A_jump_to_a_surface_with_one_window_goes_to_that_window_and_leaves_this_one()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?note=kept");

        await window.InvokeAsync(() => host.Navigator.Show("solo", new Dictionary<string, string> { ["note"] = "asked" }));

        window.WaitForAssertion(() => Assert.Equal(["solo"], host.Windows.Focused));
        Assert.Equal("asked", Assert.Single(host.Windows.Opened).Query["note"]);
        Assert.Equal("note=kept", QueryOf(window, "alpha"));
    }

    [Fact]
    public async Task A_jump_to_a_surface_with_one_window_says_when_that_window_could_not_be_opened()
    {
        using var host = await CreateHostAsync(windowsOpen: false);
        var toasts = new ToastChannel();
        host.Pane.Context.Services.AddSingleton<IToastChannel>(toasts);
        var window = host.Render("alpha", "?note=kept");

        await window.InvokeAsync(() => host.Navigator.Show("solo"));

        window.WaitForAssertion(() => Assert.Equal("The Solo window could not be opened.", Assert.Single(toasts.Visible).Message));
        Assert.Equal("note=kept", QueryOf(window, "alpha"));
    }

    [Fact]
    public async Task A_jump_to_the_single_surface_this_window_shows_stays_in_it()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("solo", "?note=first");

        await window.InvokeAsync(() => host.Navigator.Show("solo", new Dictionary<string, string> { ["note"] = "second" }));

        window.WaitForAssertion(() => Assert.Equal("note=second", QueryOf(window, "solo")));
        Assert.Empty(host.Windows.Opened);
    }

    /// <summary>The window has no way back, so it never turns into another surface.</summary>
    [Fact]
    public async Task A_jump_out_of_a_single_surface_goes_to_the_main_window_and_leaves_this_one()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("solo", "?note=kept");

        await window.InvokeAsync(() => host.Navigator.Show("beta", new Dictionary<string, string> { ["item"] = "7" }));

        window.WaitForAssertion(() => Assert.Equal(1, host.Windows.Activations));
        Assert.Equal("7", Assert.Single(host.MainWindowRequests).Value("item"));
        Assert.Equal("note=kept", QueryOf(window, "solo"));
        Assert.Empty(host.Windows.Opened);
    }

    /// <summary>The Atlas reads no scope from its address, and opens on the one named there.</summary>
    [Fact]
    public async Task An_address_scopes_the_window_of_a_surface_that_reads_no_scope()
    {
        using var host = await CreateHostAsync();

        host.Render("beta", "?scope=brain");

        Assert.True(host.Pane.State.BrainInScope);
        Assert.Equal(("beta", string.Empty), host.Windows.LastShowing);
    }

    [Theory]
    [InlineData("settings", "settings")]
    [InlineData("settings/storage#brain-folder", "settings/storage#brain-folder")]
    [InlineData("settings/repositories", "settings/repositories")]
    [InlineData("/Settings?from=window#top", "Settings?from=window#top")]
    [InlineData("http://localhost/settings/storage#brain-folder", "settings/storage#brain-folder")]
    public async Task Settings_followed_in_a_window_opens_in_the_main_window_and_leaves_this_one(string target, string opened)
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?note=kept");
        var address = host.Address;

        await window.InvokeAsync(() => host.Navigation.NavigateTo(target));

        window.WaitForAssertion(() => Assert.Equal([opened], host.MainWindowAddresses));
        Assert.Equal(1, host.Windows.Activations);
        Assert.Equal(address, host.Address);
        Assert.Equal("note=kept", QueryOf(window, "alpha"));
    }

    [Theory]
    [InlineData("settingsx")]
    [InlineData("window/settings")]
    [InlineData("window/beta?item=7")]
    [InlineData("https://example.com/settings")]
    public async Task Any_other_address_followed_in_a_window_is_left_alone(string target)
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        await window.InvokeAsync(() => host.Navigation.NavigateTo(target));

        Assert.Equal(host.Navigation.ToAbsoluteUri(target).ToString(), host.Address);
        Assert.Empty(host.MainWindowAddresses);
    }

    [Fact]
    public async Task A_closed_window_no_longer_sends_settings_to_the_main_window()
    {
        using var host = await CreateHostAsync();
        host.Render("alpha");
        await host.Pane.Context.DisposeComponentsAsync();

        host.Navigation.NavigateTo("settings");

        Assert.EndsWith("/settings", host.Address, StringComparison.Ordinal);
        Assert.Empty(host.MainWindowAddresses);
    }

    private static string? QueryOf(IRenderedComponent<SurfaceWindow> window, string surfaceId) =>
        window.Find($"[data-testid='{surfaceId}-surface'] [data-testid='{surfaceId}-body']").GetAttribute("data-query");

    [Fact]
    public async Task Show_in_main_window_shows_the_surface_there_and_closes_this_window()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?note=kept");

        window.Find("[data-testid='surface-window-show-in-main']").Click();

        window.WaitForAssertion(() => Assert.Equal([WindowKey], host.Windows.Closed));
        var request = Assert.Single(host.MainWindowRequests);
        Assert.Equal("alpha", request.SurfaceId);
        Assert.Equal("kept", request.Value("note"));
        Assert.Equal(1, host.Windows.Activations);
        // Shown in the main window, not popped out into another one.
        Assert.Empty(host.Windows.Opened);
    }

    /// <summary>
    /// Escape in a popped-out window closes nothing (local ADR 0098 §6): the window
    /// marks no surface for the document-level listener, registers none with it — that
    /// listener is one per WebView, and only the main window's shell owns it — and a
    /// press inside the surface neither closes the window nor asks the main window for
    /// anything, so no other window is touched either.
    /// </summary>
    [Fact]
    public async Task Escape_in_a_popped_out_window_closes_nothing_here_or_in_another_window()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        Assert.Empty(window.FindAll("[data-escape-closes]"));
        // The surface's landmark carries no key handler at all.
        Assert.Throws<MissingEventHandlerException>(() =>
            window.Find("[data-testid='alpha-surface']").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));

        Assert.NotEmpty(window.FindAll("[data-testid='alpha-body']"));
        Assert.Empty(host.Windows.Closed);
        Assert.Empty(host.MainWindowRequests);
        Assert.DoesNotContain(
            host.Pane.Context.RecordedCalls(),
            invocation => invocation.Identifier.StartsWith("backlogTakeoverEscape.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_route_carries_the_surface_and_its_query_there_and_back()
    {
        var path = SurfaceWindowRoute.PathFor("devbook", new Dictionary<string, string>
        {
            ["chapter"] = ".devbook/arc42/adr/0040 a.md#status",
            ["scope"] = "JSdotNet/Backlog",
        });

        Assert.StartsWith("/window/devbook?", path, StringComparison.Ordinal);
        var query = SurfaceWindowRoute.QueryOf("https://0.0.0.1" + path);
        Assert.Equal(".devbook/arc42/adr/0040 a.md#status", query["chapter"]);
        Assert.Equal("JSdotNet/Backlog", query["scope"]);
        Assert.Empty(SurfaceWindowRoute.QueryOf("https://0.0.0.1/window/devbook"));
    }

    [Fact]
    public async Task The_main_window_attached_last_answers_and_a_detached_one_is_not_asked()
    {
        var surfaces = new MainWindowSurfaces();
        var asked = new List<string>();
        using var first = surfaces.Attach(_ => { asked.Add("first"); return Task.FromResult(true); });
        var second = surfaces.Attach(_ => { asked.Add("second"); return Task.FromResult(true); });

        Assert.True(await surfaces.ShowAsync(new SurfaceRequest("alpha", new Dictionary<string, string>())));
        second.Dispose();
        Assert.True(await surfaces.ShowAsync(new SurfaceRequest("alpha", new Dictionary<string, string>())));
        first.Dispose();
        Assert.False(await surfaces.ShowAsync(new SurfaceRequest("alpha", new Dictionary<string, string>())));

        Assert.Equal(["second", "first"], asked);
    }

    /// <summary>
    /// A task written outside this window — the MCP server, or the main window's
    /// list, through the process-wide task notice (local ADR 0098 §7) — reloads the
    /// window's own list, and what the window shows follows.
    /// </summary>
    [Fact]
    public async Task A_task_written_outside_the_window_reloads_its_list_and_the_window_shows_it()
    {
        var signal = new TaskChangeNotice();
        using var host = await CreateHostAsync(signal);
        var elsewhere = host.Pane.EntriesElsewhere(signal);
        var saved = Assert.IsType<Ok<SaveTaskFromText.Response>>((await elsewhere.SaveFromTextAsync(null, "# Named in the main window\n`task` `!ready`\n", 0, cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await host.Pane.State.ReloadFromStoreAsync();

        var window = host.Render("rows");
        Assert.Equal(["Named in the main window"], RowTitles(window));

        // Off the renderer's thread, as a request to the MCP endpoint is.
        var renamed = await Task.Run(() => elsewhere.SaveFromTextAsync(
            saved.Entry.Id, "# Renamed in the main window\n`task` `!ready`\n", 0));
        Assert.IsNotType<Failure>(renamed.Value);

        window.WaitForAssertion(
            () => Assert.Equal(["Renamed in the main window"], RowTitles(window)),
            TimeSpan.FromSeconds(10));
    }

    /// <summary>A popped-out window's Inbox hears an MCP capture as the main
    /// window's does: its own Inbox state reloads, on its own dispatcher.</summary>
    [Fact]
    public async Task An_inbox_capture_made_outside_the_window_reloads_its_inbox()
    {
        using var temp = new TemporaryDirectory("backlog-surface-window-tests");
        using var host = await CreateHostAsync();
        var signal = new InboxChangeNotice();
        host.Pane.Context.Services.AddSingleton<IInboxChangeNotice>(signal);
        host.Pane.Context.Services.AddSingleton(new Backlog.Infrastructure.GitHub.GitHubSettingsStore(
            temp.Combine("github.json")));
        var fake = InboxTestHost.AddInboxState(host.Pane.Context.Services);

        var window = host.Render("rows");
        var inbox = host.Pane.Context.Services.GetRequiredService<InboxDesktopState>();
        await window.InvokeAsync(inbox.ReloadAsync);
        Assert.Empty(inbox.Items);

        await Task.Run(() =>
        {
            fake.Seed("Remind me to call the plumber");
            signal.Raise();
        }, TestContext.Current.CancellationToken);

        window.WaitForAssertion(
            () => Assert.Equal("Remind me to call the plumber", Assert.Single(inbox.Items).Title),
            TimeSpan.FromSeconds(10));
    }

    /// <summary>A window that closed stops listening: a write after it reloads
    /// nothing into the list it held.</summary>
    [Fact]
    public async Task A_closed_window_no_longer_reloads_for_a_write_made_outside_it()
    {
        var signal = new TaskChangeNotice();
        using var host = await CreateHostAsync(signal);
        var elsewhere = host.Pane.EntriesElsewhere(signal);
        var saved = Assert.IsType<Ok<SaveTaskFromText.Response>>((await elsewhere.SaveFromTextAsync(null, "# Named before the window closed\n`task` `!ready`\n", 0, cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await host.Pane.State.ReloadFromStoreAsync();

        host.Render("rows");
        await host.Pane.Context.DisposeComponentsAsync();

        var changed = 0;
        host.Pane.State.Changed += () => Interlocked.Increment(ref changed);

        var renamed = await Task.Run(() => elsewhere.SaveFromTextAsync(
            saved.Entry.Id, "# Renamed after the window closed\n`task` `!ready`\n", 0));
        Assert.IsNotType<Failure>(renamed.Value);

        // Long enough for a reload the dispatcher had queued to land; none should.
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.Equal(0, Volatile.Read(ref changed));
        Assert.Equal("Named before the window closed", Assert.Single(host.Pane.State.Rows).PreviewTitle);
    }

    [Theory]
    [InlineData("tasks")]
    [InlineData("board")]
    public async Task A_sync_cycle_that_applied_a_task_shows_it_in_the_open_window(string surfaceId)
    {
        using var host = await CreateSyncedHostAsync("Pulled while the window was open");
        var window = await RenderListAsync(host, surfaceId);
        Assert.DoesNotContain("Pulled while the window was open", TasksText(window), StringComparison.Ordinal);

        await SyncCycles.RunToLastRaiseAsync(host.Worker());

        Assert.Equal(1, host.Worker().LastSummary?.Applied);
        await WaitForTaskAsync(window, "Pulled while the window was open");
    }

    [Fact]
    public async Task A_sync_cycle_that_applied_a_task_is_read_once_in_the_window_when_an_idle_cycle_ends_before_the_renderer_is_free()
    {
        var calls = new TaskStoreCalls();
        using var host = await CreateSyncedHostAsync("Pulled while the window was busy", calls);
        var window = await RenderListAsync(host, "tasks");
        var reads = CountListReads(calls);

        await using (HeldRenderer.Hold(window))
        {
            await SyncCycles.RunToLastRaiseAsync(host.Worker());
            Assert.Equal(1, host.Worker().LastSummary?.Applied);
            await SyncCycles.RunToLastRaiseAsync(host.Worker());
            Assert.Equal(0, host.Worker().LastSummary?.Applied);
        }

        await WaitForTaskAsync(window, "Pulled while the window was busy");
        await window.InvokeAsync(() => { });
        Assert.Equal(1, reads());
    }

    [Fact]
    public async Task A_sync_cycle_that_applied_a_task_shows_it_in_the_window_while_the_next_cycle_is_in_flight()
    {
        var replica = new OnePullReplica(new TaskItem("Pulled before the next cycle began", string.Empty, EntryType.Task));
        using var host = await CreateSyncedHostAsync(replica);
        var window = await RenderListAsync(host, "tasks");
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var nextCycle = Task.CompletedTask;

        try
        {
            await using (HeldRenderer.Hold(window))
            {
                await SyncCycles.RunToLastRaiseAsync(host.Worker());
                Assert.Equal(1, host.Worker().LastSummary?.Applied);

                replica.BeforeAnswer = () =>
                {
                    asked.TrySetResult();
                    return answer.Task;
                };
                nextCycle = SyncCycles.RunToLastRaiseAsync(host.Worker(), TimeSpan.FromSeconds(30));
                await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }

            await WaitForTaskAsync(window, "Pulled before the next cycle began");
            Assert.True(host.Worker().IsSyncing);
        }
        finally
        {
            answer.TrySetResult();
            await nextCycle;
        }
    }

    [Fact]
    public async Task A_closed_window_reads_nothing_for_a_later_sync_cycle()
    {
        var calls = new TaskStoreCalls();
        using var host = await CreateSyncedHostAsync("Pulled after the window closed", calls);
        var window = await RenderListAsync(host, "tasks");
        await host.Pane.Context.DisposeComponentsAsync();
        var reads = CountListReads(calls);

        await SyncCycles.RunToLastRaiseAsync(host.Worker());
        await window.InvokeAsync(() => { });

        Assert.Equal(1, host.Worker().LastSummary?.Applied);
        Assert.Equal(0, reads());
    }

    [Fact]
    public async Task A_reload_after_a_sync_cycle_that_fails_is_said_in_a_toast()
    {
        var calls = new TaskStoreCalls();
        using var host = await CreateSyncedHostAsync("Pulled but not readable", calls);
        await RenderListAsync(host, "tasks");
        calls.Before = name =>
        {
            if (name == nameof(TaskHandlersDouble.ListAsync)) throw new IOException("The store is gone.");
        };

        await SyncCycles.RunToLastRaiseAsync(host.Worker());

        await Polling.WaitUntilAsync(
            () => Task.FromResult(host.Pane.Toasts.Visible.Any(toast => toast.TestId == "surface-window-reload-failed")),
            () => "The failed reload was never said.");
    }

    /// <summary>A list can fail to reload while the window closes, when the window's services can no
    /// longer be asked for anything.</summary>
    [Fact]
    public async Task A_reload_that_fails_is_still_said_in_a_toast_once_the_windows_services_are_gone()
    {
        var calls = new TaskStoreCalls();
        using var host = await CreateSyncedHostAsync("Pulled but not readable", calls);
        var closing = new ClosingWindow();
        closing.Add<IToastChannel>(host.Pane.Context.Services, host.Pane.Toasts);
        await RenderListAsync(host, "rows");
        var worker = host.Worker();
        calls.Before = name =>
        {
            if (name == nameof(TaskHandlersDouble.ListAsync)) throw new IOException("The store is gone.");
        };

        closing.Close();
        await SyncCycles.RunToLastRaiseAsync(worker);

        await Polling.WaitUntilAsync(
            () => Task.FromResult(host.Pane.Toasts.Visible.Any(toast => toast.TestId == "surface-window-reload-failed")),
            () => "The failed reload was never said.");
        await ClosingWindow.AssertNoRedrawFailedAsync(host.Pane.Context);
    }

    /// <summary>The window can be sent to another surface while it closes. It opens on the scope the
    /// main window last remembered, as it is then.</summary>
    [Fact]
    public async Task Another_surface_still_opens_on_the_remembered_scope_once_the_windows_services_are_gone()
    {
        using var host = await CreateHostAsync();
        var remembered = new ShellNavigationStore(Path.Combine(host.Pane.StorageRoot, "shell", "shell-navigation.json"));
        remembered.SetRepositoryScope(["backlog"]);
        var closing = new ClosingWindow();
        closing.Add<IShellNavigation>(host.Pane.Context.Services, remembered);
        var window = host.Render("alpha");
        Assert.Equal(["backlog"], PressedScopes(window));

        closing.Close();
        remembered.SetRepositoryScope(["docs"]);
        window.Render(parameters => parameters.Add(shown => shown.SurfaceId, "beta"));

        window.WaitForAssertion(() => Assert.Equal(["docs"], PressedScopes(window)));
        Assert.Equal("Beta", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(host.Pane.Context);
    }

    private static string[] PressedScopes(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='surface-window-scope-option'][aria-pressed='true']").Select(chip => chip.TextContent.Trim())];

    [Fact]
    public async Task A_window_opens_in_a_host_whose_sync_cycles_cannot_be_composed()
    {
        using var host = await CreateHostAsync();
        host.Pane.Context.Services.AddSingleton<ITaskSyncCycles>(_ => throw new InvalidOperationException("No sync here."));

        var window = host.Render("alpha");

        Assert.Equal("Alpha", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
    }

    /// <summary>A popped-out window's Sessions list hears a run file written by the
    /// delivery surface's MCP tools, through the one process-wide run signal: the run
    /// appears in place, and the window reads no sessions again for it.</summary>
    [Fact]
    public async Task A_run_written_outside_the_window_shows_in_its_sessions_list()
    {
        using var host = await CreateHostAsync();
        var signal = new DeliveryRunChangeSignal();
        var (sessions, runs) = AddSessions(host, signal, [PoppedRun("run-1")]);

        var window = host.Render("sessions");
        window.WaitForAssertion(
            () => Assert.Equal(["run-1"], RunIds(window)),
            TimeSpan.FromSeconds(10));

        runs.Runs = [PoppedRun("run-2", minutesAgo: 1), PoppedRun("run-1")];
        await Task.Run(signal.Raise, TestContext.Current.CancellationToken);

        window.WaitForAssertion(
            () => Assert.Equal(["run-2", "run-1"], RunIds(window)),
            TimeSpan.FromSeconds(10));
        Assert.Equal(1, sessions.Reads);
    }

    /// <summary>A Sessions window that closed stops listening: a run written after it
    /// reads nothing.</summary>
    [Fact]
    public async Task A_closed_sessions_window_no_longer_reads_for_a_run_written_outside_it()
    {
        using var host = await CreateHostAsync();
        var signal = new DeliveryRunChangeSignal();
        var (sessions, runs) = AddSessions(host, signal, [PoppedRun("run-1")]);

        var window = host.Render("sessions");
        window.WaitForAssertion(
            () => Assert.Equal(["run-1"], RunIds(window)),
            TimeSpan.FromSeconds(10));
        await host.Pane.Context.DisposeComponentsAsync();

        await Task.Run(signal.Raise, TestContext.Current.CancellationToken);

        // Long enough for a read the dispatcher had queued to start; none should.
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.Equal(1, runs.Reads);
        Assert.Equal(1, sessions.Reads);
    }

    private const string PoppedFolder = @"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825";

    private static (StubSessionSource Sessions, PoppedRunSource Runs) AddSessions(Host host, IDeliveryRunChangeSignal signal, IReadOnlyList<DeliveryRun> runs)
    {
        var now = DateTimeOffset.UtcNow;
        var sessions = new StubSessionSource(
        [
            new AgentSession(
                Id: "5905cf2d",
                Kind: AgentSessionKind.Claude,
                EnvironmentId: "tower",
                Environment: "DEV-TOWER",
                Title: "keen-bose-667825",
                WorkingFolder: PoppedFolder,
                Repository: null,
                Branch: "claude/desktop-session-area",
                StartedAt: now.AddHours(-2),
                LastActivityAt: now.AddMinutes(-1),
                State: AgentSessionState.Running,
                TurnCount: 12,
                Origin: AgentSessionOrigin.Local)
        ]);
        var source = new PoppedRunSource(runs);

        var services = host.Pane.Context.Services;
        services.AddSingleton(new ShellSurface("sessions", "Sessions", ShellSurfaceGroup.Takeover, 40, typeof(SessionsSurface)));
        services.AddSingleton<IAgentSessionSource>(sessions);
        services.AddSingleton<IDeliveryRunSource>(source);
        services.AddSingleton(signal);

        return (sessions, source);
    }

    private static DeliveryRun PoppedRun(string id, int minutesAgo = 10)
    {
        var now = DateTimeOffset.UtcNow;

        return new DeliveryRun(
            Id: id,
            Dashboard: "orch-dashboard",
            Worktree: DeliveryRunWorktrees.KeyOf(PoppedFolder)!,
            WorktreeName: "keen-bose-667825",
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            SkillId: "orch-feature",
            Title: "A run",
            Status: "in_progress",
            ChangeKind: "new-functionality",
            References: [],
            StartedAt: now.AddMinutes(-minutesAgo - 5),
            UpdatedAt: now.AddMinutes(-minutesAgo),
            Stages: [],
            TokenUsage: null,
            Context: null,
            InsightsByCategory: [],
            InsightsByServer: []);
    }

    private static string?[] RunIds(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='sessions-run-card'] [data-testid='sessions-run']").Select(line => line.GetAttribute("data-run-id"))];

    private sealed class PoppedRunSource(IReadOnlyList<DeliveryRun> runs) : IDeliveryRunSource
    {
        private int _reads;
        private volatile IReadOnlyList<DeliveryRun> _runs = runs;

        public int Reads => Volatile.Read(ref _reads);

        public IReadOnlyList<DeliveryRun> Runs
        {
            get => _runs;
            set => _runs = value;
        }

        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _reads);

            return Task.FromResult(new DeliveryRunCatalog(_runs, []));
        }
    }

    /// <summary>
    /// Keep on top and Remember this window live in the head's native title bar
    /// (local ADR 0098 §6; <see cref="SurfaceWindowCaption"/> decides them), so the
    /// slim header draws neither, even where the head can do both. What is left reads
    /// title, scope chips, Show in main window.
    /// </summary>
    [Fact]
    public async Task The_header_draws_no_caption_toggle_and_reads_title_scope_chips_then_show_in_main_window()
    {
        using var host = await CreateHostAsync(canRemember: true, canKeepOnTop: true);
        var window = host.Render("alpha");

        var header = window.Find("[data-testid='surface-window-header']");
        Assert.Empty(header.QuerySelectorAll("[data-testid='surface-window-on-top']"));
        Assert.Empty(header.QuerySelectorAll("[data-testid='surface-window-remember']"));
        Assert.Empty(header.QuerySelectorAll("svg.pin-icon, svg.bookmark-icon"));

        Assert.Equal(
            ["surface-window-title", "surface-window-scope", "surface-window-actions"],
            header.Children.Select(Role));
        Assert.Equal(
            ["surface-window-show-in-main"],
            header.QuerySelector(".surface-window__actions")!.Children.Select(child => child.GetAttribute("data-testid")));

        // Drawing nothing, the header changes nothing either.
        Assert.Empty(host.Windows.OnTop);
        Assert.Empty(host.Windows.Remembered);

        static string Role(AngleSharp.Dom.IElement child) =>
            child.GetAttribute("data-testid")
            ?? (child.ClassList.Contains("surface-window__scope") ? "surface-window-scope"
                : child.ClassList.Contains("surface-window__actions") ? "surface-window-actions"
                : child.LocalName);
    }

    /// <summary>
    /// The surface is handed no close of its own (local ADR 0098 §6): the OS close
    /// button closes the window, so a ✕ the surface drew would only repeat it. A
    /// surface that offers a close while it has a delegate therefore draws none here.
    /// </summary>
    [Fact]
    public async Task The_surface_is_handed_no_close_callback_and_draws_no_close_of_its_own()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        Assert.NotEmpty(window.FindAll("[data-testid='alpha-body']"));
        Assert.Empty(window.FindAll("[data-testid='alpha-close']"));

        var parameters = window.FindComponent<DynamicComponent>().Instance.Parameters;
        Assert.NotNull(parameters);
        var close = Assert.IsType<EventCallback>(parameters[ShellSurface.CloseParameter]);
        Assert.False(close.HasDelegate);
    }

    /// <summary>A jump or a chip changes what the window shows, and the window says so,
    /// so a remembered window reopens on what it showed last.</summary>
    [Fact]
    public async Task A_jump_and_a_chip_press_report_what_the_window_shows_now()
    {
        using var host = await CreateHostAsync(canRemember: true);
        var window = host.Render("alpha", "?note=kept");

        Assert.Equal(("alpha", "note=kept"), host.Windows.LastShowing);

        window.FindAll("[data-testid='surface-window-scope-option']")[1].Click();
        Assert.Equal(("alpha", "scope=docs"), host.Windows.LastShowing);

        window.Find("[data-testid='alpha-jump']").Click();
        window.WaitForAssertion(() => Assert.Equal(("beta", "item=7"), host.Windows.LastShowing));
    }

    /// <summary>A demo's window names its repository under a key of its own, not
    /// <c>scope</c>, so a chip pressed there leaves the page, the demo and the place
    /// it shows as they were, and so does what it reports for its next start.</summary>
    [Fact]
    public async Task A_chip_press_in_a_demo_window_keeps_the_demo_it_shows()
    {
        using var host = await CreateHostAsync(canRemember: true);
        host.Pane.Context.Services.AddSingleton(new ShellSurface(
            "demo-keys", "Demo", ShellSurfaceGroup.Takeover, 60, typeof(BetaSurface), QueryKeys: Backlog.Desktop.UI.Devbook.DevbookDemoSurfaceQuery.Keys));
        var window = host.Render("demo-keys", "?repo=backlog&page=tasks%2Ffeatures.md&demo=features.demo.html&place=inbox");
        var opened = host.Windows.LastShowing;
        Assert.Equal("demo-keys", opened?.SurfaceId);

        window.FindAll("[data-testid='surface-window-scope-option']")[1].Click();

        Assert.Equal(opened, host.Windows.LastShowing);
        Assert.DoesNotContain(Backlog.Desktop.UI.Devbook.DevbookSurfaceQuery.Scope, Backlog.Desktop.UI.Devbook.DevbookDemoSurfaceQuery.Keys);
    }

    /// <summary>Show in main window keeps its name when a narrow window hides its words:
    /// the name is on the button, not only in the text the stylesheet may hide.</summary>
    [Fact]
    public async Task Show_in_main_window_is_named_on_the_button_itself()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha");

        Assert.Equal("Show in main window", window.Find("[data-testid='surface-window-show-in-main']").GetAttribute("aria-label"));
    }

    private const string FactoryTab = "#tab-factory";
    private const string FactoryRepository = "[data-testid='factory-repository']";
    private const string OtherRepository = "JSdotNet/lets-bbq";

    /// <summary>local ADR 0098 §9</summary>
    [Fact]
    public async Task A_tab_opens_in_the_scope_given()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);

        var window = devbook.Render("devbook", $"?tab=factory&scope={Uri.EscapeDataString(OtherRepository)}");

        AssertFactoryOf(window, devbook.OtherAlias);
    }

    [Theory]
    [InlineData("nowhere", true)]
    [InlineData("factory", false)]
    public async Task A_tab_nothing_supplies_is_ignored(string tab, bool factoryOn)
    {
        await using var devbook = CreateDevbookWindow(factoryOn);
        var alone = devbook.Render("devbook", "?scope=JSdotNet%2FBacklog");
        var opened = SelectedTab(alone);

        var window = devbook.Render("devbook", $"?tab={tab}&scope=JSdotNet%2FBacklog");

        Assert.Equal(opened, SelectedTab(window));
        Assert.Empty(window.FindAll(FactoryRepository));
    }

    /// <summary>local ADR 0098 §4</summary>
    [Fact]
    public async Task The_older_factory_address_opens_the_tab()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);

        var window = devbook.Render("factory", "?scope=JSdotNet%2FBacklog");

        AssertFactoryOf(window, devbook.Alias);
        Assert.Equal("Devbook", window.Find("[data-testid='surface-window-title']").TextContent);
        Assert.Equal(("devbook", "scope=JSdotNet/Backlog;tab=factory"), devbook.Windows.LastShowing);
    }

    [Fact]
    public async Task The_older_factory_address_is_not_available_while_its_flag_is_off()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: false);

        var window = devbook.Render("factory");

        Assert.NotEmpty(window.FindAll("[data-testid='surface-window-unavailable']"));
        Assert.Null(devbook.Windows.LastShowing);
    }

    /// <summary>local ADR 0098 §4</summary>
    [Fact]
    public async Task An_older_factory_link_on_the_Brain_opens_the_Brain()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);

        var window = devbook.Render("factory", "?scope=brain");

        window.WaitForElement("[data-testid='devbook-brain-badge']");
        Assert.Empty(window.FindAll(FactoryTab));
        Assert.Empty(window.FindAll(FactoryRepository));
    }

    [Fact]
    public async Task A_jump_by_the_older_factory_id_opens_one_more_window_on_the_tab()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("devbook", "?scope=JSdotNet%2FBacklog");
        _ = SelectedTab(window);

        devbook.Context.Services.GetRequiredService<ISurfaceNavigator>()
            .Show("factory", new Dictionary<string, string> { ["scope"] = OtherRepository });

        window.WaitForAssertion(() => Assert.Equal("devbook", Assert.Single(devbook.Windows.Opened).SurfaceId));
        Assert.Equal(new Dictionary<string, string> { ["scope"] = devbook.OtherAlias, ["tab"] = "factory" }, devbook.Windows.Opened[0].Query);
        Assert.Empty(window.FindAll(FactoryRepository));
    }

    [Fact]
    public async Task A_jump_by_the_older_factory_id_goes_to_the_main_window_while_its_flag_is_off()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: false);
        var window = devbook.Render("devbook", "?scope=JSdotNet%2FBacklog");
        var opened = SelectedTab(window);

        devbook.Context.Services.GetRequiredService<ISurfaceNavigator>().Show("factory");

        window.WaitForAssertion(() => Assert.Equal("factory", Assert.Single(devbook.MainWindowRequests).SurfaceId));
        Assert.Equal(opened, SelectedTab(window));
    }

    [Fact]
    public async Task A_scope_press_keeps_the_tab()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("devbook", "?tab=factory&scope=JSdotNet%2FBacklog");
        AssertFactoryOf(window, devbook.Alias);

        await window.InvokeAsync(() => window.FindAll("[data-testid='surface-window-scope-option']")
            .Single(chip => chip.TextContent.Trim() == devbook.OtherAlias).Click());

        AssertFactoryOf(window, devbook.OtherAlias);
        Assert.Equal(("devbook", $"scope={devbook.OtherAlias};tab=factory"), devbook.Windows.LastShowing);
    }

    [Fact]
    public async Task A_scope_press_in_a_window_opened_on_a_chapter_and_a_tab_opens_no_tab()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        // The other repository has folders too, so it has another tab to stay on.
        var settings = devbook.Context.Services.GetRequiredService<GitHubSettingsStore>();
        var backlog = settings.Current.Repositories[0];
        var other = settings.Current.Repositories[1] with { CloneDirectory = backlog.CloneDirectory, DevbookFolders = backlog.DevbookFolders };
        Assert.IsType<Ok>(settings.SetRepositories([backlog, other]).Value);
        var window = devbook.Render("devbook", "?chapter=.arc42%2F01-introduction-and-goals.md&tab=factory&scope=JSdotNet%2FBacklog");
        window.WaitForAssertion(() => Assert.Equal("true", window.Find("#tab-arc42").GetAttribute("aria-selected")));

        await window.InvokeAsync(() => window.FindAll("[data-testid='surface-window-scope-option']")
            .Single(chip => chip.TextContent.Trim() == devbook.OtherAlias).Click());

        window.WaitForAssertion(() => Assert.Equal("true", window.Find("#tab-arc42").GetAttribute("aria-selected")));
        Assert.Empty(window.FindAll(FactoryRepository));
        window.WaitForAssertion(() => Assert.Equal(("devbook", $"chapter=.arc42/01-introduction-and-goals.md;scope={devbook.OtherAlias}"), devbook.Windows.LastShowing));
    }

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public async Task A_tab_the_reader_left_is_not_what_the_window_shows()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("factory", "?scope=JSdotNet%2FBacklog");
        AssertFactoryOf(window, devbook.Alias);

        await window.ClickAsync("#tab-arc42");

        window.WaitForAssertion(() => Assert.Equal(("devbook", "chapter=.arc42/;scope=JSdotNet/Backlog"), devbook.Windows.LastShowing));
    }

    /// <summary>local ADR 0098 §4 and §9</summary>
    [Fact]
    public async Task The_older_factory_address_without_a_repository_asks_for_one_and_then_shows_the_tab()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("factory");
        Assert.NotEmpty(window.FindAll("[data-testid='surface-window-ask']"));
        Assert.Equal(("devbook", "tab=factory"), devbook.Windows.LastShowing);

        await window.InvokeAsync(() => window.FindAll("[data-testid='surface-window-scope-option']")
            .Single(chip => chip.TextContent.Trim() == devbook.OtherAlias).Click());

        AssertFactoryOf(window, devbook.OtherAlias);
        Assert.Equal(("devbook", $"scope={devbook.OtherAlias};tab=factory"), devbook.Windows.LastShowing);
    }

    /// <summary>local ADR 0098 §9</summary>
    [Fact]
    public async Task A_tab_picked_by_hand_stays_when_another_repository_is_picked()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("devbook", "?scope=JSdotNet%2FBacklog");
        _ = SelectedTab(window);
        await window.ClickAsync(FactoryTab);
        AssertFactoryOf(window, devbook.Alias);

        await window.InvokeAsync(() => window.FindAll("[data-testid='surface-window-scope-option']")
            .Single(chip => chip.TextContent.Trim() == devbook.OtherAlias).Click());

        AssertFactoryOf(window, devbook.OtherAlias);
        window.WaitForAssertion(() => Assert.Equal(("devbook", $"scope={devbook.OtherAlias};tab=factory"), devbook.Windows.LastShowing));
    }

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public async Task A_tab_the_reader_picked_is_what_the_window_shows()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("devbook", "?scope=JSdotNet%2FBacklog");
        _ = SelectedTab(window);

        await window.ClickAsync(FactoryTab);

        window.WaitForAssertion(() => Assert.Equal(("devbook", "scope=JSdotNet/Backlog;tab=factory"), devbook.Windows.LastShowing));
    }

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public async Task A_tab_picked_after_the_chapter_the_window_opened_on()
    {
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("devbook", "?chapter=.arc42%2F01-introduction-and-goals.md&scope=JSdotNet%2FBacklog");
        window.WaitForAssertion(() => Assert.Equal("true", window.Find("#tab-arc42").GetAttribute("aria-selected")));

        await window.ClickAsync(FactoryTab);

        AssertFactoryOf(window, devbook.Alias);
        window.WaitForAssertion(() => Assert.Equal(("devbook", "scope=JSdotNet/Backlog;tab=factory"), devbook.Windows.LastShowing));
    }

    /// <summary>The panel, then the selection, then nothing: the title bar closes the window
    /// (.devbook/design/interaction-guidelines.md#map-keys).</summary>
    [Fact]
    public async Task Escape_serves_the_map_and_then_leaves_the_window_as_it_is()
    {
        const string card = "[data-testid='factory-pick-feature-implement']";
        await using var devbook = CreateDevbookWindow(factoryOn: true);
        var window = devbook.Render("factory", "?scope=JSdotNet%2FBacklog");
        window.WaitForElement(card);
        await window.ClickAsync(card);

        await window.KeyDownAsync(card, "Escape");
        window.WaitForElement("[data-testid='factory-panel-expand']");
        Assert.Equal("true", window.Find(card).GetAttribute("aria-pressed"));

        await window.KeyDownAsync(card, "Escape");
        window.WaitForAssertion(() => Assert.Equal("false", window.Find(card).GetAttribute("aria-pressed")));

        await window.KeyDownAsync(card, "Escape");
        AssertFactoryOf(window, devbook.Alias);
    }

    private static void AssertFactoryOf(IRenderedComponent<SurfaceWindow> window, string alias)
    {
        window.WaitForAssertion(() => Assert.Equal(alias, window.Find(FactoryRepository).TextContent));
        Assert.Equal("true", window.Find(FactoryTab).GetAttribute("aria-selected"));
    }

    /// <summary>The tab the Devbook has open, once its menu is there.</summary>
    private static string SelectedTab(IRenderedComponent<SurfaceWindow> window)
    {
        window.WaitForElement(".devbook-menu__item");
        return window.Find(".devbook-stack__nav-item[aria-selected='true']").Id ?? string.Empty;
    }

    /// <summary>Windows on the real Devbook, with the Factory's page supplied, over two
    /// repositories and a Brain.</summary>
    private static DevbookWindow CreateDevbookWindow(bool factoryOn)
    {
        var harness = DevbookPaneBrainHarness.Create();
        var services = harness.Context.Services;
        services.AddShellStorePorts();
        services.AddShellSurfaces();
        _ = services.AddFactoryPage();
        TasksTestHost.AddToastChannel(services);
        services.AddSingleton(new ShellNavigationStore(Path.Combine(harness.Root, "shell", "shell-navigation.json")));
        services.AddScoped(sp => TasksTestHost.StateFor(
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            new GitHubIntegration(sp.GetRequiredService<GitHubSettingsStore>(), new StubGitHubClient(), new StubProbe()),
            toasts: sp.GetRequiredService<IToastChannel>()));
        var windows = new RecordingShellWindows();
        var main = new MainWindowSurfaces();
        var requests = new System.Collections.Concurrent.ConcurrentQueue<SurfaceRequest>();
        main.Attach(request =>
        {
            requests.Enqueue(request);
            return Task.FromResult(true);
        });
        services.AddSingleton<IShellWindows>(windows);
        services.AddSingleton(main);
        services.SetFactory(factoryOn);

        var settings = services.GetRequiredService<GitHubSettingsStore>();
        var (parsed, errors) = GitHubSettings.ParseText(OtherRepository);
        Assert.Empty(errors);
        var other = Assert.Single(parsed);
        Assert.IsType<Ok>(settings.SetRepositories([.. settings.Current.Repositories, other]).Value);

        return new DevbookWindow(harness, windows, requests, other.Alias);
    }

    private sealed class DevbookWindow(
        DevbookPaneBrainHarness harness,
        RecordingShellWindows windows,
        System.Collections.Concurrent.ConcurrentQueue<SurfaceRequest> requests,
        string otherAlias) : IAsyncDisposable
    {
        public BunitContext Context => harness.Context;

        public RecordingShellWindows Windows { get; } = windows;

        public IReadOnlyList<SurfaceRequest> MainWindowRequests => [.. requests];

        public string Alias => harness.RepositoryAlias;

        public string OtherAlias { get; } = otherAlias;

        public IRenderedComponent<SurfaceWindow> Render(string surfaceId, string query = "")
        {
            Context.Services.GetRequiredService<NavigationManager>().NavigateTo($"window/{surfaceId}{query}");
            return Context.Render<SurfaceWindow>(parameters => parameters
                .Add(window => window.SurfaceId, surfaceId)
                .AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, WindowKey));
        }

        public ValueTask DisposeAsync() => harness.DisposeAsync();
    }

    private static readonly MouseEventArgs WithCtrl = new() { CtrlKey = true };

    private static readonly DateOnly CalendarToday = DateOnly.FromDateTime(DateTime.Now);

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-window-has-repository-chips-of-its-own</summary>
    [Fact]
    public async Task A_chip_pressed_in_the_Calendar_window()
    {
        // Given: the main window scoped to backlog and the Calendar window open.
        using var host = await CreateCalendarHostAsync(mainScope: ["backlog"], tasks: [DueToday("Of backlog", "backlog"), DueToday("Of docs", "docs")]);
        var window = host.Render("calendar");
        window.WaitForAssertion(() => Assert.Equal(["Of backlog"], DrawnTasks(window)));

        // When
        Chip(window, "docs").Click();

        // Then
        window.WaitForAssertion(() => Assert.Equal(["Of docs"], DrawnTasks(window)));
        Assert.Equal(["docs"], PressedScopes(window));
        Assert.Equal(["backlog"], MainScope(host));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-window-has-repository-chips-of-its-own</summary>
    [Fact]
    public async Task A_second_chip_with_Ctrl()
    {
        using var host = await CreateCalendarHostAsync(tasks: [DueToday("Of backlog", "backlog"), DueToday("Of docs", "docs"), DueToday("Of nothing", null)]);
        var window = host.Render("calendar", "?scope=docs");
        window.WaitForAssertion(() => Assert.Equal(["Of docs"], DrawnTasks(window)));

        Chip(window, "backlog").Click(WithCtrl);

        window.WaitForAssertion(() => Assert.Equal(["Of backlog", "Of docs"], DrawnTasks(window)));
        // The first chip taken is the anchor, and only beside a second one.
        Assert.Equal("true", Chip(window, "docs").GetAttribute("aria-current"));
        Assert.False(Chip(window, "backlog").HasAttribute("aria-current"));
        Assert.Equal(
            "JSdotNet/Backlog. Click to scope to it alone, Ctrl+click to remove it from the scope",
            Chip(window, "backlog").GetAttribute("title"));
    }

    [Fact]
    public async Task Ctrl_on_a_pressed_chip_of_the_calendar_window_takes_it_out_of_the_scope()
    {
        using var host = await CreateCalendarHostAsync();
        var window = host.Render("calendar", "?scope=docs%2Cbrain");
        Assert.Equal("true", BrainChip(window).GetAttribute("aria-pressed"));

        BrainChip(window).Click(new MouseEventArgs { MetaKey = true });

        Assert.Equal(["docs"], PressedScopes(window));
        Assert.Equal("false", BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal(("calendar", "scope=docs"), host.Windows.LastShowing);
    }

    /// <summary>Only a surface that keeps a scope of its own takes several.</summary>
    [Fact]
    public async Task Ctrl_on_a_chip_of_another_window_scopes_that_one_alone()
    {
        using var host = await CreateHostAsync();
        var window = host.Render("alpha", "?scope=docs");

        Chip(window, "backlog").Click(WithCtrl);

        Assert.Equal(["backlog"], PressedScopes(window));
        Assert.Equal("JSdotNet/Backlog", Chip(window, "backlog").GetAttribute("title"));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-a-remembered-calendar-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task Another_scope_in_the_main_window()
    {
        // Given: two chips pressed in the window, and what it said of them last.
        IReadOnlyDictionary<string, string> remembered;
        using (var before = await CreateCalendarHostAsync())
        {
            var closing = before.Render("calendar");
            Chip(closing, "docs").Click();
            Chip(closing, "backlog").Click(WithCtrl);
            remembered = before.Windows.Reports[^1];
        }

        // When: the app starts again, its main window on Brain.
        using var host = await CreateCalendarHostAsync(mainScope: [BrainScope.Value]);
        var window = host.Render("calendar", ReopenedOn(remembered));

        // Then
        Assert.Equal(["backlog", "docs"], PressedScopes(window).Order(StringComparer.Ordinal));
        Assert.Equal("false", BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal("true", Chip(window, "docs").GetAttribute("aria-current"));
        Assert.Equal([BrainScope.Value], MainScope(host));
    }

    [Theory]
    [InlineData("docs", new[] { "docs" }, "false")]
    [InlineData("brain", new string[0], "true")]
    [InlineData("brain,docs", new[] { "docs" }, "true")]
    public async Task A_remembered_calendar_window_reopens_on_one_chip_on_the_brain_or_on_both(string scope, string[] pressed, string brain)
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["backlog"]);

        var window = host.Render("calendar", ReopenedOn(new Dictionary<string, string> { ["scope"] = scope }));

        Assert.Equal(pressed, PressedScopes(window));
        Assert.Equal(brain, BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal(("calendar", $"scope={scope}"), host.Windows.LastShowing);
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-a-remembered-calendar-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task No_chip_pressed()
    {
        // Given: the one chip pressed in the window let go of.
        IReadOnlyDictionary<string, string> remembered;
        using (var before = await CreateCalendarHostAsync(mainScope: ["docs"]))
        {
            var closing = before.Render("calendar");
            Chip(closing, "docs").Click();
            remembered = before.Windows.Reports[^1];
        }

        // When: the app starts again, its main window on docs.
        using var host = await CreateCalendarHostAsync(mainScope: ["docs"]);
        var window = host.Render("calendar", ReopenedOn(remembered));

        // Then
        Assert.Empty(PressedScopes(window));
        Assert.Equal("false", BrainChip(window).GetAttribute("aria-pressed"));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-a-remembered-calendar-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task A_window_not_remembered()
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["docs"]);

        var window = host.Render("calendar");

        Assert.Equal(["docs"], PressedScopes(window));
        Assert.Equal(("calendar", "scope=docs"), host.Windows.LastShowing);
    }

    /// <summary>Each report is written over what the window is remembered on, so none made while it
    /// opens may name other chips.</summary>
    [Theory]
    [InlineData("docs,backlog")]
    [InlineData("")]
    public async Task Opening_a_remembered_calendar_window_reports_no_other_chips(string scope)
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["backlog"]);

        host.Render("calendar", ReopenedOn(new Dictionary<string, string> { ["scope"] = scope }));

        Assert.NotEmpty(host.Windows.Reports);
        Assert.All(host.Windows.Reports, report => Assert.Equal([new("scope", scope)], report));
    }

    /// <summary>An unreadable registry offers no repository's chip, which is nobody letting go of one.</summary>
    [Fact]
    public async Task An_unreadable_registry_leaves_the_remembered_chips_until_it_reads_again()
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["backlog"]);
        var registry = await File.ReadAllTextAsync(host.Pane.GitHub.Settings.RegistryPath, TestContext.Current.CancellationToken);
        await ReplaceRegistryAsync(host, UnreadableRegistry);

        var window = host.Render("calendar", "?scope=docs");
        await window.InvokeAsync(() => host.Pane.State.SetStatusFilterSuspended(true));
        Assert.Empty(PressedScopes(window));
        Assert.Equal(("calendar", "scope=docs"), host.Windows.LastShowing);

        await ReplaceRegistryAsync(host, registry);
        window.WaitForAssertion(() => Assert.Equal(["docs"], PressedScopes(window)));

        // Lost while the window is open, and read once more.
        await ReplaceRegistryAsync(host, UnreadableRegistry);
        await window.InvokeAsync(() => host.Pane.State.SetStatusFilterSuspended(false));
        window.WaitForAssertion(() => Assert.Empty(PressedScopes(window)));
        await ReplaceRegistryAsync(host, registry);
        window.WaitForAssertion(() => Assert.Equal(["docs"], PressedScopes(window)));
        Assert.All(host.Windows.Reports, report => Assert.Equal([new("scope", "docs")], report));
    }

    /// <summary>The Brain's chip is there whatever the registry says, so a press on it counts, and a
    /// repository only Ctrl was held over stays in the scope.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-remembered-calendar-window-reopens-on-its-own-chips</remarks>
    [Theory]
    [InlineData("docs", false, "brain", new string[0], "true")]
    [InlineData("docs", true, "docs,brain", new[] { "docs" }, "true")]
    [InlineData("brain", false, "", new string[0], "false")]
    [InlineData("docs,brain", true, "docs", new[] { "docs" }, "false")]
    public async Task A_press_on_the_brain_while_the_registry_is_unreadable_is_kept(string scope, bool ctrl, string reported, string[] pressed, string brain)
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["backlog"]);
        var registry = await File.ReadAllTextAsync(host.Pane.GitHub.Settings.RegistryPath, TestContext.Current.CancellationToken);
        var window = host.Render("calendar", ReopenedOn(new Dictionary<string, string> { ["scope"] = scope }));
        await ReplaceRegistryAsync(host, UnreadableRegistry);
        window.WaitForAssertion(() => Assert.Empty(window.FindAll("[data-testid='surface-window-scope-option']")));

        BrainChip(window).Click(ctrl ? WithCtrl : new MouseEventArgs());

        Assert.Equal(("calendar", $"scope={reported}"), host.Windows.LastShowing);

        await ReplaceRegistryAsync(host, registry);

        window.WaitForAssertion(() => Assert.Equal(pressed, PressedScopes(window)));
        window.WaitForAssertion(() => Assert.Equal(brain, BrainChip(window).GetAttribute("aria-pressed")));
        Assert.Equal(("calendar", $"scope={reported}"), host.Windows.LastShowing);
    }

    /// <summary>A window opened while the registry is unreadable has no chip pressed yet, so Ctrl on
    /// the Brain adds it to the scope still to be restored.</summary>
    [Theory]
    [InlineData("?scope=docs")]
    [InlineData("?scope=docs%2Cbrain")]
    [InlineData("")]
    public async Task Ctrl_on_the_brain_in_a_window_opened_without_a_registry_adds_it_to_the_scope_it_opens_on(string query)
    {
        using var host = await CreateCalendarHostAsync(mainScope: ["docs"]);
        var registry = await File.ReadAllTextAsync(host.Pane.GitHub.Settings.RegistryPath, TestContext.Current.CancellationToken);
        await ReplaceRegistryAsync(host, UnreadableRegistry);
        var window = host.Render("calendar", query);

        BrainChip(window).Click(WithCtrl);
        await ReplaceRegistryAsync(host, registry);

        window.WaitForAssertion(() => Assert.Equal(["docs"], PressedScopes(window)));
        Assert.Equal("true", BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal(("calendar", "scope=docs,brain"), host.Windows.LastShowing);
    }

    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-the-calendar-window-has-repository-chips-of-its-own</remarks>
    [Fact]
    public async Task Archiving_the_scoped_repository_leaves_the_calendar_window_on_every_repository()
    {
        using var host = await CreateCalendarHostAsync(tasks: [DueToday("Of backlog", "backlog"), DueToday("Of docs", "docs")]);
        var window = host.Render("calendar", "?scope=docs");
        window.WaitForAssertion(() => Assert.Equal(["Of docs"], DrawnTasks(window)));

        Assert.IsType<Ok>(host.Pane.GitHub.Settings.SetRepositoryArchived("docs", archived: true).Value);

        window.WaitForAssertion(() => Assert.Equal(["Of backlog"], DrawnTasks(window)));
        Assert.Empty(PressedScopes(window));
        Assert.Equal(("calendar", "scope="), host.Windows.LastShowing);
    }

    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-the-calendar-window-has-repository-chips-of-its-own</remarks>
    [Fact]
    public async Task Relabelling_the_scoped_repository_keeps_the_calendar_window_on_it()
    {
        using var host = await CreateCalendarHostAsync(tasks: [DueToday("Of backlog", "backlog"), DueToday("Of docs", "JSdotNet/Docs")]);
        var window = host.Render("calendar", "?scope=docs");
        window.WaitForAssertion(() => Assert.Equal(["Of docs"], DrawnTasks(window)));

        var settings = host.Pane.GitHub.Settings;
        Assert.IsType<Ok>(settings.SetRepositories(settings.Current.Repositories
            .Select(repository => repository.Alias == "docs" ? repository with { Alias = "handbook" } : repository)).Value);

        window.WaitForAssertion(() => Assert.Equal(["handbook"], PressedScopes(window)));
        window.WaitForAssertion(() => Assert.Equal(["Of docs"], DrawnTasks(window)));
        Assert.Equal(("calendar", "scope=handbook"), host.Windows.LastShowing);
    }

    private const string UnreadableRegistry = "{ not json";

    private static async Task ReplaceRegistryAsync(Host host, string content)
    {
        var settings = host.Pane.GitHub.Settings;
        await File.WriteAllTextAsync(settings.RegistryPath, content, TestContext.Current.CancellationToken);
        settings.Reload();
    }

    /// <summary>An alias may hold what separates the members, and may be the word that names the
    /// Brain, which has no alias.</summary>
    [Theory]
    [InlineData("docs, old", BrainScope.Value, "100% & more")]
    [InlineData("brain")]
    [InlineData(BrainScope.Value, "brain")]
    [InlineData("%62rain", "brainstorm")]
    public void A_scope_of_several_reads_back_as_it_was_written(params string[] members)
    {
        var query = SurfaceWindowRoute.QueryOf(SurfaceWindowRoute.PathFor(
            "calendar", new Dictionary<string, string> { [SurfaceWindowRoute.ScopeKey] = SurfaceWindowRoute.ScopeOf(members) }));

        Assert.Equal(members, SurfaceWindowRoute.ScopeMembers(query[SurfaceWindowRoute.ScopeKey]));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-pressing-a-task-opens-it-in-tasks</summary>
    [Fact]
    public async Task Pressing_a_calendar_chip_asks_the_main_window_for_the_task_and_keeps_the_calendar()
    {
        using var host = await CreateCalendarHostAsync(tasks: [DueToday("Refactor sync", "backlog")]);
        var entry = Assert.Single(host.Pane.State.Rows).TaskId;
        var window = host.Render("calendar");

        window.WaitForElement("[data-testid='task-calendar'] [data-calendar-task]").Click();

        window.WaitForAssertion(() => Assert.Equal(1, host.Windows.Activations));
        var asked = Assert.Single(host.MainWindowRequests);
        Assert.Equal(("tasks", entry), (asked.SurfaceId, asked.Value("entry")));
        Assert.Equal(["Refactor sync"], DrawnTasks(window));
        Assert.Empty(host.Windows.Opened);
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-the-calendar-offers-no-github-check-on-tasks</summary>
    [Fact]
    public async Task The_calendar_windows_header_has_its_title_and_chips_and_no_action()
    {
        using var host = await CreateCalendarHostAsync();

        var window = host.Render("calendar");

        Assert.Equal("Calendar", window.Find("[data-testid='surface-window-title']").TextContent.Trim());
        Assert.NotEmpty(window.FindAll("[data-testid='surface-window-scope-option']"));
        Assert.Empty(window.FindAll(".surface-window__actions > *"));
        Assert.Empty(window.FindAll("[data-testid='github-sync-button']"));
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-no-tasks-filter-narrows-the-calendar</summary>
    [Fact]
    public async Task A_tasks_type_filter_does_not_narrow_the_calendar()
    {
        using var host = await CreateCalendarHostAsync(tasks: [DueToday("A prompt", null, "prompt"), DueToday("A task", null)]);
        host.Pane.State.SetTypeFilter(EntryType.Prompt);

        var window = host.Render("calendar");

        window.WaitForAssertion(() => Assert.Equal(["A prompt", "A task"], DrawnTasks(window)));
        Assert.Empty(window.FindAll(".filter-bar"));
    }

    /// <summary>The range is remembered on this device, and Month again takes the key back out.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-the-range-is-a-month-or-a-week-and-is-remembered</remarks>
    [Fact]
    public async Task The_calendar_range_is_remembered_and_a_fresh_window_opens_on_it()
    {
        using var temp = new TemporaryDirectory("backlog-calendar-window-tests");
        var path = temp.Combine("shell", "shell-navigation.json");
        using (var before = await CreateCalendarHostAsync(new ShellNavigationStore(path)))
        {
            before.Render("calendar").WaitForElement("[data-testid='task-calendar-range-week']").Click();
        }

        var monday = CalendarToday.AddDays(-(((int)CalendarToday.DayOfWeek + 6) % 7));
        using var host = await CreateCalendarHostAsync(new ShellNavigationStore(path));
        var window = host.Render("calendar");

        window.WaitForAssertion(() =>
        {
            Assert.Equal("true", window.Find("[data-testid='task-calendar-range-week']").GetAttribute("aria-pressed"));
            Assert.Equal(7, window.FindAll("[data-testid='task-calendar'] [data-calendar-day]").Count);
            Assert.NotEmpty(window.FindAll($"[data-calendar-day='{monday:yyyy-MM-dd}']"));
        });

        window.Find("[data-testid='task-calendar-range-month']").Click();
        Assert.DoesNotContain("calendarRange", ShellNavigationStoreTests.Written(path), StringComparison.Ordinal);
    }

    /// <summary>The main view the file names is read as Tasks; the Calendar's own keys keep their
    /// names and values.</summary>
    /// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-the-calendar-keeps-only-its-range-and-choices</remarks>
    [Fact]
    public async Task A_shell_navigation_file_from_before_the_window_opens_the_calendar_on_its_range_and_choices()
    {
        using var temp = new TemporaryDirectory("backlog-calendar-window-tests");
        var path = temp.Combine("shell", "shell-navigation.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, """
            {"lastSurface":"Workspace","lastView":"calendar","calendarRange":"Week","calendarPlansShown":true,"calendarEventsShown":true}
            """, TestContext.Current.CancellationToken);
        using var host = await CreateCalendarHostAsync(new ShellNavigationStore(path), tasks: [DueToday("Ship the calendar", "backlog")]);
        host.Pane.Context.Services.AddSingleton<ICalendarPlanReads>(new FakeCalendarPlans(CalendarToday));
        host.Pane.Context.Services.AddSingleton<ICalendarEventReads>(new FakeCalendarEvents(CalendarToday));

        var window = host.Render("calendar");

        window.WaitForAssertion(() =>
        {
            Assert.Equal("true", window.Find("[data-testid='task-calendar-range-week']").GetAttribute("aria-pressed"));
            Assert.True(window.Find("[data-testid='task-calendar-show-plans'] input").HasAttribute("checked"));
            Assert.NotEmpty(window.FindAll($"[data-testid='task-calendar-plan-{FakeCalendarPlans.PlanId:N}']"));
            Assert.True(window.Find("[data-testid='task-calendar-show-events'] input").HasAttribute("checked"));
            // No calendarTasksShown in the file: the tasks are drawn (local ADR 0099 §4).
            Assert.True(window.Find("[data-testid='task-calendar-show-tasks'] input").HasAttribute("checked"));
            Assert.Equal(["Ship the calendar"], DrawnTasks(window));
        });

        var navigation = host.Pane.Context.Services.GetRequiredService<ShellNavigationStore>();
        navigation.SetCalendarTasksShown(false);
        using var written = JsonDocument.Parse(ShellNavigationStoreTests.Written(path));
        Assert.Equal("tasks", written.RootElement.GetProperty("lastView").GetString());
        Assert.Equal("Week", written.RootElement.GetProperty("calendarRange").GetString());
        Assert.True(written.RootElement.GetProperty("calendarPlansShown").GetBoolean());
        Assert.True(written.RootElement.GetProperty("calendarEventsShown").GetBoolean());
        Assert.False(written.RootElement.GetProperty("calendarTasksShown").GetBoolean());
    }

    /// <summary>A host with the Calendar's own surface, drawing the tasks of the host's store as the
    /// app composes it, whose main window last held <paramref name="mainScope"/>.</summary>
    private static async Task<Host> CreateCalendarHostAsync(
        ShellNavigationStore? navigation = null, string[]? mainScope = null, string[]? tasks = null)
    {
        var host = await CreateHostAsync(canRemember: true);
        foreach (var task in tasks ?? []) await host.Pane.WriteEntryAsync(task);

        navigation ??= new ShellNavigationStore(Path.Combine(host.Pane.StorageRoot, "shell", "shell-navigation.json"));
        if (mainScope is not null) navigation.SetRepositoryScope(mainScope);

        var services = host.Pane.Context.Services;
        services.AddSingleton(navigation);
        services.AddSingleton<IShellNavigation>(navigation);
        services.AddSingleton<IShownRepositories>(new GitHubShownRepositories(host.Pane.GitHub.Settings));
        services.AddCalendarSurface();
        services.AddCalendarModule();
        services.AddSingleton<ICalendarTaskReads>(new TasksCalendarTasks(host.Pane.EntriesElsewhere()));
        services.AddSingleton<ICalendarWindowScope>(new ShellCalendarWindowScope(host.Pane.State));
        services.AddSingleton<ICalendarViewPreferences>(new ShellCalendarViewPreferences(navigation));
        return host;
    }

    private static string DueToday(string title, string? repository, string type = "task") =>
        $"# {title}\n`{type}` `!ready` `due:{CalendarToday:yyyy-MM-dd}`{(repository is null ? "" : $" `repo:{repository}`")}\n";

    private static string[] DrawnTasks(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='task-calendar'] [data-calendar-task]").Select(chip => chip.TextContent.Trim()).Order(StringComparer.Ordinal)];

    private static AngleSharp.Dom.IElement Chip(IRenderedComponent<SurfaceWindow> window, string alias) =>
        window.FindAll("[data-testid='surface-window-scope-option']").Single(chip => chip.TextContent.Trim() == alias);

    private static AngleSharp.Dom.IElement BrainChip(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='surface-window-brain-scope-option']");

    private static string[] MainScope(Host host) =>
        [.. host.Pane.Context.Services.GetRequiredService<ShellNavigationStore>().RepositoryScope];

    /// <summary>The address query the head reopens a window remembered on <paramref name="query"/> at.</summary>
    private static string ReopenedOn(IReadOnlyDictionary<string, string> query) =>
        SurfaceWindowRoute.PathFor("calendar", query)["/window/calendar".Length..];

    private static string[] RowTitles(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='rows-surface'] [data-testid='rows-row']").Select(row => row.TextContent.Trim())];

    private static string TasksText(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='backlog-pane']").TextContent;

    private static Task WaitForTaskAsync(IRenderedComponent<SurfaceWindow> window, string title) =>
        Polling.WaitUntilAsync(
            () => window.InvokeAsync(() => TasksText(window).Contains(title, StringComparison.Ordinal)),
            () => $"The window never showed \"{title}\".");

    /// <summary>The window on the whole list: Tasks opens on its Now filter, which leaves out an
    /// entry in no plan.</summary>
    private static async Task<IRenderedComponent<SurfaceWindow>> RenderListAsync(Host host, string surfaceId)
    {
        var window = host.Render(surfaceId);
        await window.InvokeAsync(() => host.Pane.State.SetNowAcrossPlansFilter(false));
        return window;
    }

    /// <summary>How often the list is read from here on.</summary>
    private static Func<int> CountListReads(TaskStoreCalls calls)
    {
        var reads = 0;
        calls.Before = name =>
        {
            if (name == nameof(TaskHandlersDouble.ListAsync)) Interlocked.Increment(ref reads);
        };
        return () => Volatile.Read(ref reads);
    }

    private static Task<Host> CreateSyncedHostAsync(string pulledTitle, TaskStoreCalls? storeCalls = null) =>
        CreateSyncedHostAsync(new OnePullReplica(new TaskItem(pulledTitle, string.Empty, EntryType.Task)), storeCalls);

    /// <summary>A host with the real Tasks and Board surfaces, whose folder the real sync worker
    /// writes what <paramref name="replica"/> hands it to.</summary>
    private static async Task<Host> CreateSyncedHostAsync(OnePullReplica replica, TaskStoreCalls? storeCalls = null)
    {
        var host = await CreateHostAsync(new TaskChangeNotice(), storeCalls: storeCalls);
        var root = host.Pane.StorageRoot;
        _ = host.Pane.Features.SetEnabled(SyncFeatures.Sync, true);
        host.Pane.Context.Services.AddTasksSurfaces();
        host.Pane.Context.Services.AddTaskSyncOver(
            replica, new WorkspaceSettingsStore(root, Path.Combine(root, "elsewhere.json")), host.Pane.Features);
        return host;
    }

    private static async Task<Host> CreateHostAsync(TaskChangeNotice? taskWrites = null, bool canRemember = false, bool canKeepOnTop = false, bool windowsOpen = true, TaskStoreCalls? storeCalls = null)
    {
        var pane = await TasksPaneHost.CreateAsync(
            roadmapTags: null,
            ["backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs"],
            storeCalls: storeCalls,
            taskWrites: taskWrites);
        var windows = new RecordingShellWindows(Task.FromResult(windowsOpen)) { CanRemember = canRemember, CanKeepOnTop = canKeepOnTop };
        var main = new MainWindowSurfaces();
        var addresses = new System.Collections.Concurrent.ConcurrentQueue<string>();
        main.AttachPage(address =>
        {
            addresses.Enqueue(address);
            return Task.CompletedTask;
        });
        var requests = new List<SurfaceRequest>();
        main.Attach(request =>
        {
            lock (requests) requests.Add(request);
            return Task.FromResult(true);
        });

        var services = pane.Context.Services;
        services.AddSingleton(new ShellSurface("alpha", "Alpha", ShellSurfaceGroup.Takeover, 10, typeof(AlphaSurface), QueryKeys: ["note", "scope"]));
        services.AddSingleton(new ShellSurface("beta", "Beta", ShellSurfaceGroup.Takeover, 20, typeof(BetaSurface), QueryKeys: ["item"]));
        services.AddSingleton(new ShellSurface("rows", "Rows", ShellSurfaceGroup.Takeover, 30, typeof(RowsSurface)));
        // Registered as the Brain is, and reading an older name as the Brain does.
        services.AddSingleton(new ShellSurface("solo", "Solo", ShellSurfaceGroup.Takeover, 25, typeof(SoloSurface), QueryKeys: ["note"])
        {
            Window = new ShellSurfaceWindow(Single: true, RepositoryChips: false, ShowInMainWindow: false),
        });
        services.AddSingleton(new OlderSurfaceId("alpha", "solo", new Dictionary<string, string>())
        {
            Asked = new Dictionary<string, string> { ["scope"] = "solo" },
        });
        services.AddSingleton<ISurfaceCatalog, SurfaceCatalog>();
        services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
        services.AddSingleton<IShellWindows>(windows);
        services.AddSingleton(main);

        return new Host(pane, windows, requests, addresses);
    }

    private sealed class Host(TasksPaneHost pane, RecordingShellWindows windows, List<SurfaceRequest> requests, System.Collections.Concurrent.ConcurrentQueue<string> addresses) : IDisposable
    {
        public TasksPaneHost Pane { get; } = pane;

        public RecordingShellWindows Windows { get; } = windows;

        public ISurfaceNavigator Navigator => Pane.Context.Services.GetRequiredService<ISurfaceNavigator>();

        public IReadOnlyList<SurfaceRequest> MainWindowRequests
        {
            get
            {
                lock (requests) return [.. requests];
            }
        }

        public TaskSyncWorker Worker() => Pane.Context.Services.GetRequiredService<TaskSyncWorker>();

        /// <summary>The addresses the main window was sent to.</summary>
        public IReadOnlyList<string> MainWindowAddresses => [.. addresses];

        public NavigationManager Navigation => Pane.Context.Services.GetRequiredService<NavigationManager>();

        /// <summary>The address of the window itself.</summary>
        public string Address => Navigation.Uri;

        public IRenderedComponent<SurfaceWindow> Render(string surfaceId, string query = "", string? windowKey = WindowKey)
        {
            Navigation.NavigateTo($"window/{surfaceId}{query}");
            return Pane.Context.Render<SurfaceWindow>(parameters =>
            {
                parameters.Add(window => window.SurfaceId, surfaceId);
                if (windowKey is not null) parameters.AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, windowKey);
            });
        }

        public void Dispose() => Pane.Dispose();
    }

    /// <summary>A surface that draws the query it was handed, jumps to
    /// <see cref="JumpTo"/> on its button, and offers a close of its own only while it
    /// was handed a close to call, as the module panes do.</summary>
    private abstract class TestSurface : ComponentBase
    {
        [Inject]
        private ISurfaceNavigator Navigator { get; set; } = default!;

        [Parameter]
        public IReadOnlyDictionary<string, string>? Query { get; set; }

        [Parameter]
        public EventCallback OnClose { get; set; }

        protected abstract string Id { get; }

        protected abstract (string SurfaceId, Dictionary<string, string> Query) JumpTo { get; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "data-testid", $"{Id}-body");
            builder.AddAttribute(2, "data-query", string.Join(';', (Query ?? new Dictionary<string, string>())
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}")));
            builder.OpenElement(3, "button");
            builder.AddAttribute(4, "data-testid", $"{Id}-jump");
            builder.AddAttribute(5, "onclick", EventCallback.Factory.Create(this, () => Navigator.Show(JumpTo.SurfaceId, JumpTo.Query)));
            builder.AddContent(6, "Jump");
            builder.CloseElement();
            if (OnClose.HasDelegate)
            {
                builder.OpenElement(7, "button");
                builder.AddAttribute(8, "data-testid", $"{Id}-close");
                builder.AddAttribute(9, "onclick", OnClose);
                builder.AddContent(10, "✕");
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    private sealed class AlphaSurface : TestSurface
    {
        protected override string Id => "alpha";

        protected override (string SurfaceId, Dictionary<string, string> Query) JumpTo =>
            ("beta", new Dictionary<string, string>(StringComparer.Ordinal) { ["item"] = "7" });
    }

    private sealed class SoloSurface : TestSurface
    {
        protected override string Id => "solo";

        protected override (string SurfaceId, Dictionary<string, string> Query) JumpTo => ("beta", []);
    }

    private sealed class BetaSurface : TestSurface
    {
        protected override string Id => "beta";

        // Not in this test's catalog, so this window cannot show it itself.
        protected override (string SurfaceId, Dictionary<string, string> Query) JumpTo =>
            ("tasks", new Dictionary<string, string>(StringComparer.Ordinal) { ["entry"] = "42" });
    }

    /// <summary>A surface that draws the titles of the window's list, as Tasks,
    /// Board, Calendar and Roadmap draw from it. It listens to nothing itself: what
    /// it shows changes only when the window renders it again.</summary>
    private sealed class RowsSurface : ComponentBase
    {
        [Inject]
        private TasksDesktopState State { get; set; } = default!;

        [Parameter]
        public IReadOnlyDictionary<string, string>? Query { get; set; }

        [Parameter]
        public EventCallback OnClose { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "ul");
            foreach (var row in State.Rows)
            {
                builder.OpenElement(1, "li");
                builder.AddAttribute(2, "data-testid", "rows-row");
                builder.AddContent(3, row.PreviewTitle);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }
}
