using System.Globalization;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/inbox/scenarios.md#triage-the-inbox-to-zero</c>: a
/// person adds a thought at the desk, then triages the Inbox from the keyboard until
/// nothing waits — an archive, its undo, a route to a task due on Friday, and the
/// archives that empty it.
///
/// <para>Inbox zero is the whole unfiled Inbox empty, so the journey needs a workspace
/// whose Inbox holds only what it adds: run it against an AppHost started with
/// <c>BACKLOG_DESKTOP_WORKSPACE_PATH</c> set to an empty folder
/// (<c>.claude/skills/run-backlog/SKILL.md</c>). It refuses to start on an Inbox that
/// already holds something, rather than archive anybody's items.</para>
/// </summary>
[Journey(".devbook/domain/inbox/scenarios.md#triage-the-inbox-to-zero", "d20a54e2")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed class TriageTheInboxToZeroJourney
{
    [Fact(Timeout = 15 * 60 * 1000)]
    public async Task Triage_the_inbox_to_zero()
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
        await desktop.ShowInboxAsync();
        await Task.Delay(2_000, cancellationToken);
        Assert.SkipWhen(
            await Rows(desktop).CountAsync() > 0,
            "The Inbox already holds items; run this journey on an empty workspace (BACKLOG_DESKTOP_WORKSPACE_PATH).");

        var run = JourneyRun.Start<TriageTheInboxToZeroJourney>(desktop.Page);
        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var thought = $"Ask about the Cosmos emulator {token}";
        var input = desktop.Page.Locator("#inbox-pane-capture-input");
        var triageItem = desktop.Page.GetByTestId("inbox-triage-item");
        var progress = desktop.Page.GetByTestId("inbox-triage-progress");

        // Triage hears its keys on its own view, which takes the focus a press gives it.
        var view = desktop.Page.GetByTestId("inbox-triage-view");
        string first = "", second = "";
        var friday = NextFriday(DateOnly.FromDateTime(DateTime.Now));

        await run.PartAsync("a-thought-typed-at-the-desk-lands-in-the-queue", async () =>
        {
            await run.StepAsync("Given the Inbox pane is open", () => Expect(desktop.Page.Locator("#inbox-surface")).ToBeVisibleAsync());
            await run.StepAsync("And the person types \"Ask about the Cosmos emulator\" in the capture field", () => input.FillAsync(thought));
            await run.StepAsync("When they press Enter", () => input.PressAsync("Enter"));
            await run.StepAsync("Then an item titled \"Ask about the Cosmos emulator\" lands in the queue with no notes", async () =>
            {
                await Expect(desktop.InboxItem(thought)).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                await Expect(desktop.InboxItem(thought).Locator("[data-testid*='notes']")).ToHaveCountAsync(0);
            });
            await run.StepAsync("And the field is empty", () => Expect(input).ToHaveValueAsync(""));
            await run.Shot("thought-in-queue");
        });

        await run.PartAsync("triage-opens-on-the-first-item", async () =>
        {
            await run.StepAsync("Given three unprocessed items with the first chosen", async () =>
            {
                foreach (var title in new[] { $"Renew the domain {token}", $"Read the sync ADR {token}" })
                {
                    await desktop.CaptureIntoInboxAsync(title);
                }

                await Expect(Rows(desktop)).ToHaveCountAsync(3);
                first = (await Rows(desktop).First.GetByTestId("inbox-pane-item-title").InnerTextAsync()).Trim();
                await Rows(desktop).First.GetByRole(AriaRole.Button).First.ClickAsync();
                await Expect(desktop.Page.GetByTestId("inbox-detail")).ToBeVisibleAsync();
            });
            await run.StepAsync("When the person presses t", async () =>
            {
                // The list hears the key from the chosen row, which has the focus.
                await Rows(desktop).First.GetByRole(AriaRole.Button).First.PressAsync("t");
            });
            await run.StepAsync("Then triage mode shows the first item as 1 of 3", async () =>
            {
                await Expect(triageItem).ToContainTextAsync(first);
                await Expect(progress).ToContainTextAsync("1 of 3");
            });
            await run.Shot("triage-opened");
        });

        await run.PartAsync("an-archived-item-gives-way-to-the-next", async () =>
        {
            await run.StepAsync("Given triage mode is on the first of three items", () => Expect(triageItem).ToContainTextAsync(first));
            await run.StepAsync("When the person presses a", () => view.PressAsync("a"));
            await run.StepAsync("Then the item is archived", () =>
                Expect(desktop.Page.GetByTestId("inbox-triage-just-decided")).ToContainTextAsync(first));
            await run.StepAsync("And triage mode shows the second item", async () =>
            {
                await Expect(triageItem).Not.ToContainTextAsync(first);
                second = (await triageItem.InnerTextAsync()).Trim();
            });
            await run.Shot("archived-moves-on");
        });

        await run.PartAsync("an-archive-is-taken-back", async () =>
        {
            await run.StepAsync("Given the person archived the first item a moment ago", () =>
                Expect(desktop.Page.GetByTestId("inbox-triage-undo")).ToBeVisibleAsync());
            await run.StepAsync("When they press u", () => view.PressAsync("u"));
            await run.StepAsync("Then the first item is open again in the queue", () =>
                Expect(triageItem).ToContainTextAsync(first, new() { Timeout = 15_000 }));
            await run.Shot("archive-undone");
        });

        await run.PartAsync("an-item-becomes-a-task-due-on-friday", async () =>
        {
            await run.StepAsync("Given triage mode is on the first item", () => Expect(triageItem).ToContainTextAsync(first));
            await run.StepAsync("And the person picked Friday as its due date", async () =>
            {
                await desktop.Page.GetByTestId("inbox-triage-route-schedule-due").Locator("select").SelectOptionAsync("date");
                await desktop.Page.GetByTestId("inbox-triage-route-schedule-date").Locator("input").FillAsync(friday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                await desktop.Page.GetByTestId("inbox-triage-route-schedule-date").Locator("input").BlurAsync();
            });
            await run.StepAsync("When they press r", async () =>
            {
                await view.PressAsync("r");
            });
            await run.StepAsync("Then the item leaves the queue as routed", async () =>
            {
                await Expect(desktop.Page.GetByTestId("inbox-triage-just-decided")).ToContainTextAsync(first, new() { Timeout = 15_000 });
                await Expect(triageItem).Not.ToContainTextAsync(first);
            });
            await run.StepAsync("And Tasks holds a task with its title, due on Friday", async () =>
            {
                var tasks = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
                run.Watch(tasks.Page);
                await tasks.ShowAllTasksAsync();
                await tasks.ClearScopeAsync();
                await Expect(tasks.TaskRow(first)).ToBeVisibleAsync(new() { Timeout = 30_000 });
                // The row shows the due date in the browser's own order of day and month.
                var (d, m, y) = (friday.Day, friday.Month, friday.Year);
                await Expect(tasks.TaskRow(first)).ToContainTextAsync(new System.Text.RegularExpressions.Regex($@"(?<!\d)0?{d}\D0?{m}\D{y}|(?<!\d)0?{m}\D0?{d}\D{y}"));
                await tasks.OpenTaskAsync(first);
            });
            await run.Shot("task-due-friday");
            run.Watch(desktop.Page);
        });

        await run.PartAsync("the-emptied-inbox-reports-the-session", async () =>
        {
            await run.StepAsync("Given the person archived every other waiting item but one", async () =>
            {
                await desktop.Page.BringToFrontAsync();
                await Expect(triageItem).ToBeVisibleAsync();
                await view.PressAsync("a");
                await Expect(progress).ToContainTextAsync("3 of 3", new() { Timeout = 15_000 });
            });
            await run.StepAsync("When they archive the last one", () => view.PressAsync("a"));
            await run.StepAsync("Then the pane shows the session's count per decision kind in place of the rows", async () =>
            {
                await Expect(desktop.Page.GetByTestId("inbox-zero")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(desktop.Page.GetByTestId("inbox-zero-stat-backlog")).ToContainTextAsync("1");
                await Expect(desktop.Page.GetByTestId("inbox-zero-stat-archived")).ToContainTextAsync("2");
            });
            await run.Shot("inbox-zero");
        });

        await run.FinishAsync(cancellationToken);
    }

    private static ILocator Rows(DesktopHarness desktop) => desktop.Page.GetByTestId("inbox-pane-item");

    private static DateOnly NextFriday(DateOnly today)
    {
        var days = ((int)DayOfWeek.Friday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(days == 0 ? 7 : days);
    }
}
