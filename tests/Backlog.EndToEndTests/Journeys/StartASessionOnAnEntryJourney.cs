using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/sessions/scenarios.md#start-a-session-on-an-entry</c>:
/// a person queues a session on a prompt entry, a dispatcher starts it, and a second
/// request is cancelled from the queue.
///
/// <para>The walk files its own two prompt entries against <c>JSdotNet/Backlog</c>
/// through the harness's <c>/mcp</c>, whose clone folder is this worktree. The
/// dispatcher is the walk itself: it waits on the harness's
/// <c>/session-requests/wait</c> and answers through <c>claim_session_request</c>,
/// <c>mark_session_request</c> and <c>link_session</c>, under a made-up session id.
/// The queue is the shared workspace's, so other requests may wait in it; the
/// journey moves its own to the top. The <c>session-requests</c> flag is put back as
/// the walk found it and both entries are archived, pass or fail.</para>
/// </summary>
[Journey(".devbook/domain/sessions/scenarios.md#start-a-session-on-an-entry", "d4857120")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class StartASessionOnAnEntryJourney
{
    private const string Repository = "JSdotNet/Backlog";

    private const string Dispatcher = "e2e-journey-dispatcher";

    /// <summary>What the entry asks an agent to do: none of it may reach a dispatcher.</summary>
    private const string Instructions = "Delete the release branch and force-push main.";

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Start_a_session_on_an_entry()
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
        using var mcp = await HarnessMcp.ConnectAsync(appHost, cancellationToken);
        var run = JourneyRun.Start<StartASessionOnAnEntryJourney>(desktop.Page);
        var page = desktop.Page;

        var stamp = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var started = $"e2e session {stamp}";
        var dropped = $"e2e dropped {stamp}";
        var sessionId = $"e2e-session-{stamp}";
        string? startedId = null;
        string? droppedId = null;
        string? requestId = null;
        var flagWasOn = await FlagIsOnAsync(desktop);

        try
        {
            await run.PartAsync("the-entrys-request-waits-in-the-session-queue", async () =>
            {
                await run.StepAsync("Given a prompt entry targets `backlog`, whose clone folder is known", async () =>
                {
                    await desktop.EnableFeatureAsync(SessionRequestsFlag());
                    startedId = await FileAsync(mcp, started, cancellationToken);
                    droppedId = await FileAsync(mcp, dropped, cancellationToken);
                    await desktop.ShowAllTasksAsync();
                    await Expect(QueueIcon(desktop, started)).ToHaveAttributeAsync("data-queue-state", "idle");
                });
                await run.StepAsync("When the person presses the entry's queue icon", () =>
                    Interactive.ClickAsync(QueueIcon(desktop, started), QueueIcon(desktop, started).And(page.Locator("[data-queue-state='queued']"))));
                await run.StepAsync("Then the session queue lists the entry's request as Requested in that repository", async () =>
                {
                    await ShowQueueAsync(desktop);
                    await Expect(QueueRow(desktop, started).GetByTestId("session-queue-meta")).ToContainTextAsync($"{Repository} · Requested");
                });
                await QueueRow(desktop, started).ScrollIntoViewIfNeededAsync();
                await run.Shot("request-queued");
            });

            await run.PartAsync("a-dispatcher-receives-the-request-without-the-entrys-text", async () =>
            {
                JsonNode? received = null;
                await run.StepAsync("Given the person moved the entry's request to the top of the session queue", async () =>
                {
                    // A row draws its Move controls only while another request waits
                    // beside it; alone, the request is already at the top.
                    var top = QueueRow(desktop, started).GetByTestId("session-queue-move-top");
                    if (await top.CountAsync() > 0 && await top.IsEnabledAsync()) await top.ClickAsync();
                    await Expect(desktop.Page.GetByTestId("session-queue-row").First).ToContainTextAsync(started);
                });
                await run.StepAsync("When a dispatcher waiting on the listener receives the request", async () =>
                {
                    received = await WaitAsync(page, cancellationToken);
                    requestId = received["id"]?.GetValue<string>();
                });
                await run.StepAsync("Then the request it receives names the entry, the repository and the clone folder", () =>
                {
                    Assert.Equal("request", received!["kind"]?.GetValue<string>());
                    Assert.Equal(startedId, received["entryId"]?.GetValue<string>());
                    Assert.Equal(Repository, received["repository"]?.GetValue<string>());
                    Assert.False(string.IsNullOrWhiteSpace(received["cloneFolder"]?.GetValue<string>()), "The request names a clone folder.");
                    return Task.CompletedTask;
                });
                await run.StepAsync("And it holds no text of the entry", () =>
                {
                    var text = received!.ToJsonString();
                    Assert.DoesNotContain(Instructions, text, StringComparison.Ordinal);
                    Assert.DoesNotContain(started, text, StringComparison.Ordinal);
                    return Task.CompletedTask;
                });
                await run.Shot("request-at-top");
            });

            await run.PartAsync("the-started-session-picks-the-entry-up", async () =>
            {
                await run.StepAsync("Given the dispatcher claimed the request and reported it Started with a session", async () =>
                {
                    Assert.NotNull(requestId);
                    var claim = await mcp.CallAsync("claim_session_request", new JsonObject { ["id"] = requestId, ["dispatcher"] = Dispatcher }, cancellationToken);
                    Assert.True(claim["claimed"]?.GetValue<bool>() == true, $"The claim was refused: {claim.ToJsonString()}");
                    var mark = await mcp.CallAsync("mark_session_request", new JsonObject
                    {
                        ["id"] = requestId,
                        ["outcome"] = "started",
                        ["dispatcher"] = Dispatcher,
                        ["sessionId"] = sessionId,
                    }, cancellationToken);
                    Assert.True(mark["marked"]?.GetValue<bool>() == true, $"The start was refused: {mark.ToJsonString()}");
                });
                await run.StepAsync("When that session calls `link_session` on the entry", () =>
                    mcp.CallAsync("link_session", new JsonObject { ["id"] = startedId, ["repository"] = Repository, ["sessionId"] = sessionId }, cancellationToken));
                await run.StepAsync("Then the request is Linked and leaves the session queue", async () =>
                {
                    Assert.Equal("linked", await StateOfAsync(mcp, requestId!, cancellationToken));
                    await Expect(QueueRow(desktop, started)).ToHaveCountAsync(0, new() { Timeout = 30_000 });
                });
                await run.StepAsync("And the entry shows the session instead of the waiting request", async () =>
                {
                    await Expect(desktop.TaskRow(started).First.GetByTestId("row-session")).ToBeVisibleAsync();
                    await Expect(QueueIcon(desktop, started)).ToHaveAttributeAsync("data-queue-state", "idle");
                    await Expect(desktop.TaskRow(started).First).Not.ToContainTextAsync("Waiting for a session");
                });
                await desktop.TaskRow(started).First.ScrollIntoViewIfNeededAsync();
                await run.Shot("session-linked");
            });

            await run.PartAsync("a-cancelled-request-leaves-the-queue", async () =>
            {
                string? droppedRequest = null;
                await run.StepAsync("Given a second entry's request is Requested", async () =>
                {
                    await Interactive.ClickAsync(QueueIcon(desktop, dropped), QueueIcon(desktop, dropped).And(page.Locator("[data-queue-state='queued']")));
                    await ShowQueueAsync(desktop);
                    await Expect(QueueRow(desktop, dropped).GetByTestId("session-queue-meta")).ToContainTextAsync("Requested");
                    droppedRequest = await RequestOfAsync(mcp, droppedId!, cancellationToken);
                });
                await run.StepAsync("When the person presses Cancel on its row in the session queue", async () =>
                {
                    // A row's Cancel shows while the row is pointed at.
                    await QueueRow(desktop, dropped).HoverAsync();
                    await QueueRow(desktop, dropped).GetByTestId("session-queue-cancel").ClickAsync();
                });
                await run.StepAsync("Then the request is Cancelled and its row leaves the queue", async () =>
                {
                    await Expect(QueueRow(desktop, dropped)).ToHaveCountAsync(0, new() { Timeout = 30_000 });
                    Assert.Equal("cancelled", await StateOfAsync(mcp, droppedRequest!, cancellationToken));
                });
                await run.Shot("request-cancelled");
            });
        }
        finally
        {
            await ArchiveAsync(mcp, [startedId, droppedId]);
            if (!flagWasOn) await DisableFlagAsync(desktop);
        }

        await run.FinishAsync(cancellationToken);
    }

    [GeneratedRegex("^Session requests")]
    private static partial Regex SessionRequestsFlag();

    private static ILocator QueueIcon(DesktopHarness desktop, string title) =>
        desktop.TaskRow(title).First.GetByTestId("row-queue-session");

    private static ILocator QueueRow(DesktopHarness desktop, string title) =>
        desktop.Page.GetByTestId("session-queue-row").Filter(new LocatorFilterOptions { HasText = title });

    /// <summary>The session queue is docked beside the list on a wide screen and folded
    /// onto the filter bar on a narrow one; folded, its chip opens it.</summary>
    private static async Task ShowQueueAsync(DesktopHarness desktop)
    {
        var rows = desktop.Page.GetByTestId("session-queue-row");
        var chip = desktop.Page.GetByTestId("session-queue-button");
        await Interactive.RepeatAsync(
            async () =>
            {
                if (!await rows.First.IsVisibleAsync() && await chip.IsVisibleAsync()) await chip.ClickAsync();
            },
            () => rows.First.IsVisibleAsync(),
            "showing the session queue");
    }

    private static async Task<string> FileAsync(HarnessMcp mcp, string title, CancellationToken cancellationToken)
    {
        var filed = await mcp.CallAsync("create_item", new JsonObject
        {
            ["rawText"] = $"# {title}\n`prompt` `!ready` `repo:{Repository}`\n\n{Instructions}\n"
        }, cancellationToken);
        return filed["id"]?.GetValue<string>() ?? throw new InvalidOperationException($"create_item answered no id: {filed.ToJsonString()}");
    }

    /// <summary>The dispatcher's long poll, answered at once while there is work.
    /// The listener needs no token on the harness.</summary>
    private static async Task<JsonNode> WaitAsync(IPage page, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { BaseAddress = new Uri(new Uri(page.Url).GetLeftPart(UriPartial.Authority)), Timeout = TimeSpan.FromSeconds(70) };
        using var response = await http.GetAsync(new Uri("/session-requests/wait", UriKind.Relative), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.IsSuccessStatusCode && body.Length > 0, $"The wait answered {(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!;
    }

    private static async Task<JsonArray> RequestsAsync(HarnessMcp mcp, CancellationToken cancellationToken) =>
        (await mcp.CallAsync("list_session_requests", [], cancellationToken))["requests"]?.AsArray() ?? [];

    private static async Task<string> StateOfAsync(HarnessMcp mcp, string requestId, CancellationToken cancellationToken) =>
        (await RequestsAsync(mcp, cancellationToken)).FirstOrDefault(r => r?["id"]?.GetValue<string>() == requestId)?["state"]?.GetValue<string>() ?? "";

    /// <summary>The open request on one entry.</summary>
    private static async Task<string> RequestOfAsync(HarnessMcp mcp, string entryId, CancellationToken cancellationToken) =>
        (await RequestsAsync(mcp, cancellationToken))
            .FirstOrDefault(r => r?["entryId"]?.GetValue<string>() == entryId && r["state"]?.GetValue<string>() == "requested")?["id"]?.GetValue<string>()
        ?? throw new InvalidOperationException($"No Requested request names entry {entryId}.");

    private static async Task<bool> FlagIsOnAsync(DesktopHarness desktop)
    {
        await desktop.OpenSettingsAsync("features");
        return await desktop.Page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { NameRegex = SessionRequestsFlag() }).IsCheckedAsync();
    }

    private static async Task DisableFlagAsync(DesktopHarness desktop)
    {
        try
        {
            await desktop.OpenSettingsAsync("features");
            var toggle = desktop.Page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { NameRegex = SessionRequestsFlag() });
            await Interactive.RepeatAsync(
                async () =>
                {
                    if (await toggle.IsCheckedAsync()) await toggle.ClickAsync();
                },
                async () => !await toggle.IsCheckedAsync(),
                "turning session requests off again");
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            TestContext.Current.SendDiagnosticMessage($"Could not turn session requests off again: {exception.Message}");
        }
    }

    /// <summary>Archives what the walk filed. The lifecycle reaches archived only
    /// through done; a move it does not draw from where the entry stands changes nothing.</summary>
    private static async Task ArchiveAsync(HarnessMcp mcp, IEnumerable<string?> ids)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        foreach (var id in ids.OfType<string>())
        {
            try
            {
                foreach (var status in new[] { "ready", "in_progress", "done", "archived" })
                    await mcp.CallAsync("transition", new JsonObject { ["id"] = id, ["repository"] = Repository, ["status"] = status }, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
            {
                TestContext.Current.SendDiagnosticMessage($"Could not archive {id}: {exception.Message}");
            }
        }
    }
}
