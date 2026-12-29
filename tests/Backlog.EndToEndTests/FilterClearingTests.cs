using System.Threading.Channels;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// The suite's own helpers that clear a filter: on a page that redraws late, on a page without
/// the filter, and as a <see cref="BrainScenario"/> ends. A filter left on hides the entries the
/// next test files.
/// </summary>
[Collection(BrainCollection.Name)]
public sealed class FilterClearingTests
{
    /// <summary>Longer than the second after which <see cref="Interactive.RepeatAsync"/> acts again.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(1.5);

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_scope_cleared_on_a_page_that_redraws_late_stays_cleared()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("late-scope", cancellationToken);
        var desktop = scenario.Desktop;
        await DelayRedrawsAsync(desktop.Page);
        await desktop.ShowTasksAsync();
        await desktop.PressScopeChipAsync(desktop.BrainChip);

        await desktop.ClearScopeAsync();

        await WaitForLateRedrawsAsync(desktop.Page);
        await Expect(PressedScopeChips(desktop)).ToHaveCountAsync(0);
    }

    [Theory(Timeout = 10 * 60 * 1000)]
    [InlineData(1440)]
    [InlineData(800)]
    public async Task Showing_all_tasks_on_a_page_that_redraws_late_leaves_the_plan_rail_unpressed(int width)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("late-rail", cancellationToken);
        var desktop = scenario.Desktop;
        await desktop.Page.SetViewportSizeAsync(width, 900);
        await DelayRedrawsAsync(desktop.Page);

        await desktop.ShowAllTasksAsync();

        await WaitForLateRedrawsAsync(desktop.Page);
        await desktop.Page.GetByTestId("app-update-dialog").GetByRole(AriaRole.Button, new() { Name = "Close update window" }).ClickAsync();
        var now = desktop.Page.GetByTestId("plan-rail-now");
        // Drawn beside the list, or inside the Plan menu when the list is narrow.
        if (await now.CountAsync() == 0) await desktop.Page.GetByTestId("filter-menu-button").ClickAsync();
        await Expect(now).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(desktop.Page.Locator("[data-testid^='plan-rail'][aria-pressed='true']")).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_scenario_that_ends_with_the_brain_pressed_leaves_no_scope_and_the_folder_it_found()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var next = await BrainScenario.OpenAsync("scope-next", cancellationToken);
        await next.UseFolderAsync();
        await using (var ending = await BrainScenario.OpenAsync("scope-ending", cancellationToken))
        {
            await PressBrainInItsOwnFolderAsync(ending);
        }

        await next.ReopenAsync(cancellationToken);
        await ExpectNoScopeAndItsFolderAsync(next);
    }

    /// <summary>A test that runs into its timeout has its token cancelled, and its scenario still
    /// tidies up.</summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_scenario_whose_test_was_cancelled_leaves_no_scope_and_the_folder_it_found()
    {
        using var afterwards = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var next = await BrainScenario.OpenAsync("cancelled-next", TestContext.Current.CancellationToken);
        await next.UseFolderAsync();
        await using (var ending = await BrainScenario.OpenAsync("cancelled-ending", TestContext.Current.CancellationToken))
        {
            await PressBrainInItsOwnFolderAsync(ending);
            TestContext.Current.CancelCurrentTest();
        }

        await next.ReopenAsync(afterwards.Token);
        await ExpectNoScopeAndItsFolderAsync(next);
    }

    private static async Task PressBrainInItsOwnFolderAsync(BrainScenario scenario)
    {
        await scenario.UseFolderAsync();
        await scenario.Desktop.ShowTasksAsync();
        await scenario.Desktop.PressScopeChipAsync(scenario.Desktop.BrainChip);
    }

    private static async Task ExpectNoScopeAndItsFolderAsync(BrainScenario next)
    {
        Assert.Equal(next.Folder, await next.Desktop.BrainFolderAsync());
        await next.Desktop.ShowTasksAsync();
        await Expect(next.Desktop.BrainChip).ToBeVisibleAsync();
        await Expect(PressedScopeChips(next.Desktop)).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task Clearing_the_scope_on_a_page_without_it_fails_naming_it()
    {
        E2EBrowser.SkipUnlessEnabled();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await E2EBrowser.LaunchAsync(playwright);
        var desktop = await DesktopHarness.OpenAsync(browser, AspireAppHost.ForThisWorktree(), TestContext.Current.CancellationToken);

        var failure = await Assert.ThrowsAnyAsync<Exception>(desktop.ClearScopeAsync);

        Assert.Contains("repository-scope", failure.Message, StringComparison.Ordinal);
    }

    private static ILocator PressedScopeChips(DesktopHarness desktop) =>
        desktop.Page.Locator("[data-testid='repository-scope'] [aria-pressed='true']");

    /// <summary>Holds back everything the server sends this page's circuit by <see cref="Late"/>, in
    /// order, so a press takes effect at once and shows late.</summary>
    private static Task DelayRedrawsAsync(IPage page) => page.RouteWebSocketAsync(url => url.Contains("_blazor", StringComparison.Ordinal), socket =>
    {
        var server = socket.ConnectToServer();
        var held = Channel.CreateUnbounded<(DateTime Due, IWebSocketFrame Frame)>();
        // Always the bytes: Playwright also fills Text for a binary frame, and a circuit's message
        // sent on as text ends the connection.
        socket.OnMessage(frame => server.Send(frame.Binary!));
        server.OnMessage(frame => held.Writer.TryWrite((DateTime.UtcNow + Late, frame)));
        _ = DeliverAsync();

        async Task DeliverAsync()
        {
            await foreach (var (due, frame) in held.Reader.ReadAllAsync(TestContext.Current.CancellationToken))
            {
                var wait = due - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                socket.Send(frame.Binary!);
            }
        }
    });

    /// <summary>Presses the footer's version once and waits for its window. The circuit answers in
    /// order, so by then the page shows every earlier press.</summary>
    private static async Task WaitForLateRedrawsAsync(IPage page)
    {
        await page.GetByTestId("app-version").ClickAsync();
        await Expect(page.GetByTestId("app-update-dialog")).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }
}
