using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/notifications/scenarios.md#approve-a-run-from-the-phone</c>:
/// a delivery run filed over the desktop's MCP endpoint, as a flow files it, reaches
/// Personal Validation with a draft pull request and two screenshots; the paired phone
/// shows the approval question with both, and an Approve tapped there is the run's
/// decision.
///
/// <para>The run's worktree is a temporary folder holding the two screenshots, and the
/// pull request a number no pull request has, so it never reads merged. The run is
/// finished and the folder deleted, pass or fail.</para>
/// </summary>
[Journey(".devbook/domain/notifications/scenarios.md#approve-a-run-from-the-phone", "720b91e4")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class ApproveARunFromThePhoneJourney
{
    private const string PullRequest = "https://github.com/JSdotNet/Backlog/pull/999999";

    private static readonly string[] Stages = ["Verify", "Ready", "Personal Validation", "Create Pull Request"];

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Approve_a_run_from_the_phone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var devices = await PairedDevices.OpenAsync(cancellationToken);
        var run = JourneyRun.Start<ApproveARunFromThePhoneJourney>(devices.Desktop.Page);
        var title = $"Approve from the phone {DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture)}";
        using var worktree = new TemporaryDirectory($"backlog-e2e-approve-{DateTime.Now:MMdd-HHmmss}");
        string? runId = null;
        Guid question = default;

        try
        {
            await devices.Desktop.EnableFeatureAsync(SessionsFeature());
            await devices.PairAsync();

            await run.PartAsync("the-run-asks-to-be-approved", async () =>
            {
                await run.StepAsync("Given a delivery run on the desktop with a draft pull request and two screenshots", async () =>
                {
                    await devices.ShowCentreAsync();
                    await devices.Desktop.Page.ScreenshotAsync(new() { Path = Path.Combine(worktree.Path, "centre.png") });
                    await devices.Desktop.ShowInboxAsync();
                    await devices.Desktop.Page.ScreenshotAsync(new() { Path = Path.Combine(worktree.Path, "inbox.png") });

                    var started = await devices.Mcp.CallAsync("start_run", new JsonObject
                    {
                        ["worktree"] = worktree.Path,
                        ["skillId"] = "flow-code",
                        ["title"] = title,
                        ["stages"] = new JsonArray([.. Stages.Select(stage => (JsonNode)stage)]),
                        ["repo"] = "JSdotNet/Backlog",
                    }, cancellationToken);
                    runId = started["runId"]!.GetValue<string>();

                    await UpdateAsync(devices, worktree.Path, runId, 0, "done", "Two journeys passed.", new JsonObject
                    {
                        ["scenarios"] = new JsonArray(new JsonObject
                        {
                            ["name"] = "approve-a-run-from-the-phone",
                            ["status"] = "pass",
                            ["evidence"] = new JsonArray("centre.png", "inbox.png"),
                        }),
                    }, cancellationToken);
                    await UpdateAsync(devices, worktree.Path, runId, 1, "done", "Ready for review.", [], cancellationToken);
                });
                await run.StepAsync("When its Personal Validation stage reports its handoff", () =>
                    UpdateAsync(devices, worktree.Path, runId!, 2, "in_progress", "Approve when the screenshots look right.", new JsonObject
                    {
                        ["links"] = new JsonArray(new JsonObject { ["label"] = "Draft pull request", ["url"] = PullRequest }),
                    }, cancellationToken));
                await run.StepAsync("Then the desktop asks the run's approval question with the handoff as its body", async () =>
                {
                    await devices.ShowCentreAsync();
                    var row = devices.Centre.GetByTestId("notification-list").Locator("[data-testid^='notification-row-']").Filter(new LocatorFilterOptions { HasText = title });
                    await Expect(row).ToHaveCountAsync(1, new() { Timeout = 30_000 });
                    var testId = await row.GetAttributeAsync("data-testid");
                    question = Guid.ParseExact(testId!["notification-row-".Length..], "N");
                    await row.ClickAsync();
                    await Expect(devices.Detail.GetByTestId("notification-card-body")).ToContainTextAsync("Approve when the screenshots look right.");
                });
                await run.StepAsync("And the body opens with the pull request under \"Pull request\"", async () =>
                {
                    var body = devices.Detail.GetByTestId("notification-card-body");
                    await Expect(body.GetByRole(AriaRole.Heading).First).ToHaveTextAsync("Pull request");
                    await Expect(body.Locator($"a[href='{PullRequest}']")).ToBeVisibleAsync();
                });
                await run.Shot("run-asks-approval");
            });

            await run.PartAsync("the-phone-shows-the-runs-screenshots", async () =>
            {
                await run.StepAsync("Given the paired phone pulled the approval question", () =>
                    devices.OnPhoneEventuallyAsync(
                        question,
                        () => PairedDevices.ShowsAsync(devices.Phone.Page.GetByTestId("notification-choice-approve")),
                        "the phone to hold the approval question"));
                await run.StepAsync("When the person opens it on the phone", () => devices.OpenOnPhoneAsync(question));
                await run.StepAsync("Then the phone shows both screenshots above the handoff", async () =>
                {
                    await devices.OnPhoneEventuallyAsync(
                        question,
                        async () => await devices.Phone.Page.GetByTestId("notification-body").Locator("img").CountAsync() == 2,
                        "the phone to show both screenshots");
                    var above = await devices.Phone.Page.GetByTestId("notification-body").EvaluateAsync<bool>(
                        """
                        body => {
                            const images = [...body.querySelectorAll('img')];
                            const handoff = [...body.querySelectorAll('h1, h2, h3, h4, h5, h6, [role=heading]')].find(h => h.textContent.trim() === 'Handoff');
                            return !!handoff && images.every(img => img.compareDocumentPosition(handoff) & Node.DOCUMENT_POSITION_FOLLOWING);
                        }
                        """);
                    Assert.True(above, "Both screenshots should come before the handoff.");
                });
                run.Watch(devices.Phone.Page);
                await run.Shot("phone-shows-screenshots");
            });

            await run.PartAsync("an-approval-from-the-phone-is-the-runs-decision", async () =>
            {
                await run.StepAsync("Given the approval question is open on the phone", () =>
                    Expect(devices.Phone.Page.GetByTestId("notification-choice-approve")).ToBeVisibleAsync());
                await run.StepAsync("When the person taps Approve", () =>
                    devices.Phone.Page.GetByTestId("notification-choice-approve").ClickAsync());
                await run.StepAsync("Then the desktop accepts the reply as the answer", () =>
                    devices.OnPhoneEventuallyAsync(
                        question,
                        async () => Approved().IsMatch(await RunAsync(devices, worktree.Path, runId!, cancellationToken)),
                        "the desktop to accept the phone's Approve"));
                await run.StepAsync("And the run's Personal Validation records the approval", async () =>
                {
                    Assert.Contains("Approved from a Backlog notification.", await RunAsync(devices, worktree.Path, runId!, cancellationToken), StringComparison.Ordinal);
                    await devices.OnPhoneEventuallyAsync(
                        question,
                        async () => await devices.PhoneCard.GetAttributeAsync("data-standing") == "answered-here",
                        "the phone to read answered from it");
                });
                await run.Shot("approved-from-phone");
            });
        }
        finally
        {
            if (runId is not null)
            {
                try
                {
                    await devices.Mcp.CallAsync("finish_run", new JsonObject { ["worktree"] = worktree.Path, ["runId"] = runId, ["status"] = "done" }, cancellationToken);
                }
                catch (Exception exception)
                {
                    TestContext.Current.SendDiagnosticMessage($"Could not finish run {runId}: {exception.Message}");
                }
            }
        }

        await run.FinishAsync(cancellationToken);
    }

    private static async Task<string> RunAsync(PairedDevices devices, string worktree, string runId, CancellationToken cancellationToken) =>
        (await devices.Mcp.CallAsync("get_run", new JsonObject { ["worktree"] = worktree, ["runId"] = runId }, cancellationToken)).ToJsonString();

    private static async Task UpdateAsync(PairedDevices devices, string worktree, string runId, int stage, string status, string output, JsonObject extra, CancellationToken cancellationToken)
    {
        var update = new JsonObject { ["worktree"] = worktree, ["runId"] = runId, ["stageIndex"] = stage, ["status"] = status, ["output"] = output };
        foreach (var (key, value) in extra.ToList())
        {
            extra.Remove(key);
            update[key] = value;
        }

        await devices.Mcp.CallAsync("update_stage", update, cancellationToken);
    }

    [GeneratedRegex("\"decision\"\\s*:\\s*\"approved\"")]
    private static partial Regex Approved();

    [GeneratedRegex("^Sessions", RegexOptions.IgnoreCase)]
    private static partial Regex SessionsFeature();
}
