using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// <c>.devbook/domain/devbook/requirements.md#requirement-margin-remarks-stack-under-their-block-on-a-narrow-window</c>:
/// remarks read in the margin go under their block once the window is narrower than
/// the breakpoint. The breakpoint is a container query on the file view
/// (<c>@container md-margin (max-width: 48rem)</c> in components.css), so only a
/// browser that lays the page out can show it.
///
/// <para>The two remarks are written at a wide window, where they stand in the margin
/// beside block 3, and read again after the window narrows. Every remark a run
/// creates is deleted again, pass or fail, through its own Delete.</para>
/// </summary>
[Collection(DevbookRemarkCollection.Name)]
public sealed class DevbookRemarkNarrowTests
{
    private static readonly Regex Chapter = new("Introduction and Goals", RegexOptions.IgnoreCase);

    /// <summary>The paragraph the two remarks are left on.</summary>
    private const int Block = 3;

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_narrow_window()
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

        var desktop = await DesktopHarness.OpenAsync(browser, appHost, new ViewportSize { Width = 1440, Height = 900 }, cancellationToken);
        var evidence = Evidence.For("devbook-remarks-narrow-window");
        var created = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlySet<string>? before = null;

        try
        {
            // Given: a paragraph with two remarks read with remarks in the margin.
            await desktop.ShowAllTasksAsync();
            await desktop.ClearScopeAsync();
            await desktop.PressScopeChipAsync(desktop.RepositoryChip("backlog"));
            await desktop.ShowDevbookAsync();
            await desktop.OpenArchitectureChapterAsync(Chapter);

            before = await desktop.RemarkIdsAsync();
            var comment = desktop.ArchitectureChapter.GetByTestId($"markdown-comment-{Block}");
            var stamp = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
            foreach (var n in new[] { 1, 2 })
            {
                var known = (await desktop.RemarkIdsAsync()).ToHashSet(StringComparer.Ordinal);
                await Interactive.RepeatAsync(
                    async () =>
                    {
                        if ((await desktop.RemarkIdsAsync()).Except(known).Any()) return;
                        await comment.ClickAsync();
                    },
                    async () => (await desktop.RemarkIdsAsync()).Except(known).Any(),
                    $"commenting on block {Block}, remark {n}");

                var id = Assert.Single((await desktop.RemarkIdsAsync()).Except(known));
                created.Add(id);
                var editor = desktop.Remark(id).Locator("textarea");
                await Interactive.FillAsync(editor, $"Narrow e2e {stamp} #{n}");
                await editor.PressAsync("Enter");
                await Expect(desktop.Remark(id).Locator(".md-comment__body")).ToHaveTextAsync($"Narrow e2e {stamp} #{n}");
                await evidence.ScreenshotAsync(desktop.Page, $"remark-{n}");
            }

            var block = desktop.ArchitectureChapter.Locator($".md-block-row[data-block='{Block}'] > .md-block");
            var wide = await BoxAsync(block);
            foreach (var id in created)
            {
                // At the wide window each stands in the margin, to the right of the block.
                Assert.True((await BoxAsync(desktop.Remark(id))).X >= wide.X + wide.Width - 1, $"remark {id} is not in the margin at 1440px");
            }
            await block.ScrollIntoViewIfNeededAsync();
            await evidence.ScreenshotAsync(desktop.Page, "wide-margin");

            // When: the window is narrower than the breakpoint.
            await desktop.Page.SetViewportSizeAsync(700, 900);
            TestContext.Current.SendDiagnosticMessage($"layout at 700px: {await desktop.RemarkLayoutAsync()}");

            // Then: the two remarks stack under the paragraph.
            await Interactive.EventuallyAsync(
                async () =>
                {
                    var narrow = await BoxAsync(block);
                    var tops = new List<float>();
                    foreach (var id in created)
                    {
                        var remark = await BoxAsync(desktop.Remark(id));
                        if (remark.Y < narrow.Y + narrow.Height - 1) return false;
                        if (remark.X >= narrow.X + narrow.Width) return false;
                        tops.Add(remark.Y);
                    }

                    return tops.Distinct().Count() == tops.Count;
                },
                TimeSpan.FromSeconds(10),
                "the two remarks to stack under block 3 at 700px");
            await block.ScrollIntoViewIfNeededAsync();
            await evidence.ScreenshotAsync(desktop.Page, "narrow-stacked");
        }
        finally
        {
            if (before is not null)
            {
                try
                {
                    created.UnionWith((await desktop.RemarkIdsAsync()).Except(before));
                }
                catch (PlaywrightException exception)
                {
                    TestContext.Current.SendDiagnosticMessage($"Could not re-read the chapter's remarks: {exception.Message}");
                }
            }

            foreach (var id in created)
            {
                try
                {
                    var delete = desktop.RemarkControl(id, "delete");
                    var editor = desktop.Remark(id).Locator("textarea");
                    if (await delete.CountAsync() > 0) await delete.DispatchEventAsync("click");
                    else if (await editor.CountAsync() > 0) await editor.PressAsync("Escape");
                    await Expect(desktop.Remark(id)).ToHaveCountAsync(0);
                }
                catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
                {
                    TestContext.Current.SendDiagnosticMessage(
                        $"Could not remove remark {id}: {exception.Message}. Delete it on Architecture › 01 Introduction and Goals by hand.");
                }
            }
        }
    }

    private static async Task<LocatorBoundingBoxResult> BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync() ?? throw new Xunit.Sdk.XunitException($"{locator} is not laid out.");
}
