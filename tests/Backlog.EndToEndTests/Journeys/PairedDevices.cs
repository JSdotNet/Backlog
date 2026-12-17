using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// The desktop and a phone paired to it, for a notifications journey: the desktop
/// harness with sync on, the phone harness reset and paired with a code the desktop
/// issued, and the desktop's MCP endpoint an agent asks through. With no realtime
/// nudge in the harness, the owner's notification exchange runs every two minutes:
/// that cycle pushes a question out and takes a phone's reply in, so a wait that
/// crosses devices allows five.
/// </summary>
internal sealed class PairedDevices : IAsyncDisposable
{
    private static readonly TimeSpan Flush = TimeSpan.FromMinutes(5);

    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;
    private readonly Uri _desktopUrl;
    private readonly Uri _phoneUrl;

    private PairedDevices(IPlaywright playwright, IBrowser browser, DesktopHarness desktop, PhoneHarness phone, HarnessMcp mcp, Uri desktopUrl, Uri phoneUrl)
    {
        _playwright = playwright;
        _browser = browser;
        Desktop = desktop;
        Phone = phone;
        Mcp = mcp;
        _desktopUrl = desktopUrl;
        _phoneUrl = phoneUrl;
    }

    public DesktopHarness Desktop { get; }

    public PhoneHarness Phone { get; }

    public HarnessMcp Mcp { get; }

    /// <summary>The notification centre on the desktop.</summary>
    public ILocator Centre => Desktop.Page.GetByTestId("notification-centre");

    /// <summary>A notification's row in the centre's list.</summary>
    public ILocator Row(Guid id) => Centre.GetByTestId($"notification-row-{id:N}");

    /// <summary>The picked notification drawn whole beside the list.</summary>
    public ILocator Detail => Centre.GetByTestId("notification-centre-detail");

    /// <summary>The notification the phone has open.</summary>
    public ILocator PhoneCard => Phone.Page.GetByTestId("notification-card");

    public static async Task<PairedDevices> OpenAsync(CancellationToken cancellationToken)
    {
        E2EBrowser.SkipUnlessEnabled();

        var appHost = AspireAppHost.ForThisWorktree();
        foreach (var resource in new[] { "sync", DesktopHarness.Resource, PhoneHarness.Resource })
        {
            await appHost.WaitHealthyAsync(resource, TimeSpan.FromMinutes(10), cancellationToken);
        }

        var playwright = await Playwright.CreateAsync();
        var browser = await E2EBrowser.LaunchAsync(playwright);

        await PhoneHarness.ResetAsync(appHost, cancellationToken);
        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        await desktop.EnableSyncAsync();
        await desktop.EnableFeatureAsync(new System.Text.RegularExpressions.Regex("^Notifications"));
        var phone = await PhoneHarness.OpenAsync(browser, appHost, cancellationToken);
        var mcp = await HarnessMcp.ConnectAsync(appHost, cancellationToken);

        return new PairedDevices(
            playwright, browser, desktop, phone, mcp,
            await appHost.UrlAsync(DesktopHarness.Resource, cancellationToken),
            await appHost.UrlAsync(PhoneHarness.Resource, cancellationToken));
    }

    /// <summary>Pairs the phone with a code the desktop issues and waits for it to read Synced.</summary>
    public async Task PairAsync()
    {
        var code = await Desktop.IssuePairingCodeAsync();
        await Phone.PairAsync(code);
        await Interactive.EventuallyAsync(async () => await Phone.SyncStateAsync() == "synced", Flush, "the phone to read synced");
    }

    /// <summary>Asks a Yes/No question as an agent would, and answers its id.</summary>
    public async Task<Guid> AskAsync(string title, CancellationToken cancellationToken)
    {
        var asked = await Mcp.CallAsync("ask", new JsonObject
        {
            ["title"] = title,
            ["choices"] = new JsonArray("Yes", "No"),
        }, cancellationToken);
        return Guid.Parse(asked["id"]!.GetValue<string>());
    }

    /// <summary>Where the question stands for the agent that asked it.</summary>
    public async Task<string> StatusAsync(Guid id, CancellationToken cancellationToken) =>
        (await Mcp.CallAsync("get_answer", new JsonObject { ["id"] = id.ToString("D") }, cancellationToken))["status"]!.GetValue<string>();

    /// <summary>Opens the centre on the desktop, from the shell's header.</summary>
    public async Task ShowCentreAsync()
    {
        await Desktop.Page.GotoAsync(_desktopUrl.ToString());
        var toggle = Desktop.Page.GetByTestId("notifications-toggle-button");
        await Interactive.RepeatAsync(
            async () =>
            {
                if (await toggle.GetAttributeAsync("aria-pressed") != "true") await toggle.ClickAsync();
            },
            () => Centre.IsVisibleAsync(),
            "showing the notification centre");

        // The repository scope is the shared workspace's, and a test before this one may
        // leave a repository pressed (on the nightly's Linux job, `backlog`). An agent's
        // question is about no repository, so the centre lists it outside that scope.
        await Desktop.ClearScopeAsync();
    }

    /// <summary>Opens the centre and lets go of Show settled. The switch is remembered on the
    /// desktop, so a walk that pressed it — this journey's last part does — leaves it pressed
    /// for the next one.</summary>
    public async Task HideSettledAsync()
    {
        await ShowCentreAsync();
        var settled = Centre.GetByTestId("notification-centre-show-settled");
        await Interactive.RepeatAsync(
            async () =>
            {
                if (await settled.GetAttributeAsync("aria-pressed") != "false") await settled.ClickAsync();
            },
            async () => await settled.GetAttributeAsync("aria-pressed") == "false",
            "letting go of Show settled");
    }

    /// <summary>Opens one notification on the phone, which pulls it on open.</summary>
    public Task OpenOnPhoneAsync(Guid id) =>
        Phone.Page.GotoAsync(new Uri(_phoneUrl, $"notifications/{id:D}").ToString());

    /// <summary>Syncs the desktop, reopens the notification on the phone, then runs the
    /// check, until it holds. Reopening is what sends a reply the phone still keeps:
    /// its outbox flushes when the page loads.</summary>
    public Task OnPhoneEventuallyAsync(Guid id, Func<Task<bool>> check, string what) =>
        Interactive.EventuallyAsync(
            async () =>
            {
                await Desktop.SyncNowAsync();
                await OpenOnPhoneAsync(id);
                await Task.Delay(1_500);
                return await check();
            },
            Flush,
            what);

    /// <summary>Whether a locator shows, given a few seconds to arrive.</summary>
    public static async Task<bool> ShowsAsync(ILocator locator, float timeoutMs = 5_000)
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

    public async ValueTask DisposeAsync()
    {
        Mcp.Dispose();
        await _browser.DisposeAsync();
        _playwright.Dispose();
    }
}
