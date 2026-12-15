using Microsoft.Playwright;

namespace Backlog.EndToEndTests;

/// <summary>
/// Opens a page of the UI storybook (<c>ui-storybook</c>) in a fresh Chromium, for the
/// tests that prove a design requirement on the rendered component. They write
/// nothing and need only the storybook, so they run beside the harness tests rather
/// than in their collection.
/// </summary>
internal static class Storybook
{
    internal const string Resource = "ui-storybook";

    public static Task<IBrowser> LaunchAsync(IPlaywright playwright) =>
        playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("BACKLOG_E2E_HEADED") != "1",
            Channel = Environment.GetEnvironmentVariable("BACKLOG_E2E_BROWSER_CHANNEL") is { Length: > 0 } channel ? channel : null,
        });

    /// <summary>The storybook page at <paramref name="path"/>, at 1440 × 900, and the
    /// evidence folder for <paramref name="scenario"/>. The page is prerendered:
    /// a test that acts on it repeats its first act until the page answers.</summary>
    public static async Task<(IPage Page, Evidence Evidence)> OpenAsync(IBrowser browser, string path, string scenario, CancellationToken cancellationToken)
    {
        var appHost = AspireAppHost.ForThisWorktree();
        await appHost.WaitHealthyAsync(Resource, TimeSpan.FromMinutes(10), cancellationToken);

        var context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1440, Height = 900 } });
        var page = await context.NewPageAsync();
        await page.GotoAsync(new Uri(await appHost.UrlAsync(Resource, cancellationToken), path).ToString());

        return (page, Evidence.For(scenario));
    }

    /// <summary>Scrolls <paramref name="target"/> into view. The circuit swaps the
    /// prerendered element for its own once it starts, so a scroll that caught the
    /// old one is tried again on the new.</summary>
    public static async Task ScrollIntoViewAsync(ILocator target)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await target.ScrollIntoViewIfNeededAsync();
                return;
            }
            catch (PlaywrightException) when (attempt < 10)
            {
                await Task.Delay(300);
            }
        }
    }

    public static void SkipUnlessEnabled() =>
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("BACKLOG_E2E") == "1",
            "Browser end-to-end tests run against a running AppHost; set BACKLOG_E2E=1 to run them (tests/Backlog.EndToEndTests/README.md).");
}
