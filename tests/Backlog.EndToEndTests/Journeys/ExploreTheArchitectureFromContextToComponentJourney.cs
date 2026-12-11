using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/devbook/scenarios.md#explore-the-architecture-from-context-to-component</c>:
/// a reader walks <c>backlog</c>'s C4 model from the system context into one
/// container's components and back.
///
/// <para>The model is the one this worktree's devbook carries: the system
/// <c>backlog</c> is named Prompt Backlog, its container <c>backlog_desktop</c> Desktop App.
/// A card of the picture is a <c>g.node</c> whose id ends in its alias; the view
/// marks the selected one <c>aria-pressed</c>. The walk changes nothing it has to
/// put back.</para>
/// </summary>
[Journey(".devbook/domain/devbook/scenarios.md#explore-the-architecture-from-context-to-component", "2ca0edd4")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed class ExploreTheArchitectureFromContextToComponentJourney
{
    private const string Alias = "backlog";

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Explore_the_architecture_from_context_to_component()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("BACKLOG_E2E") == "1",
            "Browser end-to-end tests run against a running AppHost; set BACKLOG_E2E=1 to run them (tests/Backlog.EndToEndTests/README.md).");

        var cancellationToken = TestContext.Current.CancellationToken;
        var appHost = AspireAppHost.ForThisWorktree();
        await appHost.WaitHealthyAsync(DesktopHarness.Resource, TimeSpan.FromMinutes(10), cancellationToken);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("BACKLOG_E2E_HEADED") != "1",
            Channel = Environment.GetEnvironmentVariable("BACKLOG_E2E_BROWSER_CHANNEL") is { Length: > 0 } channel ? channel : null,
        });
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        var run = JourneyRun.Start<ExploreTheArchitectureFromContextToComponentJourney>(desktop.Page);
        var surface = desktop.DevbookPane.GetByTestId("arc42-surface-explorer");
        var bar = surface.GetByTestId("c4-zoom-bar");
        var title = surface.GetByTestId("c4-zoom-title");
        var system = Card(surface, "backlog");
        var container = Card(surface, "backlog_desktop");

        await run.PartAsync("the-surface-opens-on-the-system-context", async () =>
        {
            await run.StepAsync("Given `backlog`'s devbook has a C4 model", () =>
            {
                Assert.True(
                    Directory.Exists(RepositoryRoot.Directory(".devbook", "arc42", "c4", "generated")),
                    "This worktree's devbook carries no generated C4 model.");
                return Task.CompletedTask;
            });
            await run.StepAsync("When the reader opens the Architecture area of its devbook", async () =>
            {
                await desktop.CloseDevbookAsync();
                await desktop.ShowAllTasksAsync();
                await desktop.ClearScopeAsync();
                await desktop.PressScopeChipAsync(desktop.RepositoryChip(Alias));
                await desktop.ShowDevbookAsync();
                await desktop.OpenAreaAsync("Architecture");
            });
            await run.StepAsync("Then it shows the zoom bar, a left navigation headed by a find field and the System context view", async () =>
            {
                await Expect(bar).ToBeVisibleAsync(new() { Timeout = 60_000 });
                await Expect(surface.GetByTestId("c4-zoom-nav")).ToBeVisibleAsync();
                await Expect(surface.GetByPlaceholder("Find element, chapter, ADR, TDR")).ToBeVisibleAsync();
                await Expect(title).ToContainTextAsync("System Context");
                await Expect(Step(bar, 1)).ToHaveAttributeAsync("aria-current", "step");
                await Expect(system).ToBeVisibleAsync();
            });
            await DismissHintAsync(surface);
            await run.Shot("system-context");
        });

        await run.PartAsync("zooming-in-opens-the-containers", async () =>
        {
            await run.StepAsync("Given the System context view shows Prompt Backlog with a Zoom in chip", async () =>
            {
                await Expect(Step(bar, 2)).ToContainTextAsync("Prompt Backlog");
                await Expect(system.Locator("[data-c4-zoom-in]")).ToHaveCountAsync(1);
            });
            await run.StepAsync("When the reader double-clicks Prompt Backlog", () => system.DblClickAsync());
            await run.StepAsync("Then the Containers view of Prompt Backlog opens", async () =>
            {
                await Expect(Step(bar, 2)).ToHaveAttributeAsync("aria-current", "step");
                await Expect(container).ToBeVisibleAsync();
            });
            await run.Shot("containers");
        });

        await run.PartAsync("a-selected-container-names-its-components-step", async () =>
        {
            await run.StepAsync("When the reader selects Desktop App", async () =>
            {
                await container.ClickAsync();
                await Expect(container).ToHaveAttributeAsync("aria-pressed", "true");
            });
            await run.StepAsync("Then step 3 of the zoom bar reads Components Desktop App and can be picked", async () =>
            {
                await Expect(Step(bar, 3)).ToContainTextAsync("Desktop App");
                await Expect(Step(bar, 3)).ToBeEnabledAsync();
            });
            await run.StepAsync("And step 4 still reads \"pick a component\"", async () =>
            {
                await Expect(Step(bar, 4)).ToBeDisabledAsync();
                await Expect(Step(bar, 4)).ToHaveAttributeAsync("title", "Code: pick a component first");
            });
            await run.Shot("container-selected");
        });

        await run.PartAsync("enter-opens-the-containers-components", async () =>
        {
            await run.StepAsync("Given Desktop App has focus on the Containers view", async () =>
            {
                await container.FocusAsync();
                await Expect(container).ToBeFocusedAsync();
            });
            await run.StepAsync("When the reader presses Enter", () => desktop.Page.Keyboard.PressAsync("Enter"));
            await run.StepAsync("Then the Components view of Desktop App opens", async () =>
            {
                await Expect(Step(bar, 3)).ToHaveAttributeAsync("aria-current", "step");
                await Expect(title).ToContainTextAsync("Desktop App");
            });
            await run.Shot("components");
        });

        await run.PartAsync("zooming-out-keeps-the-container-selected", async () =>
        {
            await run.StepAsync("Given the Components view of Desktop App is open", () =>
                Expect(Step(bar, 3)).ToHaveAttributeAsync("aria-current", "step"));
            await run.StepAsync("When the reader presses Backspace with the diagram focused", async () =>
            {
                await surface.GetByTestId("c4-zoom-frame").FocusAsync();
                await desktop.Page.Keyboard.PressAsync("Backspace");
            });
            await run.StepAsync("Then the Containers view opens with Desktop App selected", async () =>
            {
                await Expect(Step(bar, 2)).ToHaveAttributeAsync("aria-current", "step");
                await Expect(container).ToHaveAttributeAsync("aria-pressed", "true");
            });
            await run.Shot("zoomed-out");
        });

        await run.FinishAsync(cancellationToken);
    }

    /// <summary>A card of the picture on show, by its alias.</summary>
    private static ILocator Card(ILocator surface, string alias) =>
        surface.GetByTestId("c4-zoom-diagram").Locator($"g.node[id$='-{alias}']");

    /// <summary>One numbered step of the zoom bar.</summary>
    private static ILocator Step(ILocator bar, int level) =>
        bar.Locator($"[data-testid='c4-zoom-step'][data-level='{level}']");

    /// <summary>The first-opening hint stands over the picture; a reader who has
    /// seen it already finds it gone.</summary>
    private static async Task DismissHintAsync(ILocator surface)
    {
        var dismiss = surface.GetByTestId("c4-zoom-hint-dismiss");
        if (await dismiss.IsVisibleAsync()) await dismiss.ClickAsync();
    }
}
