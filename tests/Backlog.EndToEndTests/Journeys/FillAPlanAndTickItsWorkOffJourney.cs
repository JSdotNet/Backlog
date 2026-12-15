using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/work/scenarios.task.md#fill-a-plan-and-tick-its-work-off</c>:
/// a person fills a plan from the Tasks list's plan rail and ticks its work off and on.
///
/// <para>The plan is a tag of this walk's own, <c>e2e-plan-&lt;token&gt;</c>, whose two
/// ready entries are filed through the harness's <c>/mcp</c> (<c>create_item</c>), the
/// way an agent or an import files them. The workspace is shared, so every entry the
/// walk made is walked through to archived afterwards, pass or fail.</para>
/// </summary>
[Journey(".devbook/domain/work/scenarios.task.md#fill-a-plan-and-tick-its-work-off", "f268ea9c")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed class FillAPlanAndTickItsWorkOffJourney
{
    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Fill_a_plan_and_tick_its_work_off()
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
        var run = JourneyRun.Start<FillAPlanAndTickItsWorkOffJourney>(desktop.Page);
        using var mcp = await HarnessMcp.ConnectAsync(appHost, cancellationToken);

        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var plan = $"e2e-plan-{token}";
        var agenda = $"Draft the agenda {token}";
        var room = $"Book the room {token}";
        var invites = $"Send the invites {token}";
        var page = desktop.Page;
        var progress = page.GetByTestId("plan-expanded-progress");
        ILocator Row(string title) => page.GetByTestId("plan-section-row").Filter(new LocatorFilterOptions { HasText = title });
        var panelTitle = page.Locator(".task-panel__title");

        try
        {
            await run.PartAsync("the-selected-plan-shows-its-work-left", async () =>
            {
                await run.StepAsync("Given a plan with two ready entries of 2 and 3 points", async () =>
                {
                    await FileAsync(mcp, agenda, plan, 2, cancellationToken);
                    await FileAsync(mcp, room, plan, 3, cancellationToken);
                });
                await run.StepAsync("When the person selects the plan on the rail", async () =>
                {
                    await desktop.ShowAllTasksAsync();
                    await desktop.ClearScopeAsync();
                    var rail = page.GetByTestId("plan-rail-plan").Filter(new LocatorFilterOptions { HasText = plan });
                    await Interactive.ClickAsync(rail, page.GetByTestId("plan-expanded-name").Filter(new LocatorFilterOptions { HasText = plan }));
                });
                await run.StepAsync("Then Next lists both entries", async () =>
                {
                    await Expect(Row(agenda)).ToHaveAttributeAsync("data-section", "Next");
                    await Expect(Row(room)).ToHaveAttributeAsync("data-section", "Next");
                });
                await run.StepAsync("And the plan's heading reads \"0 of 2 · 5 pts left\"", () =>
                    Expect(progress).ToHaveTextAsync("0 of 2 · 5 pts left"));
                await run.Shot("plan-selected");
            });

            await run.PartAsync("a-new-entry-joins-the-plan", async () =>
            {
                await run.StepAsync("When the person makes a new entry from New entry and names it", async () =>
                {
                    var rename = page.GetByTestId("entry-panel-rename");
                    await Interactive.ClickAsync(page.GetByTestId("new-entry-button"), rename);
                    await Interactive.FillAsync(rename, invites);
                    await rename.PressAsync("Enter");
                    await Expect(panelTitle).ToContainTextAsync(invites, new() { Timeout = 15_000 });
                });
                await run.StepAsync("Then the entry carries the plan's tag", () =>
                    Expect(page.Locator(".task-panel")).ToContainTextAsync($"+{plan}"));
                await run.StepAsync("And the plan lists it", () =>
                    Expect(Row(invites)).ToBeVisibleAsync(new() { Timeout = 15_000 }));
                await run.Shot("entry-joins-plan");
            });

            await run.PartAsync("the-new-entry-gets-its-first-step", async () =>
            {
                await run.StepAsync("When the person types a `##` heading at the end of the entry's body", async () =>
                {
                    await desktop.AddStepsAsync("Check the guest list");
                    await desktop.BodyEditor.BlurAsync();
                });
                await run.StepAsync("Then the entry holds one pending step with that title", async () =>
                {
                    Assert.False(await desktop.IsStepDoneAsync("Check the guest list"));
                    var id = await IdOfAsync(mcp, invites, cancellationToken);
                    await Interactive.EventuallyAsync(
                        async () => (await MarkdownOfAsync(mcp, id, cancellationToken)).Contains("## Check the guest list", StringComparison.Ordinal),
                        TimeSpan.FromSeconds(30),
                        "the step to be saved with the entry");
                });
                await run.Shot("step-typed");
            });

            await run.PartAsync("ticking-an-entry-off-finishes-it", async () =>
            {
                await run.StepAsync("When the person ticks the box of a ready entry", () =>
                    Interactive.ClickAsync(Row(agenda).GetByTestId("plan-section-row-check"), page.GetByTestId("plan-later-done").Filter(new LocatorFilterOptions { HasText = "1 done" })));
                await run.StepAsync("Then the entry is Done", async () =>
                {
                    await Interactive.ClickAsync(page.GetByTestId("plan-later-done"), Row(agenda));
                    await Expect(Row(agenda)).ToHaveAttributeAsync("data-section", "Done");
                    await Expect(Row(agenda).GetByTestId("plan-section-row-state")).ToHaveTextAsync("Done", new() { IgnoreCase = true });
                });
                await run.StepAsync("And the open entry is still the new one", () =>
                    Expect(panelTitle).ToContainTextAsync(invites));
                await run.StepAsync("And the plan's heading reads \"1 of 3 · 3 pts left\"", () =>
                    Expect(progress).ToHaveTextAsync("1 of 3 · 3 pts left"));
                await run.Shot("entry-ticked-off");
            });

            await run.PartAsync("unticking-a-done-entry-puts-it-back", async () =>
            {
                await run.StepAsync("When the person opens the plan's done line and unticks the done entry", async () =>
                {
                    var done = Row(agenda).And(page.Locator("[data-section='Done']"));
                    if (await done.CountAsync() == 0) await Interactive.ClickAsync(page.GetByTestId("plan-later-done"), done);
                    await Interactive.ClickAsync(done.GetByTestId("plan-section-row-check"), Row(agenda).And(page.Locator("[data-section='Next']")));
                });
                await run.StepAsync("Then the entry is Ready under Next again", async () =>
                {
                    await Expect(Row(agenda)).ToHaveAttributeAsync("data-section", "Next");
                    Assert.Equal("ready", await StatusOfAsync(mcp, await IdOfAsync(mcp, agenda, cancellationToken), cancellationToken));
                });
                await run.StepAsync("And the plan's heading reads \"0 of 3 · 5 pts left\"", () =>
                    Expect(progress).ToHaveTextAsync("0 of 3 · 5 pts left"));
                await run.Shot("entry-unticked");
            });
        }
        finally
        {
            await ArchiveAsync(mcp, [agenda, room, invites]);
        }

        await run.FinishAsync(cancellationToken);
    }

    private static Task FileAsync(HarnessMcp mcp, string title, string plan, int effort, CancellationToken cancellationToken) =>
        mcp.CallAsync("create_item", new JsonObject
        {
            ["rawText"] = $"# {title}\n`task` `!ready` `+{plan}` `effort:{effort}`"
        }, cancellationToken);

    private static async Task<string> IdOfAsync(HarnessMcp mcp, string title, CancellationToken cancellationToken)
    {
        var found = await mcp.CallAsync("find_item", new JsonObject { ["title"] = title }, cancellationToken);
        return (found["id"] ?? found["item"]?["id"])?.GetValue<string>()
               ?? throw new InvalidOperationException($"find_item answered no id for {title}: {found.ToJsonString()}");
    }

    private static async Task<string> MarkdownOfAsync(HarnessMcp mcp, string id, CancellationToken cancellationToken) =>
        (await mcp.CallAsync("read_item", new JsonObject { ["id"] = id }, cancellationToken))["markdown"]?.GetValue<string>() ?? "";

    private static async Task<string> StatusOfAsync(HarnessMcp mcp, string id, CancellationToken cancellationToken) =>
        ((await mcp.CallAsync("read_item", new JsonObject { ["id"] = id }, cancellationToken))["status"]?.GetValue<string>() ?? "")
        .Replace("_", "-", StringComparison.Ordinal);

    /// <summary>Archives what the walk filed, so the shared workspace's rail does not
    /// keep the plan. A title never filed is skipped.</summary>
    private static async Task ArchiveAsync(HarnessMcp mcp, IEnumerable<string> titles)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        foreach (var title in titles)
        {
            try
            {
                // The lifecycle reaches archived only through done; a move it does
                // not draw from where the entry stands changes nothing.
                var id = await IdOfAsync(mcp, title, cancellationToken);
                foreach (var status in new[] { "ready", "in_progress", "done", "archived" })
                    await mcp.CallAsync("transition", new JsonObject { ["id"] = id, ["status"] = status }, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
            {
                TestContext.Current.SendDiagnosticMessage($"Could not archive {title}: {exception.Message}");
            }
        }
    }
}
