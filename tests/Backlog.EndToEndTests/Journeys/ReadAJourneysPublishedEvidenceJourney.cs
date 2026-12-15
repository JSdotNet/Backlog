using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/devbook/scenarios.md#read-a-journeys-published-evidence</c>:
/// a reader of <c>backlog</c>'s own devbook sees what its evidence branch proves.
///
/// <para>It reads this journey's own previous run, published on <c>evidence/main</c>
/// by <c>publish-evidence</c>, so its first walk in a repository finds nothing to
/// read and fails the parts that need it; that run, published, is what the next walk
/// reads. The Devbook pane reads <c>backlog</c>'s devbook from its clone, which for the
/// harness is this worktree, and its evidence from GitHub.</para>
///
/// <para>The fourth part files a finished delivery run through the harness's
/// <c>/mcp</c> for a temporary folder that it then deletes — the worktree gone — and
/// deletes the run folder the surface filed for it, pass or fail.</para>
/// </summary>
[Journey(".devbook/domain/devbook/scenarios.md#read-a-journeys-published-evidence", "de19f666")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class ReadAJourneysPublishedEvidenceJourney
{
    private const string Alias = "backlog";

    private const string FullName = "JSdotNet/Backlog";

    private const string EvidenceRef = "evidence/main";

    /// <summary>The journey's run folder below a published run's <c>journeys/</c>.</summary>
    private const string RunFolder = ".devbook/domain/devbook/scenarios/read-a-journeys-published-evidence";

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Read_a_journeys_published_evidence()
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
        var run = JourneyRun.Start<ReadAJourneysPublishedEvidenceJourney>(desktop.Page);
        var published = await PublishedRunAsync(cancellationToken);

        await run.PartAsync("the-scenarios-page-shows-the-published-run", async () =>
        {
            await run.StepAsync("Given `backlog`'s evidence branch holds a run of this journey", () =>
            {
                Assert.True(published.Folder is not null, $"{EvidenceRef} holds no run of this journey yet; publish one (.agents/skills/publish-evidence.md).");
                return Task.CompletedTask;
            });
            await run.StepAsync("When the reader opens the devbook context's scenarios file in the Domain view", () => OpenDevbookFileAsync(desktop, "Scenarios"));
            await run.StepAsync("Then the journey shows the published run's outcome for each part", async () =>
            {
                // The published run is the one at the branch's head: a run read from
                // an older fetch names its own commit until the pane fetches again.
                var outcomes = ScenarioPage(desktop).GetByTestId("devbook-scenario-part-outcome");
                await Expect(outcomes).ToHaveCountAsync(4);
                await Expect(ScenarioPage(desktop).GetByTestId("devbook-scenario-shot-source").First)
                    .ToHaveTextAsync(new Regex($"evidence @{published.Commit[..7]}$"), new() { Timeout = 120_000 });
                await Expect(ScenarioPage(desktop)).Not.ToHaveAttributeAsync("data-state", "never-run");
                foreach (var outcome in await outcomes.AllAsync())
                    await Expect(outcome).Not.ToHaveTextAsync("Never run");
            });
            await ScenarioPage(desktop).ScrollIntoViewIfNeededAsync();
            await run.Shot("published-run");
        });

        await run.PartAsync("a-screenshot-names-the-evidence-commit-it-came-from", async () =>
        {
            var shown = ScenarioPage(desktop).Locator("[data-testid='devbook-scenario-shot'][data-kind='shown']").First;
            await run.StepAsync("When the reader looks at a screenshot of the published run", () =>
            {
                Assert.True(published.Folder is not null, $"{EvidenceRef} holds no run of this journey to show.");
                return shown.ScrollIntoViewIfNeededAsync(new() { Timeout = 60_000 });
            });
            await run.StepAsync("Then the picture is drawn", async () =>
            {
                var image = shown.GetByTestId("devbook-scenario-shot-image");
                await Expect(image).ToBeVisibleAsync();
                await Interactive.EventuallyAsync(
                    async () => await image.EvaluateAsync<bool>("img => img.complete && img.naturalWidth > 0"),
                    TimeSpan.FromSeconds(60),
                    "the published screenshot to load");
                await image.EvaluateAsync("img => img.decode()");
                await shown.EvaluateAsync("figure => figure.scrollIntoView({ block: 'center' })");
            });
            await run.StepAsync("And its source line ends `evidence @` and the evidence branch's short commit", () =>
                Expect(shown.GetByTestId("devbook-scenario-shot-source")).ToHaveTextAsync(new Regex($"evidence @{published.Commit[..7]}$")));
            await run.Shot("evidence-commit");
        });

        await run.PartAsync("a-requirement-shows-how-far-its-proof-reached", async () =>
        {
            // The Behaviour view, while on, folds a context's Requirements row into
            // its Behaviour row; the walk reads the requirements file as written,
            // and puts the flag back as it found it.
            var behaviourWasOn = await desktop.DisableFeatureAsync(BehaviourViewFeature());
            try
            {
                var passed = desktop.DevbookPane.Locator(".md-chapter-head")
                    .Filter(new LocatorFilterOptions { Has = desktop.Page.Locator("[data-testid='devbook-proof-mark'][data-rung='passed']") })
                    .Filter(new LocatorFilterOptions { HasTextRegex = new Regex("^\\s*Requirement:") })
                    .First;
                await run.StepAsync("Given the evidence branch holds a trace table in which a requirement's linked tests passed", async () =>
                {
                    var (exit, output) = await JourneyRun.RunAsync("git", ["ls-tree", "-r", "--name-only", published.Ref, "--"], cancellationToken);
                    Assert.True(exit == 0 && output.Split('\n').Any(path => path.EndsWith("/trace.json", StringComparison.Ordinal) && !path.StartsWith("branches/", StringComparison.Ordinal)),
                        $"{EvidenceRef} holds no trace table: {output}");
                });
                await run.StepAsync("When the reader opens the devbook context's requirements", async () =>
                {
                    await OpenDevbookFileAsync(desktop, "Requirements");
                    await Interactive.ClickAsync(desktop.DevbookPane.GetByRole(AriaRole.Button, new() { Name = "As written", Exact = true }), desktop.DevbookPane.Locator(".md-chapter-head").First);
                });
                await run.StepAsync("Then that requirement's heading carries a proof mark reading passed", async () =>
                {
                    await Expect(passed).ToBeVisibleAsync(new() { Timeout = 60_000 });
                    await Expect(passed.GetByTestId("devbook-proof-mark")).ToContainTextAsync("passed");
                    await passed.ScrollIntoViewIfNeededAsync();
                });
                await run.Shot("proof-mark");
            }
            finally
            {
                if (behaviourWasOn) await desktop.EnableFeatureAsync(BehaviourViewFeature());
            }
        });

        await run.PartAsync("a-finished-runs-screenshots-outlive-its-worktree", async () =>
        {
            var worktree = new TemporaryDirectory($"backlog-e2e-journey-{DateTime.Now:MMdd-HHmmss}");
            var folderName = Path.GetFileName(worktree.Path);
            var title = $"Published evidence {folderName}";
            string? viewBefore = null;
            try
            {
                string runId = "";
                await run.StepAsync("Given a finished delivery run whose Verify stage names the journey's published manifest", async () =>
                {
                    Assert.True(published.Folder is not null, $"{EvidenceRef} holds no run of this journey to name.");
                    runId = await FileFinishedRunAsync(appHost, worktree.Path, title, published, cancellationToken);
                });
                await run.StepAsync("And its worktree has been removed", () =>
                {
                    worktree.Dispose();
                    Assert.False(Directory.Exists(worktree.Path));
                    return Task.CompletedTask;
                });
                await run.StepAsync("When the reader opens the Verify stage's panel in Sessions", async () =>
                {
                    await desktop.EnableFeatureAsync(SessionsFeature());
                    await ScopeToBacklogAsync(desktop);
                    await desktop.ShowSessionsAsync();
                    viewBefore = await desktop.ChooseSessionsViewAsync("all");
                    await desktop.OpenRunStageAsync(folderName, runId, title, "Verify");
                });
                await run.StepAsync("Then its screenshots are drawn under \"From evidence @<commit> on evidence/main\"", async () =>
                {
                    // The first opening may land before the evidence branch is fetched;
                    // it then names the files, and a second opening draws them.
                    var stage = desktop.DeliveryRun(runId).Locator("[data-testid='sessions-stage'][data-stage='Verify']");
                    var toggle = stage.GetByTestId("sessions-stage-toggle");
                    var source = stage.GetByTestId("sessions-stage-frames-source");
                    await Interactive.EventuallyAsync(
                        async () =>
                        {
                            if (await source.CountAsync() > 0) return true;
                            await toggle.ClickAsync();
                            await Task.Delay(1_000);
                            if (await toggle.GetAttributeAsync("aria-expanded") != "true") await toggle.ClickAsync();
                            await Task.Delay(2_000);
                            return await source.CountAsync() > 0;
                        },
                        TimeSpan.FromMinutes(2),
                        "the Verify stage to draw its frames from the evidence branch");
                    await Expect(source).ToHaveTextAsync($"From evidence @{published.Commit[..7]} on {EvidenceRef}");
                    var frames = stage.GetByTestId("sessions-stage-frame");
                    await Expect(frames.First).ToBeVisibleAsync();
                    await frames.First.EvaluateAsync("img => img.decode()");
                    await source.EvaluateAsync("line => line.scrollIntoView({ block: 'start' })");
                });
                await run.Shot("verify-stage-evidence");
            }
            finally
            {
                if (viewBefore is not null)
                {
                    try
                    {
                        await desktop.ChooseSessionsViewAsync(viewBefore);
                    }
                    catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
                    {
                        TestContext.Current.SendDiagnosticMessage($"Could not put Sessions' Show back to {viewBefore}: {exception.Message}");
                    }
                }

                worktree.Dispose();
                DeleteRunsOf(folderName);
            }
        });

        await run.FinishAsync(cancellationToken);
    }

    /// <summary>The evidence branch as fetched now: its commit, and the run folder
    /// that holds this journey's run, <c>&lt;short-sha&gt;</c>, when one does.</summary>
    private sealed record Published(string Ref, string Commit, string? Folder);

    private static async Task<Published> PublishedRunAsync(CancellationToken cancellationToken)
    {
        const string local = "refs/remotes/origin/evidence/main";
        var (fetched, fetchOutput) = await JourneyRun.RunAsync("git", ["fetch", "-q", "origin", $"+refs/heads/{EvidenceRef}:{local}"], cancellationToken);
        if (fetched != 0)
        {
            TestContext.Current.SendDiagnosticMessage($"no {EvidenceRef}: {fetchOutput}");
            return new Published(local, "", null);
        }

        var (_, commit) = await JourneyRun.RunAsync("git", ["rev-parse", local], cancellationToken);
        var (_, paths) = await JourneyRun.RunAsync("git", ["ls-tree", "-r", "--name-only", local], cancellationToken);
        var folder = paths.Split('\n')
            .Select(path => path.Trim())
            .Where(path => path.EndsWith($"/journeys/{RunFolder}/run.json", StringComparison.Ordinal))
            .Select(path => path[..path.IndexOf('/', StringComparison.Ordinal)])
            .FirstOrDefault();
        TestContext.Current.SendDiagnosticMessage($"{EvidenceRef} @{commit}: this journey's run in {folder ?? "no folder"}");
        return new Published(local, commit.Trim(), folder);
    }

    /// <summary>Files a finished delivery run for <paramref name="worktree"/> whose
    /// Verify stage names the published manifest and the screenshots its run took,
    /// by file name — the way a flow's Verify reports them.</summary>
    private static async Task<string> FileFinishedRunAsync(AspireAppHost appHost, string worktree, string title, Published published, CancellationToken cancellationToken)
    {
        var (_, listing) = await JourneyRun.RunAsync("git", ["ls-tree", "--name-only", $"{published.Ref}:{published.Folder}/journeys/{RunFolder}"], cancellationToken);
        var evidence = new JsonArray($"{EvidenceRef}:{published.Folder}/manifest.json");
        foreach (var file in listing.Split('\n').Select(name => name.Trim()).Where(name => name.EndsWith(".png", StringComparison.Ordinal)))
            evidence.Add(file);

        using var mcp = await HarnessMcp.ConnectAsync(appHost, cancellationToken);
        var started = await mcp.CallAsync("start_run", new JsonObject
        {
            ["worktree"] = worktree,
            ["skillId"] = "flow-code",
            ["title"] = title,
            ["stages"] = new JsonArray("Scope", "Implement", "Verify"),
            ["repo"] = FullName
        }, cancellationToken);
        var runId = started["runId"]!.GetValue<string>();

        for (var stage = 0; stage < 3; stage++)
        {
            var update = new JsonObject { ["worktree"] = worktree, ["runId"] = runId, ["stageIndex"] = stage, ["status"] = "done" };
            if (stage == 2)
            {
                update["scenarios"] = new JsonArray(new JsonObject
                {
                    ["name"] = "read-a-journeys-published-evidence",
                    ["status"] = "pass",
                    ["notes"] = "The journey's published run",
                    ["evidence"] = evidence
                });
            }

            await mcp.CallAsync("update_stage", update, cancellationToken);
        }

        try
        {
            await mcp.CallAsync("finish_run", new JsonObject { ["worktree"] = worktree, ["runId"] = runId, ["status"] = "done" }, cancellationToken);
        }
        catch (System.Text.Json.JsonException)
        {
            // finish_run answers no JSON body; the run is closed all the same.
        }

        TestContext.Current.SendDiagnosticMessage($"filed run {runId} for {worktree} naming {evidence.ToJsonString()}");
        return runId;
    }

    /// <summary>Opens one file of the devbook context in the Domain view of
    /// <c>backlog</c>'s devbook.</summary>
    private static async Task OpenDevbookFileAsync(DesktopHarness desktop, string file)
    {
        await ScopeToBacklogAsync(desktop);
        await desktop.ShowDevbookAsync();
        await desktop.OpenAreaAsync("Domain");

        var context = desktop.DevbookPane.Locator(".devbook-menu__item").Filter(new LocatorFilterOptions { HasTextRegex = new Regex("^\\s*Devbook\\s*$") }).First;
        var row = desktop.DevbookMenuFile(file).First;
        await Interactive.RepeatAsync(
            async () =>
            {
                if (await row.IsVisibleAsync()) return;
                await context.ClickAsync();
            },
            () => row.IsVisibleAsync(),
            "unfolding the devbook context");
        await Interactive.RepeatAsync(
            () => row.ClickAsync(),
            async () => await row.GetAttributeAsync("aria-current") is "page" or "true" || await row.Locator("[aria-current]").CountAsync() > 0
                        || (file == "Scenarios" ? await ScenarioPage(desktop).CountAsync() > 0 : await desktop.DevbookPane.GetByRole(AriaRole.Heading, new() { Name = file, Exact = true }).CountAsync() > 0),
            $"opening the devbook context's {file}");
    }

    /// <summary>This journey's run above the scenarios file: the file draws one per
    /// journey it holds, so the page is the one that lists this journey's first part.</summary>
    private static ILocator ScenarioPage(DesktopHarness desktop) =>
        desktop.DevbookPane.GetByTestId("devbook-scenario-page").Filter(new LocatorFilterOptions
        {
            Has = desktop.Page.Locator("[data-testid='devbook-scenario-part'][data-anchor='the-scenarios-page-shows-the-published-run']")
        });

    /// <summary>Presses <c>backlog</c>'s chip alone, from the Tasks view: the
    /// Devbook, when it has the screen, hides the view's filters.</summary>
    private static async Task ScopeToBacklogAsync(DesktopHarness desktop)
    {
        await desktop.CloseDevbookAsync();
        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();
        await desktop.PressScopeChipAsync(desktop.RepositoryChip(Alias));
    }

    /// <summary>Deletes the run folders the surface filed for this part's temporary
    /// worktree, <c>~/.claude/backlog/&lt;leaf&gt;-&lt;hash&gt;/</c>: the leaf is a
    /// name no other worktree has.</summary>
    private static void DeleteRunsOf(string leaf)
    {
        var dashboard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "backlog");
        if (!Directory.Exists(dashboard)) return;

        foreach (var folder in Directory.EnumerateDirectories(dashboard, $"{leaf}*"))
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                TestContext.Current.SendDiagnosticMessage($"removed the run folder {folder}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                TestContext.Current.SendDiagnosticMessage($"Could not remove the run folder {folder}: {exception.Message}. Delete it by hand.");
            }
        }
    }

    [GeneratedRegex(@"^Sessions\b")]
    private static partial Regex SessionsFeature();

    [GeneratedRegex("^Behaviour view")]
    private static partial Regex BehaviourViewFeature();
}
