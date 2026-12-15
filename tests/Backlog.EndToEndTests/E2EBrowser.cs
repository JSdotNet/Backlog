using Microsoft.Playwright;

namespace Backlog.EndToEndTests;

/// <summary>
/// The guard and the browser every browser test starts with: it skips unless
/// <c>BACKLOG_E2E=1</c>, and launches Chromium headless unless
/// <c>BACKLOG_E2E_HEADED=1</c>, through the installed browser
/// <c>BACKLOG_E2E_BROWSER_CHANNEL</c> names when it is set.
/// </summary>
internal static class E2EBrowser
{
    public static void SkipUnlessEnabled() =>
        Assert.SkipUnless(
            E2EAppHost.Enabled,
            "Browser end-to-end tests run against a running AppHost; set BACKLOG_E2E=1 to run them (tests/Backlog.EndToEndTests/README.md).");

    public static Task<IBrowser> LaunchAsync(IPlaywright playwright) =>
        playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("BACKLOG_E2E_HEADED") != "1",
            Channel = Environment.GetEnvironmentVariable("BACKLOG_E2E_BROWSER_CHANNEL") is { Length: > 0 } channel ? channel : null,
        });
}
