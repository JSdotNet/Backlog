using System.Globalization;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/sync/scenarios.md#keep-one-backlog-on-the-desktop-and-the-phone</c>:
/// the phone paired to the desktop, a step the desktop adds found on the phone, a step the
/// phone ticks found done on the desktop, and two edits to one task made while the sync
/// service is away ending on the later one on both.
///
/// <para>It takes the <c>sync</c> resource away and back through the Aspire CLI, as the
/// capture journey does, starts it again whatever happens, and declares the phone's Polly
/// timeouts while it is away to the suite's error check.</para>
/// </summary>
[Journey(".devbook/domain/sync/scenarios.md#keep-one-backlog-on-the-desktop-and-the-phone", "4a037558")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed class KeepOneBacklogOnTheDesktopAndThePhoneJourney
{
    private const string Sync = "sync";

    private static readonly TimeSpan Flush = TimeSpan.FromMinutes(3);

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Keep_one_backlog_on_the_desktop_and_the_phone()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("BACKLOG_E2E") == "1",
            "Browser end-to-end tests run against a running AppHost; set BACKLOG_E2E=1 to run them (tests/Backlog.EndToEndTests/README.md).");

        var cancellationToken = TestContext.Current.CancellationToken;
        var appHost = AspireAppHost.ForThisWorktree();
        foreach (var resource in new[] { "cosmos", "storage", Sync, DesktopHarness.Resource, PhoneHarness.Resource })
        {
            await appHost.WaitHealthyAsync(resource, TimeSpan.FromMinutes(10), cancellationToken);
        }

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("BACKLOG_E2E_HEADED") != "1",
            Channel = Environment.GetEnvironmentVariable("BACKLOG_E2E_BROWSER_CHANNEL") is { Length: > 0 } channel ? channel : null,
        });

        await PhoneHarness.ResetAsync(appHost, cancellationToken);
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        await desktop.EnableSyncAsync();
        var phone = await PhoneHarness.OpenAsync(browser, appHost, cancellationToken);
        var run = JourneyRun.Start<KeepOneBacklogOnTheDesktopAndThePhoneJourney>(desktop.Page);

        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var task = $"Pack the demo laptop {token}";
        var step = $"Charge the clicker {token}";
        var note = $"Bring the HDMI adapter {token}";
        var pairedHere = desktop.Page.GetByTestId("devices-row").Filter(new LocatorFilterOptions { HasText = "Paired by this device" });
        var syncStopped = false;
        long? offlineFrom = null;

        async Task OnDesktopEventuallyAsync(Func<Task<bool>> check, string what) =>
            await Interactive.EventuallyAsync(
                async () =>
                {
                    await desktop.SyncNowAsync();
                    return await check();
                },
                Flush,
                what);

        async Task OnPhoneEventuallyAsync(Func<Task<bool>> check, string what) =>
            await Interactive.EventuallyAsync(
                async () =>
                {
                    await phone.ReloadAsync("", "Today");
                    await Task.Delay(1_000);
                    return await check();
                },
                Flush,
                what);

        // My Day, read fresh. A My Day of one status draws no status filter for the
        // harness to set, so a filter it cannot find is let go: My Day is picked first.
        async Task ShowMyDayAsync()
        {
            try
            {
                await desktop.ShowMyDayAsync();
            }
            catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
            {
            }

            await Task.Delay(1_000);
            await desktop.ShowCompletedAsync();
        }

        // The desktop's open entry, read fresh, so the panel reads the stored body.
        async Task OpenOnDesktopAsync()
        {
            await ShowMyDayAsync();
            await desktop.OpenTaskAsync(task);
        }

        try
        {
            await run.PartAsync("the-phone-joins-the-desktops-backlog", async () =>
            {
                var before = 0;
                var code = "";
                await run.StepAsync("Given the desktop's Devices page showed a pairing code", async () =>
                {
                    code = await desktop.IssuePairingCodeAsync();
                    await desktop.Page.GetByTestId("devices-rows").WaitForAsync(new LocatorWaitForOptions { Timeout = 30_000 });
                    before = await pairedHere.CountAsync();
                });
                await run.StepAsync("When the person enters the code on the phone", async () =>
                {
                    await phone.Page.BringToFrontAsync();
                    await phone.PairAsync(code);
                });
                await run.StepAsync("Then the phone reads Synced", async () =>
                {
                    await Interactive.EventuallyAsync(async () => await phone.SyncStateAsync() == "synced", Flush, "the phone to read synced");
                    await Expect(phone.SyncStatus).ToContainTextAsync("Synced");
                });
                await run.StepAsync("And the desktop's Devices page lists one more device paired by this device", () =>
                    Interactive.EventuallyAsync(
                        async () =>
                        {
                            await desktop.OpenSettingsAsync("devices");
                            await desktop.Page.GetByTestId("devices-rows").WaitForAsync(new LocatorWaitForOptions { Timeout = 30_000 });
                            return await pairedHere.CountAsync() == before + 1;
                        },
                        Flush,
                        "the desktop's device list to name the phone"));
                await run.Shot("phone-paired");
            });

            await run.PartAsync("a-step-added-on-the-desktop-is-on-the-phone", async () =>
            {
                await run.StepAsync("Given a task for today the phone added, \"Pack the demo laptop\"", async () =>
                {
                    await phone.OpenCaptureAsync();
                    await phone.CaptureAsync("today", task);
                    await phone.CloseCaptureAsync();
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await ShowMyDayAsync();
                            return await ShowsAsync(desktop.TaskRow(task));
                        },
                        "the phone's task to reach the desktop's My Day");
                });
                await run.StepAsync("When the person gives it the step \"Charge the clicker\" on the desktop", async () =>
                {
                    await desktop.OpenTaskAsync(task);
                    await desktop.AddStepsAsync(step);
                    await desktop.BodyEditor.BlurAsync();
                    await Interactive.EventuallyAsync(
                        async () =>
                        {
                            await OpenOnDesktopAsync();
                            return !await desktop.IsStepDoneAsync(step);
                        },
                        TimeSpan.FromSeconds(60),
                        "the step to be saved with the task");
                    await desktop.SyncNowAsync();
                });
                await run.StepAsync("Then the phone's page for the task lists the step, open", async () =>
                {
                    run.Watch(phone.Page);
                    await phone.Page.BringToFrontAsync();
                    await OnPhoneEventuallyAsync(
                        async () =>
                        {
                            await phone.OpenTaskAsync(task);
                            return await ShowsAsync(phone.Step(step), 5_000);
                        },
                        "the desktop's step to reach the phone");
                    await Expect(phone.Step(step)).ToHaveAttributeAsync("data-done", "false");
                });
                await run.Shot("step-on-phone");
            });

            await run.PartAsync("a-step-ticked-on-the-phone-is-done-on-the-desktop", async () =>
            {
                await run.StepAsync("When the person ticks \"Charge the clicker\" on the phone", async () =>
                {
                    await phone.TickStepAsync(step);
                    await Interactive.EventuallyAsync(
                        async () => await phone.Page.GetByTestId("task-detail-waiting").CountAsync() == 0,
                        Flush,
                        "the step tick to leave the phone");
                });
                await run.StepAsync("Then the desktop shows the step done", async () =>
                {
                    run.Watch(desktop.Page);
                    await desktop.Page.BringToFrontAsync();
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await OpenOnDesktopAsync();
                            return await desktop.IsStepDoneAsync(step);
                        },
                        "the phone's step tick to reach the desktop");
                });
                await run.Shot("step-done-on-desktop");
            });

            await run.PartAsync("two-edits-made-apart-end-on-the-later-one", async () =>
            {
                await run.StepAsync("Given the sync service cannot be reached", async () =>
                {
                    // The phone's Today is loaded before sync goes: a page loaded from its
                    // address pulls while it prerenders, and with the service away that pull
                    // waits out its timeout.
                    await phone.ReloadAsync("", "Today");
                    syncStopped = true;
                    offlineFrom = await appHost.LastLogIdAsync(cancellationToken);
                    await appHost.StopAsync(Sync, cancellationToken);
                });
                await run.StepAsync("And the person wrote \"Bring the HDMI adapter\" into the task's body on the desktop", async () =>
                {
                    await OpenOnDesktopAsync();
                    var body = await desktop.BodyEditor.InputValueAsync();
                    await Interactive.FillAsync(desktop.BodyEditor, $"{note}\n\n{body.TrimStart()}");
                    await desktop.BodyEditor.BlurAsync();
                    await Interactive.EventuallyAsync(
                        async () =>
                        {
                            await OpenOnDesktopAsync();
                            return (await desktop.BodyEditor.InputValueAsync()).Contains(note, StringComparison.Ordinal);
                        },
                        TimeSpan.FromSeconds(60),
                        "the desktop's edit to be saved");
                });
                await run.StepAsync("When the person then ticks the task off on the phone", async () =>
                {
                    run.Watch(phone.Page);
                    await phone.Page.BringToFrontAsync();
                    await phone.TickAsync(task);
                    await Expect(phone.DoneToday.GetByTestId("task-row").Filter(new LocatorFilterOptions { HasText = task })).ToBeVisibleAsync();
                });
                await run.StepAsync("And the sync service can be reached again", async () =>
                {
                    await appHost.StartAsync(Sync, cancellationToken);
                    syncStopped = false;
                    await phone.ComeBackOnlineAsync();
                    await Interactive.EventuallyAsync(
                        async () => await phone.TaskRow(task).GetAttributeAsync("data-waiting") == "false",
                        Flush,
                        "the phone's tick to leave the phone");
                });
                await run.StepAsync("Then the desktop shows the task ticked off", async () =>
                {
                    run.Watch(desktop.Page);
                    await desktop.Page.BringToFrontAsync();
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await ShowMyDayAsync();
                            return await ShowsAsync(desktop.TaskRow(task)) && await DesktopHarness.IsTickedAsync(desktop.TaskRow(task));
                        },
                        "the phone's later copy to reach the desktop");
                });
                await run.StepAsync("And the task's body on the desktop no longer holds \"Bring the HDMI adapter\"", async () =>
                {
                    await desktop.OpenTaskAsync(task);
                    Assert.DoesNotContain(note, await desktop.BodyEditor.InputValueAsync(), StringComparison.Ordinal);
                });
                await run.StepAsync("And the phone lists the task as done", () =>
                    OnPhoneEventuallyAsync(
                        () => ShowsAsync(phone.DoneToday.GetByTestId("task-row").Filter(new LocatorFilterOptions { HasText = task }), 5_000),
                        "the phone to keep the task done"));
                await run.Shot("later-edit-kept");
            });
        }
        finally
        {
            // The phone's timed-out calls while sync is away are the part's point; the
            // suite's error check is told so, as the capture journey tells it.
            if (offlineFrom is { } from)
            {
                E2EAppHost.Expect(
                    PhoneHarness.Resource,
                    from,
                    await appHost.LastLogIdAsync(cancellationToken),
                    log => log.Source == "Polly" && log.Message.Contains("EventName: 'OnTimeout'", StringComparison.Ordinal),
                    "The sync journey's later-edit part stops sync while the phone still calls it");
            }

            if (syncStopped)
            {
                try
                {
                    await appHost.StartAsync(Sync, cancellationToken);
                }
                catch (Exception exception)
                {
                    TestContext.Current.SendDiagnosticMessage($"Could not start sync again: {exception.Message}");
                }
            }
        }

        await run.FinishAsync(cancellationToken);
    }

    private static async Task<bool> ShowsAsync(ILocator locator, float timeoutMs = 10_000)
    {
        try
        {
            await locator.First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
