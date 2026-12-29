using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Backlog.EndToEndTests.Journeys;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// The suite's own helpers that press a toggle, on a page that redraws late: a second press
/// would undo the first after the helper has returned. One test for each way a toggle shows its state.
/// </summary>
[Collection(ScenarioEvidenceCollection.Name)]
public sealed partial class TogglePressTests
{
    [Theory(Timeout = 10 * 60 * 1000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_feature_switched_on_a_page_that_redraws_late_stays_switched(bool on)
    {
        E2EBrowser.SkipUnlessEnabled();
        var cancellationToken = TestContext.Current.CancellationToken;
        var appHost = AspireAppHost.ForThisWorktree();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await E2EBrowser.LaunchAsync(playwright);
        var settings = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        await LatePage.DelayRedrawsAsync(desktop.Page);

        var wasOn = await settings.DisableFeatureAsync(SessionsFeature());
        try
        {
            if (!on) await settings.EnableFeatureAsync(SessionsFeature());

            await SwitchAsync(desktop, on);

            await LatePage.WaitForLateRedrawsAsync(desktop.Page);
            // Behind the update window, so found by its attribute rather than its role.
            await Expect(desktop.Page.Locator("[data-feature='sessions'] [role='switch']"))
                .ToHaveAttributeAsync("aria-checked", on ? "true" : "false");
        }
        finally
        {
            await SwitchAsync(settings, wasOn);
        }
    }

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task The_Inbox_shown_on_a_page_that_redraws_late_stays_shown()
    {
        E2EBrowser.SkipUnlessEnabled();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await E2EBrowser.LaunchAsync(playwright);
        var desktop = await DesktopHarness.OpenAsync(browser, AspireAppHost.ForThisWorktree(), cancellationToken);
        // The Inbox opens only from a shell that last showed something else.
        await desktop.ShowTasksAsync();
        await LatePage.DelayRedrawsAsync(desktop.Page);

        await desktop.ShowInboxAsync();

        await LatePage.WaitForLateRedrawsAsync(desktop.Page);
        await Expect(desktop.Page.Locator("#inbox-surface")).ToBeVisibleAsync();
    }

    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_repository_card_opened_on_a_page_that_redraws_late_stays_open()
    {
        await using var scenario = await ScenarioRepository.OpenAsync("late-card", TestContext.Current.CancellationToken);
        var desktop = scenario.Desktop;
        await LatePage.DelayRedrawsAsync(desktop.Page);
        await desktop.OpenSettingsAsync("repositories");

        await desktop.OpenRepositoryCardAsync(ScenarioRepository.Alias);

        await LatePage.WaitForLateRedrawsAsync(desktop.Page);
        await Expect(desktop.RepositoryRow(ScenarioRepository.Alias).GetByTestId("repo-edit")).ToHaveAttributeAsync("aria-expanded", "true");
    }

    [Fact(Timeout = 15 * 60 * 1000)]
    public async Task A_step_ticked_on_a_phone_page_that_redraws_late_stays_ticked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var devices = await PairedDevices.OpenAsync(cancellationToken);
        await devices.PairAsync();
        var now = DateTime.Now;
        var token = now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var title = $"Tick a step late {token}";
        var step = $"Late step {token}";
        var id = (await devices.Mcp.CallAsync("create_item", new JsonObject
        {
            ["rawText"] = $"# {title}\n`task` `!ready` `myday:{now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}`\n\n## {step}\n"
        }, cancellationToken))["id"]!.GetValue<string>();

        try
        {
            var phone = devices.Phone;
            await Interactive.EventuallyAsync(
                async () =>
                {
                    await devices.Desktop.SyncNowAsync();
                    await phone.ReloadAsync("", "Today");
                    return await PairedDevices.ShowsAsync(phone.TaskRow(title));
                },
                TimeSpan.FromMinutes(3),
                "the task to reach the phone");
            await LatePage.DelayRedrawsAsync(phone.Page);
            await phone.ReloadAsync($"tasks/{id}", title);

            await phone.TickStepAsync(step);

            await phone.WaitUntilInteractiveAsync();
            await Expect(phone.Step(step)).ToHaveAttributeAsync("data-done", "true");
        }
        finally
        {
            await ArchiveAsync(devices.Mcp, id);
        }
    }

    private static async Task SwitchAsync(DesktopHarness desktop, bool on)
    {
        if (on) await desktop.EnableFeatureAsync(SessionsFeature());
        else await desktop.DisableFeatureAsync(SessionsFeature());
    }

    /// <summary>Archives the task, so the shared My Day does not keep it. The lifecycle reaches
    /// archived only through done.</summary>
    private static async Task ArchiveAsync(HarnessMcp mcp, string id)
    {
        // A token of its own: a test that ran into its timeout has its own cancelled.
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try
        {
            foreach (var status in new[] { "in_progress", "done", "archived" })
                await mcp.CallAsync("transition", new JsonObject { ["id"] = id, ["status"] = status }, deadline.Token);
        }
        catch (Exception exception)
        {
            TestContext.Current.SendDiagnosticMessage($"Could not archive the task {id}: {exception.Message}. Archive it by hand.");
        }
    }

    [GeneratedRegex(@"^Sessions\b")]
    private static partial Regex SessionsFeature();
}
