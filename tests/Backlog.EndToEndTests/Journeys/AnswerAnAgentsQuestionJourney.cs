using System.Globalization;
using System.Text.Json.Nodes;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/notifications/scenarios.md#answer-an-agents-question</c>:
/// an agent asks over the desktop's MCP endpoint, the person answers one question in the
/// centre and one from the paired phone, and the agent withdraws a third.
///
/// <para>The questions are stamped with the run's time, so the centre is only ever
/// asked about this run's rows in the shared workspace; every one still open at the
/// end is closed, pass or fail.</para>
/// </summary>
[Journey(".devbook/domain/notifications/scenarios.md#answer-an-agents-question", "f33ce1da")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed class AnswerAnAgentsQuestionJourney
{
    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Answer_an_agents_question()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var devices = await PairedDevices.OpenAsync(cancellationToken);
        var run = JourneyRun.Start<AnswerAnAgentsQuestionJourney>(devices.Desktop.Page);
        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var asked = new List<Guid>();
        Guid migration = default, preview = default, rerun = default;

        try
        {
            await devices.PairAsync();
            await devices.HideSettledAsync();

            await run.PartAsync("an-agents-question-waits-in-the-centre", async () =>
            {
                await run.StepAsync("Given an agent on the desktop asks \"Run the migration against staging?\" with the choices Yes and No", async () =>
                {
                    migration = await devices.AskAsync($"Run the migration against staging? {token}", cancellationToken);
                    asked.Add(migration);
                });
                await run.StepAsync("When the person opens the centre", () => devices.ShowCentreAsync());
                await run.StepAsync("Then it lists the question as open", async () =>
                {
                    await Expect(devices.Row(migration)).ToBeVisibleAsync();
                    await Expect(devices.Row(migration).GetByTestId("notification-row-badge")).ToHaveTextAsync("Question");
                });
                await run.StepAsync("And no settled notification is listed", async () =>
                {
                    await Expect(devices.Centre.GetByTestId("notification-centre-show-settled")).ToHaveAttributeAsync("aria-pressed", "false");
                    var rows = devices.Centre.GetByTestId("notification-list").Locator("[class*='notification-list__row--']");
                    var classes = await rows.EvaluateAllAsync<string[]>("rows => rows.map(r => r.className)");
                    Assert.All(classes, css => Assert.Contains("notification-list__row--open", css, StringComparison.Ordinal));
                });
                await run.Shot("question-in-centre");
            });

            await run.PartAsync("an-answer-given-in-the-centre-stays-in-view", async () =>
            {
                await run.StepAsync("Given the agent also asks \"Deploy the preview?\" with the choices Yes and No", async () =>
                {
                    preview = await devices.AskAsync($"Deploy the preview? {token}", cancellationToken);
                    asked.Add(preview);
                    await Expect(devices.Row(preview)).ToBeVisibleAsync(new() { Timeout = 30_000 });
                });
                await run.StepAsync("And the person picked that second question in the centre", async () =>
                {
                    await Interactive.ClickAsync(devices.Row(preview), devices.Detail.GetByTestId("notification-card-choice-No"));
                    await Expect(devices.Row(preview)).ToHaveAttributeAsync("aria-current", "true");
                });
                await run.StepAsync("When they press No on it", () =>
                    devices.Detail.GetByTestId("notification-card-choice-No").ClickAsync());
                await run.StepAsync("Then its row reads Answered with \"No\" and stays picked", async () =>
                {
                    await Expect(devices.Row(preview).GetByTestId("notification-row-badge")).ToHaveTextAsync("Answered", new() { Timeout = 15_000 });
                    await Expect(devices.Row(preview).GetByTestId("notification-row-answer")).ToContainTextAsync("No");
                    await Expect(devices.Row(preview)).ToHaveAttributeAsync("aria-current", "true");
                });
                await run.Shot("answered-in-centre");
            });

            await run.PartAsync("a-reply-from-the-phone-settles-the-question", async () =>
            {
                await run.StepAsync("Given the paired phone holds the agent's first question, still open", () =>
                    devices.OnPhoneEventuallyAsync(
                        migration,
                        () => PairedDevices.ShowsAsync(devices.Phone.Page.GetByTestId("notification-choice-Yes")),
                        "the phone to hold the first question with its choices"));
                await run.StepAsync("When the person taps Yes on the phone", () =>
                    devices.Phone.Page.GetByTestId("notification-choice-Yes").ClickAsync());
                await run.StepAsync("Then the desktop accepts the reply as the answer", () =>
                    devices.OnPhoneEventuallyAsync(
                        migration,
                        async () => await devices.StatusAsync(migration, cancellationToken) == "answered",
                        "the desktop to accept the phone's reply"));
                await run.StepAsync("And the phone shows \"Answered from this phone\"", async () =>
                {
                    await devices.OnPhoneEventuallyAsync(
                        migration,
                        async () => await devices.PhoneCard.GetAttributeAsync("data-standing") == "answered-here",
                        "the phone to read answered from it");
                    await Expect(devices.Phone.Page.GetByTestId("notification-standing")).ToContainTextAsync("Answered from this phone");
                });
                run.Watch(devices.Phone.Page);
                await run.Shot("answered-from-phone");
                run.Watch(devices.Desktop.Page);
            });

            await run.PartAsync("a-question-the-agent-withdraws-reads-closed", async () =>
            {
                await run.StepAsync("Given the agent asks \"Rerun the flaky test?\" with the choices Yes and No", async () =>
                {
                    rerun = await devices.AskAsync($"Rerun the flaky test? {token}", cancellationToken);
                    asked.Add(rerun);
                    await devices.OnPhoneEventuallyAsync(
                        rerun,
                        () => PairedDevices.ShowsAsync(devices.Phone.Page.GetByTestId("notification-choice-Yes")),
                        "the phone to hold the third question with its choices");
                });
                await run.StepAsync("When the agent closes that question", () =>
                    devices.Mcp.CallAsync("close", new JsonObject { ["id"] = rerun.ToString("D"), ["reason"] = "Decided without it" }, cancellationToken));
                await run.StepAsync("Then the centre and the phone show it as Closed", async () =>
                {
                    // The phone still drew the question's choices when it was withdrawn: the
                    // reply it sends now is the one the owner turns away.
                    await devices.Phone.Page.GetByTestId("notification-choice-Yes").ClickAsync();
                    await devices.OnPhoneEventuallyAsync(
                        rerun,
                        async () => await devices.PhoneCard.GetAttributeAsync("data-standing") == "closed",
                        "the phone to read closed");
                    await devices.ShowCentreAsync();
                    await Interactive.RepeatAsync(
                        async () =>
                        {
                            var settled = devices.Centre.GetByTestId("notification-centre-show-settled");
                            if (await settled.GetAttributeAsync("aria-pressed") != "true") await settled.ClickAsync();
                        },
                        () => devices.Row(rerun).IsVisibleAsync(),
                        "the withdrawn question listed under Show settled");
                    await devices.Row(rerun).ClickAsync();
                    await Expect(devices.Row(rerun).GetByTestId("notification-row-badge")).ToHaveTextAsync("Closed");
                });
                await run.StepAsync("And a reply sent afterwards is rejected as closed", async () =>
                {
                    Assert.Equal("closed", await devices.StatusAsync(rerun, cancellationToken));
                    await Expect(devices.Detail.GetByTestId("notification-card-choice-Yes")).ToHaveCountAsync(0);
                });
                await run.Shot("question-closed");
            });
        }
        finally
        {
            foreach (var id in asked)
            {
                try
                {
                    await devices.Mcp.CallAsync("close", new JsonObject { ["id"] = id.ToString("D"), ["reason"] = "Journey run over" }, cancellationToken);
                }
                catch (Exception exception)
                {
                    TestContext.Current.SendDiagnosticMessage($"Could not close {id}: {exception.Message}");
                }
            }
        }

        await run.FinishAsync(cancellationToken);
    }
}
