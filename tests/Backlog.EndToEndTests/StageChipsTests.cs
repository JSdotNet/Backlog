using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// A stage list's effort and mode chips as the browser draws them, on the storybook's
/// Session list page (<c>ui-storybook</c>, <c>/session-list</c>, story "A stage list"):
/// one stage of each mode, Scope with no recorded effort, Implement at <c>high</c>.
/// One test per scenario of <c>.devbook/design/effort-and-mode-chips.md</c>'s
/// requirements "No chip without a recorded effort" and "Mode is told apart by shape".
/// </summary>
public sealed class StageChipsTests
{
    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task Effort_not_recorded()
    {
        await using var list = await StageList.OpenAsync("stage-effort-not-recorded", TestContext.Current.CancellationToken);
        var scope = list.Page.GetByTestId("stage-list-scope");

        await Expect(scope.Locator(".effort-chip")).ToHaveCountAsync(0);
        await Expect(scope).Not.ToContainTextAsync("unknown");
        await Expect(scope).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^\s*Scope\s*inline\s*Opus 5\.5\s*$"));
        await list.Evidence.ScreenshotAsync(list.Page, "scope-without-an-effort-chip");
    }

    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task Effort_recorded()
    {
        await using var list = await StageList.OpenAsync("stage-effort-recorded", TestContext.Current.CancellationToken);
        var chips = list.Page.GetByTestId("stage-list-implement").Locator(".effort-chip");

        await Expect(chips).ToHaveCountAsync(1);
        await Expect(chips).ToHaveTextAsync("high");
        await Expect(chips).ToHaveAttributeAsync("data-effort", "high");
        await Expect(chips).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\beffort-chip--high\b"));
        await list.Evidence.ScreenshotAsync(list.Page, "implement-at-high");
    }

    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task Modes_compared_without_colour()
    {
        await using var list = await StageList.OpenAsync("stage-modes-in-greyscale", TestContext.Current.CancellationToken);
        await list.Page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = "html { filter: grayscale(1); }" });

        var inline = await ShapeAsync(list.Page, "scope");
        var @delegate = await ShapeAsync(list.Page, "implement");
        var fork = await ShapeAsync(list.Page, "review");
        var gate = await ShapeAsync(list.Page, "validation");

        Assert.Equal(new Shape(Outline: "none", Filled: false), inline);
        Assert.Equal(new Shape(Outline: "solid", Filled: false), @delegate);
        Assert.Equal(new Shape(Outline: "dashed", Filled: false), fork);
        Assert.True(gate.Filled, $"gate should be the one filled box, was {gate}");
        Assert.Equal(4, new[] { inline, @delegate, fork, gate }.Distinct().Count());

        await list.Evidence.ScreenshotAsync(list.Page, "four-modes-in-greyscale");
    }

    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task Mode_named_for_assistive_technology()
    {
        await using var list = await StageList.OpenAsync("stage-mode-named", TestContext.Current.CancellationToken);
        var chip = list.Page.GetByTestId("stage-list-implement-mode");

        await Expect(chip).ToHaveRoleAsync(AriaRole.Img);
        await Expect(chip).ToHaveAccessibleNameAsync("delegate: Handed to a sub-agent");
        await list.Evidence.ScreenshotAsync(list.Page, "delegate-named");
    }

    /// <summary>What tells a mode chip apart once colour is gone: the line drawn round
    /// it — a border's style, or a solid inset shadow — and whether its box is filled.</summary>
    private sealed record Shape(string Outline, bool Filled);

    private static async Task<Shape> ShapeAsync(IPage page, string stage)
    {
        // Found and read in one script: Blazor replaces the prerendered chip, and a detached
        // element answers "" for every computed property.
        var read = await page.WaitForFunctionAsync(
            """
            testId => {
                const chip = document.querySelector(`[data-testid="${testId}"]`);
                if (!chip || chip.getClientRects().length === 0) return null;
                const style = getComputedStyle(chip);
                const border = style.borderTopWidth !== '0px' ? style.borderTopStyle : 'none';
                const outline = border !== 'none' ? border : style.boxShadow.includes('inset') ? 'solid' : 'none';
                const filled = style.backgroundColor !== 'rgba(0, 0, 0, 0)' && style.backgroundColor !== 'transparent';
                return [outline, String(filled)];
            }
            """,
            $"stage-list-{stage}-mode");
        var style = await read.JsonValueAsync<string[]>();
        return new Shape(style[0], style[1] == "true");
    }

    private sealed class StageList : IAsyncDisposable
    {
        private readonly IPlaywright _playwright;
        private readonly IBrowser _browser;

        private StageList(IPlaywright playwright, IBrowser browser, IPage page, Evidence evidence)
        {
            _playwright = playwright;
            _browser = browser;
            Page = page;
            Evidence = evidence;
        }

        public IPage Page { get; }

        public Evidence Evidence { get; }

        public static async Task<StageList> OpenAsync(string scenario, CancellationToken cancellationToken)
        {
            E2EBrowser.SkipUnlessEnabled();

            var playwright = await Playwright.CreateAsync();
            var browser = await E2EBrowser.LaunchAsync(playwright);
            var (page, evidence) = await Storybook.OpenAsync(browser, "session-list", scenario, cancellationToken);
            var list = page.GetByTestId("stage-list");
            await Expect(list).ToBeVisibleAsync();
            await Storybook.ScrollIntoViewAsync(list);

            return new StageList(playwright, browser, page, evidence);
        }

        public async ValueTask DisposeAsync()
        {
            await _browser.DisposeAsync();
            _playwright.Dispose();
        }
    }
}
