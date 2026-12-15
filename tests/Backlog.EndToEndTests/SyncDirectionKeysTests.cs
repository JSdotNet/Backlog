using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// The sync direction picker under a real keyboard, on the storybook's devbook state
/// page (<c>ui-storybook</c>, <c>/devbook/state</c>): one test per scenario of
/// <c>.devbook/design/accessibility.md#requirement-sync-direction-by-arrow-key</c>.
/// The page's first picker inherits its direction and counts the picks it raises,
/// which is what a host would write to the file.
/// </summary>
public sealed class SyncDirectionKeysTests
{
    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task An_arrow_states_its_direction()
    {
        await using var picker = await Picker.OpenAsync("sync-arrow-states", TestContext.Current.CancellationToken);

        await picker.Page.Keyboard.PressAsync("ArrowRight");

        await Expect(picker.Picked).ToHaveTextAsync("Picked: sync: push");
        await Expect(picker.Picks).ToHaveTextAsync("Picks raised: 1");
        await Expect(picker.Button).ToHaveAccessibleNameAsync("Sync direction: sync push");
        await Expect(picker.Button).ToBeFocusedAsync();
        await picker.Evidence.ScreenshotAsync(picker.Page, "push-stated");
    }

    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task A_held_arrow_states_once()
    {
        await using var picker = await Picker.OpenAsync("sync-held-arrow", TestContext.Current.CancellationToken);

        // Pressing a key that is already down is the browser's auto-repeat.
        for (var press = 0; press < 5; press++) await picker.Page.Keyboard.DownAsync("ArrowUp");
        await picker.Page.Keyboard.UpAsync("ArrowUp");

        await Expect(picker.Picked).ToHaveTextAsync("Picked: sync: report");
        await Expect(picker.Picks).ToHaveTextAsync("Picks raised: 1");
        await picker.Evidence.ScreenshotAsync(picker.Page, "report-stated-once");
    }

    [Fact(Timeout = 5 * 60 * 1000)]
    public async Task A_modified_arrow_is_not_the_picker_s()
    {
        await using var picker = await Picker.OpenAsync("sync-modified-arrow", TestContext.Current.CancellationToken);

        foreach (var chord in new[] { "Alt+ArrowLeft", "Control+ArrowLeft", "Shift+ArrowLeft", "Meta+ArrowLeft" })
        {
            await picker.Page.Keyboard.PressAsync(chord);
        }

        // A plain arrow afterwards does state, and is the only pick raised: the
        // chords above reached the picker and were passed over.
        await picker.Page.Keyboard.PressAsync("ArrowRight");
        await Expect(picker.Picked).ToHaveTextAsync("Picked: sync: push");
        await Expect(picker.Picks).ToHaveTextAsync("Picks raised: 1");
        await picker.Evidence.ScreenshotAsync(picker.Page, "only-the-plain-arrow-stated");
    }

    /// <summary>The inheriting picker with the focus and the page interactive, before
    /// any pick: its menu is opened until it opens, then closed with Escape, which
    /// hands the focus back to the button.</summary>
    private sealed class Picker : IAsyncDisposable
    {
        private readonly IPlaywright _playwright;
        private readonly IBrowser _browser;

        private Picker(IPlaywright playwright, IBrowser browser, IPage page, Evidence evidence)
        {
            _playwright = playwright;
            _browser = browser;
            Page = page;
            Evidence = evidence;
        }

        public IPage Page { get; }

        public Evidence Evidence { get; }

        public ILocator Button => Page.GetByTestId("devbook-state-sync-inheriting-value");

        public ILocator Picked => Page.GetByTestId("devbook-state-sync-picked");

        public ILocator Picks => Page.GetByTestId("devbook-state-sync-picks");

        public static async Task<Picker> OpenAsync(string scenario, CancellationToken cancellationToken)
        {
            E2EBrowser.SkipUnlessEnabled();

            var playwright = await Playwright.CreateAsync();
            var browser = await E2EBrowser.LaunchAsync(playwright);
            var (page, evidence) = await Storybook.OpenAsync(browser, "devbook/state", scenario, cancellationToken);
            var picker = new Picker(playwright, browser, page, evidence);

            await Storybook.ScrollIntoViewAsync(picker.Button);
            await Interactive.ClickAsync(picker.Button, page.GetByTestId("devbook-state-sync-inheriting-menu"));
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.GetByTestId("devbook-state-sync-inheriting-menu")).ToBeHiddenAsync();
            await picker.Button.FocusAsync();
            await Expect(picker.Button).ToBeFocusedAsync();
            await Expect(picker.Picks).ToHaveTextAsync("Picks raised: 0");

            return picker;
        }

        public async ValueTask DisposeAsync()
        {
            await _browser.DisposeAsync();
            _playwright.Dispose();
        }
    }
}
