using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The journey <c>.devbook/domain/capture/scenarios.md#capture-on-the-phone-and-find-it-on-the-desktop</c>:
/// the phone paired to the desktop saves thoughts from the capture sheet as Inbox, Note
/// and Today, and three more while the sync service is away, and the desktop finds each
/// where it was told to go.
///
/// <para>It takes the <c>sync</c> resource away and back through the Aspire CLI, as
/// <see cref="ConferenceDayTests"/> does, starts it again whatever happens, and declares
/// the phone's Polly timeouts while it is away to the suite's error check.</para>
/// </summary>
[Journey(".devbook/domain/capture/scenarios.md#capture-on-the-phone-and-find-it-on-the-desktop", "604cba96")]
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class CaptureOnThePhoneAndFindItOnTheDesktopJourney
{
    private const string Sync = "sync";

    private static readonly TimeSpan Flush = TimeSpan.FromSeconds(90);

    [Fact(Timeout = 20 * 60 * 1000)]
    public async Task Capture_on_the_phone_and_find_it_on_the_desktop()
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
        var run = JourneyRun.Start<CaptureOnThePhoneAndFindItOnTheDesktopJourney>(desktop.Page);

        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var inbox = $"Ask about the venue Wi-Fi {token}";
        var note = $"Keynote: ship smaller {token}";
        var today = $"Book the train home {token}";
        string[] offline = [$"Offline photo {token}", $"Offline one {token}", $"Offline two {token}"];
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

        var sheetText = phone.Page.GetByTestId("capture-sheet-text").Locator("textarea");
        var sheetStatus = phone.Page.GetByTestId("capture-sheet-status");

        try
        {
            await run.PartAsync("a-thought-saved-to-the-inbox-reaches-the-desktop", async () =>
            {
                await run.StepAsync("Given the phone is paired with a code the desktop issued", async () =>
                {
                    var code = await desktop.IssuePairingCodeAsync();
                    await phone.PairAsync(code);
                });
                await run.StepAsync("And the phone reads Synced", async () =>
                {
                    await Interactive.EventuallyAsync(async () => await phone.SyncStateAsync() == "synced", Flush, "the phone to read synced");
                    await Expect(phone.SyncStatus).ToContainTextAsync("Synced");
                });
                await run.StepAsync("And the capture sheet is open with Inbox chosen", () => phone.OpenCaptureAsync());
                await run.StepAsync("When the person saves \"Ask about the venue Wi-Fi\" with Add to inbox", () => phone.CaptureAsync("inbox", inbox));
                await run.StepAsync("Then the sheet stays open with an empty field and reads \"Added to inbox — capture another\"", async () =>
                {
                    await Expect(phone.CaptureSheet).ToBeVisibleAsync();
                    await Expect(sheetText).ToHaveValueAsync("");
                    await Expect(sheetStatus).ToContainTextAsync("Added to inbox — capture another");
                });
                await run.StepAsync("And the desktop Inbox shows \"Ask about the venue Wi-Fi\" as a text item from Mobile", async () =>
                {
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await desktop.ShowInboxAsync();
                            return await ShowsAsync(desktop.InboxItem(inbox));
                        },
                        "the Inbox capture to reach the desktop Inbox");
                    await Expect(desktop.InboxItem(inbox).GetByTestId("inbox-pane-item-source")).ToHaveTextAsync("Mobile");
                    await Expect(desktop.InboxItem(inbox).GetByTestId("inbox-pane-item-kind")).ToHaveTextAsync("Text");
                });
                await run.Shot("inbox-capture-on-desktop");
            });

            await run.PartAsync("a-thought-saved-as-a-note-reaches-the-desktop-as-a-note", async () =>
            {
                await run.StepAsync("Given the capture sheet is open with Note chosen", async () =>
                    await Expect(phone.CaptureSheet).ToBeVisibleAsync());
                await run.StepAsync("When the person saves \"Keynote: ship smaller\" with Save note", () => phone.CaptureAsync("note", note));
                await run.StepAsync("Then the sheet stays open with an empty field and reads \"Note saved — capture another\"", async () =>
                {
                    await Expect(phone.CaptureSheet).ToBeVisibleAsync();
                    await Expect(sheetText).ToHaveValueAsync("");
                    await Expect(sheetStatus).ToContainTextAsync("Note saved — capture another");
                });
                await run.StepAsync("And the phone Inbox's Notes chip lists the note", async () =>
                {
                    await phone.ReloadAsync("inbox?kind=notes", "Inbox");
                    await Expect(phone.NoteRow(note)).ToBeVisibleAsync(new() { Timeout = 30_000 });
                    run.Watch(phone.Page);
                });
                await run.StepAsync("And the desktop Inbox shows it as a note from Mobile", async () =>
                {
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await desktop.ShowInboxAsync();
                            return await ShowsAsync(desktop.InboxItem(note));
                        },
                        "the note to reach the desktop Inbox");
                    await Expect(desktop.InboxItem(note).GetByTestId("inbox-pane-item-source")).ToHaveTextAsync("Mobile");
                    await Expect(desktop.InboxItem(note).GetByTestId("inbox-pane-item-kind")).ToHaveTextAsync("Note");
                });
                await run.Shot("note-on-phone");
                run.Watch(desktop.Page);
            });

            await run.PartAsync("a-thought-saved-for-today-is-in-my-day", async () =>
            {
                await run.StepAsync("Given the capture sheet is open with Today chosen", () => phone.OpenCaptureAsync());
                await run.StepAsync("When the person saves \"Book the train home\" with Add to today", () => phone.CaptureAsync("today", today));
                await run.StepAsync("Then the sheet stays open with an empty field and reads \"Added to today — capture another\"", async () =>
                {
                    await Expect(phone.CaptureSheet).ToBeVisibleAsync();
                    await Expect(sheetText).ToHaveValueAsync("");
                    await Expect(sheetStatus).ToContainTextAsync("Added to today — capture another");
                });
                await run.StepAsync("And the phone lists the task untimed in Today's open list", async () =>
                {
                    await phone.CloseCaptureAsync();
                    var row = phone.OpenToday.GetByTestId("task-row").Filter(new LocatorFilterOptions { HasText = today });
                    await Expect(row).ToBeVisibleAsync();
                    await Expect(row.GetByTestId("task-row-meta").Filter(new LocatorFilterOptions { HasTextRegex = Timed() })).ToHaveCountAsync(0);
                });
                await run.StepAsync("And the desktop's My Day shows the task", () =>
                    OnDesktopEventuallyAsync(
                        async () =>
                        {
                            // A fresh workspace has no Completed fold for the harness to unfold, and
                            // an empty My Day no status filter; My Day is picked before either.
                            try
                            {
                                await desktop.ShowMyDayAsync();
                            }
                            catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
                            {
                            }

                            return await ShowsAsync(desktop.TaskRow(today));
                        },
                        "the Today capture to reach the desktop's My Day"));
                await run.Shot("today-in-my-day");
            });

            await run.PartAsync("captures-made-offline-arrive-once-the-phone-is-back", async () =>
            {
                await run.StepAsync("Given the sync service cannot be reached and the phone reads Offline", async () =>
                {
                    // The sheet is opened before sync goes: a page loaded from its address
                    // pulls while it prerenders, and with the service away that pull waits
                    // out its timeout.
                    await phone.ReloadAsync("", "Today");
                    await phone.OpenCaptureAsync();
                    syncStopped = true;
                    offlineFrom = await appHost.LastLogIdAsync(cancellationToken);
                    await appHost.StopAsync(Sync, cancellationToken);
                });
                await run.StepAsync("And the person saved three thoughts to the Inbox, one with a photo", async () =>
                {
                    await phone.CaptureAsync("inbox", offline[0], Fixture("slide-photo.jpg"));
                    await phone.CaptureAsync("inbox", offline[1]);
                    await phone.CaptureAsync("inbox", offline[2]);
                    await phone.CloseCaptureAsync();
                    await Interactive.EventuallyAsync(
                        async () => await phone.SyncStateAsync() == "offline",
                        TimeSpan.FromSeconds(60),
                        "the phone to read offline after its push failed");
                    await phone.GoToAsync("Inbox");
                    foreach (var title in offline)
                    {
                        await Expect(phone.InboxRow(title)).ToHaveAttributeAsync("data-state", "waiting");
                    }
                });
                var back = DateTimeOffset.UtcNow;
                await run.StepAsync("When the sync service can be reached again", async () =>
                {
                    back = DateTimeOffset.UtcNow;
                    await appHost.StartAsync(Sync, cancellationToken);
                    syncStopped = false;
                    await phone.ComeBackOnlineAsync();
                });
                await run.StepAsync("Then the phone sends the three captures oldest first", async () =>
                {
                    await Interactive.EventuallyAsync(
                        async () =>
                        {
                            foreach (var title in offline)
                            {
                                if (await phone.InboxRow(title).GetAttributeAsync("data-state") != "sent") return false;
                            }

                            return true;
                        },
                        Flush,
                        "the queued captures to be sent");

                    IReadOnlyList<AspireAppHost.Span> sent = [];
                    await Interactive.EventuallyAsync(
                        async () =>
                        {
                            sent = (await appHost.CallsAsync(PhoneHarness.Resource, Sync, cancellationToken))
                                .Where(span => span.Timestamp >= back && span.Succeeded)
                                .Where(span => (span.Method == "PUT" && span.Path.StartsWith("/api/sync/attachments/", StringComparison.Ordinal))
                                               || (span.Method == "POST" && span.Path == "/api/sync/inbox"))
                                .ToList();
                            return sent.Count >= 4;
                        },
                        Flush,
                        "the phone's flush to reach the dashboard's telemetry");
                    Assert.Equal(
                        ["PUT attachment", "POST inbox", "POST inbox", "POST inbox"],
                        sent.Select(span => $"{span.Method} {(span.Path == "/api/sync/inbox" ? "inbox" : "attachment")}").ToArray());
                });
                await run.StepAsync("And the phone reads Synced", () =>
                    Interactive.EventuallyAsync(
                        async () =>
                        {
                            if (await phone.SyncStateAsync() == "synced") return true;
                            await phone.RefreshInboxAsync();
                            return false;
                        },
                        Flush,
                        "the phone to read synced again"));
                await run.StepAsync("And the desktop Inbox shows each capture once, the photo with its item", async () =>
                {
                    await OnDesktopEventuallyAsync(
                        async () =>
                        {
                            await desktop.ShowInboxAsync();
                            foreach (var title in offline)
                            {
                                if (!await ShowsAsync(desktop.InboxItem(title))) return false;
                            }

                            return true;
                        },
                        "the offline captures to reach the desktop Inbox");
                    foreach (var title in offline)
                    {
                        await Expect(desktop.InboxItem(title)).ToHaveCountAsync(1);
                    }

                    await desktop.OpenInboxItemAsync(offline[0]);
                    await Expect(desktop.Page.GetByTestId("inbox-detail-attachment-image")).ToBeVisibleAsync(new() { Timeout = 60_000 });
                });
                await run.Shot("offline-captures-arrived");
            });
        }
        finally
        {
            // The phone's timed-out calls while sync is away are the part's point; the
            // suite's error check is told so, as the conference day tells it.
            if (offlineFrom is { } from)
            {
                E2EAppHost.Expect(
                    PhoneHarness.Resource,
                    from,
                    await appHost.LastLogIdAsync(cancellationToken),
                    log => log.Source == "Polly" && log.Message.Contains("EventName: 'OnTimeout'", StringComparison.Ordinal),
                    "The capture journey's offline part stops sync while the phone still calls it");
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

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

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

    [GeneratedRegex(@"\d{1,2}:\d{2}")]
    private static partial Regex Timed();
}
