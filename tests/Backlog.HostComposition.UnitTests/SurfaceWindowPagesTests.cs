extern alias DesktopHarness;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

using Backlog.Channel.Mcp;
using Backlog.Desktop.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.SharedKernel;
using Backlog.UI.Components.Feedback;

using JSdotNet.Results;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The pop-out pages the desktop app's MCP listener serves (local ADR 0098 §10):
/// <c>/window/{surfaceId}</c> rendered from the MAUI head's own container, through
/// the real <see cref="McpServerWorker"/>, compiled here from the head's source.
/// <para>
/// The container is the head's as <see cref="MauiDesktopCompositionTests"/> restates
/// it, with two probe surfaces registered beside the Devbook, and the snapshot of its
/// registrations <c>MauiProgram</c> hands the listener. The pages' files are read
/// through the desktop harness's static web assets manifest, which lists the same
/// files the head copies into its output, because a test has no head output to serve.
/// </para>
/// </summary>
public sealed class SurfaceWindowPagesTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TemporaryDirectory _temp = new("backlog-surface-window-pages");

    /// <summary>The head's windows, one of them open under <see cref="OpenWindow"/>.</summary>
    private readonly HeadWindows _head = new(OpenWindow);

    private readonly HeadLog _log = new();

    private ServiceProvider? _provider;

    private const string OpenWindow = "open-window";

    /// <summary>The page renders <see cref="SurfaceWindow"/> for the surface the
    /// address names, with what the surface's component drew — from the desktop
    /// container, under the window's slim header — and the scripts that start its
    /// circuit. No bearer token: a browser loading a page has none, and carries the
    /// cookie its link token was exchanged for instead.</summary>
    [Fact]
    public async Task The_window_route_renders_the_surface_from_the_desktop_container()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        using var response = await client.GetAsync("/window/probe?keep=yes&drop=no", TestContext.Current.CancellationToken);
        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-testid=\"surface-window\"", page, StringComparison.Ordinal);
        Assert.Contains("data-surface-id=\"probe\"", page, StringComparison.Ordinal);
        Assert.Contains(">Probe</h1>", page, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"probe-query\">keep=yes</", page, StringComparison.Ordinal);
        Assert.Contains("_framework/blazor.web.js", page, StringComparison.Ordinal);
        Assert.Contains("_content/Backlog.UI.Components/components.js", page, StringComparison.Ordinal);
        Assert.Contains("app.js", page, StringComparison.Ordinal);
    }

    /// <summary>An id the catalog does not offer — the reserved <c>proposals</c> among
    /// them — is the window's "not available", as in a native window.</summary>
    [Theory]
    [InlineData("nothing-registered")]
    [InlineData(ShellSurface.ProposalsId)]
    public async Task An_unknown_surface_renders_not_available(string surfaceId)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        var page = await client.GetStringAsync("/window/" + surfaceId, TestContext.Current.CancellationToken);

        Assert.Contains("surface-window-unavailable", page, StringComparison.Ordinal);
    }

    /// <summary>The files the page loads are served beside it, a module script as
    /// JavaScript — the type MAUI's WebView table lacks and ASP.NET Core's has.</summary>
    [Theory]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/app.css", "text/css")]
    [InlineData("/_content/Backlog.UI.Components/components.js", "text/javascript")]
    [InlineData("/_content/Backlog.UI.Components/components.css", "text/css")]
    [InlineData("/_framework/blazor.web.js", "text/javascript")]
    [InlineData("/_content/Backlog.UI.Components/lib/mermaid/mermaid.esm.min.mjs", "text/javascript")]
    [InlineData("/_content/Backlog.UI.Components/lib/leaflet/leaflet.js", "text/javascript")]
    [InlineData("/_content/Backlog.UI.Components/lib/leaflet/leaflet.css", "text/css")]
    public async Task The_files_the_page_loads_are_served(string path, string mediaType)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>A page's cookie stands in for the bearer token on its paths alone:
    /// <c>/mcp</c> still refuses a request without one, and a page is still refused
    /// to a foreign <c>Origin</c> and <c>Host</c>, cookie or not.</summary>
    [Fact]
    public async Task The_mcp_endpoint_keeps_its_checks_and_a_page_keeps_the_origin_check()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        using (var noToken = await client.PostAsync(McpServerWorker.EndpointPath, new StringContent("{}"), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        }

        using (var foreign = new HttpRequestMessage(HttpMethod.Post, McpServerWorker.EndpointPath) { Content = new StringContent("{}") })
        {
            foreign.Headers.Add("Origin", "https://example.com");
            foreign.Headers.Authorization = new AuthenticationHeaderValue("Bearer", listener.GrantToken());
            using var refused = await client.SendAsync(foreign, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        using (var page = new HttpRequestMessage(HttpMethod.Get, "/window/probe"))
        {
            page.Headers.Add("Origin", "https://example.com");
            using var refused = await client.SendAsync(page, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        // A same-origin GET carries no Origin, so a site rebound to 127.0.0.1 is
        // refused on the name it still sends as its Host.
        using (var rebound = new HttpRequestMessage(HttpMethod.Get, "/window/probe"))
        {
            rebound.Headers.Host = "attacker.example";
            using var refused = await client.SendAsync(rebound, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        using (var named = new HttpRequestMessage(HttpMethod.Get, "/window/probe"))
        {
            named.Headers.Host = $"localhost:{listener.Settings.McpServerPort}";
            using var served = await client.SendAsync(named, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        }
    }

    /// <summary>
    /// A page renders over the desktop app's own singletons and never owns them: the
    /// request that rendered one ending, and the listener itself going, leave a
    /// disposable singleton of the head's undisposed — the main window goes on
    /// using it.
    /// </summary>
    [Fact]
    public async Task A_page_never_disposes_the_desktop_apps_singletons()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        var listener = await StartAsync();
        var shared = _provider!.GetRequiredService<ProbeSingleton>();

        using (var client = await listener.AdmittedClientAsync())
        {
            var page = await client.GetStringAsync("/window/probe", TestContext.Current.CancellationToken);
            Assert.Contains($"data-testid=\"probe-singleton\">{shared.Id}</", page, StringComparison.Ordinal);
        }

        Assert.False(shared.Disposed, "The page's request disposed a singleton of the desktop app.");

        listener.Dispose();

        Assert.False(shared.Disposed, "The listener disposed a singleton of the desktop app.");
    }

    /// <summary>The routes assembly also holds the main window and the Settings screen;
    /// the listener serves popped-out surfaces and nothing else. Neither path is a
    /// page's, so it is held to the bearer token first, and with one it still meets the
    /// fallback-deny policy no caller passes (local ADR 0093 §11).</summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/settings")]
    public async Task No_other_page_of_the_shell_is_served(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = listener.Client(out _);

        using (var anonymous = await client.GetAsync(path, TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", listener.GrantToken());
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// A web link's first load redeems its token: the listener sets the page's cookie
    /// — HttpOnly, Secure, SameSite=Strict, for this loopback origin — and redirects to the
    /// same address without the token, the rest of the query kept. The page then
    /// renders on the cookie alone.
    /// </summary>
    [Fact]
    public async Task A_tokenized_link_sets_the_cookie_and_redirects_without_the_token()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = listener.Client(out var cookies);

        using var redirect = await client.GetAsync(
            $"/window/probe?keep=yes&t={listener.Tokens.Mint()}&drop=no",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        Assert.Equal("/window/probe?keep=yes&drop=no", redirect.Headers.Location?.OriginalString);

        var setCookie = Assert.Single(redirect.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith(SurfaceWindowPages.CookieName(listener.Settings.McpServerPort) + "=", setCookie, StringComparison.Ordinal);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Single(cookies.GetCookies(LoopbackBrowser.AsSecure(new Uri(listener.Address))));

        using var page = await client.GetAsync(redirect.Headers.Location, TestContext.Current.CancellationToken);
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("data-testid=\"probe-query\">keep=yes</", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>open_window</c> with <c>target: "web"</c> on the real listener (local ADR 0098
    /// §7): called over <c>/mcp</c> with the bearer token, it answers a
    /// <c>localhost</c> link carrying a token this listener redeems, and that link's
    /// first load sets the cookie and the page renders.
    /// </summary>
    [Fact]
    public async Task Open_window_answers_a_web_link_the_listener_admits()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var mcp = listener.Client(out _);
        using var call = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name = "open_window", arguments = new { surface = "probe", target = "web" } }
            })
        };
        call.Headers.Authorization = new AuthenticationHeaderValue("Bearer", listener.GrantToken());
        call.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        call.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var answered = await mcp.SendAsync(call, TestContext.Current.CancellationToken);
        var body = await answered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(answered.IsSuccessStatusCode, body);
        Assert.Contains("backlog://window/probe", body, StringComparison.Ordinal);
        var link = System.Text.RegularExpressions.Regex.Match(body, @"http://localhost:\d+/window/probe\?t=[A-Za-z0-9_-]+").Value;
        Assert.True(link.StartsWith($"http://localhost:{listener.Settings.McpServerPort}/window/probe?t=", StringComparison.Ordinal), body);

        using var browser = LoopbackBrowser.Create(new CookieContainer());

        using var redirect = await browser.GetAsync(new Uri(link), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);

        using var page = await browser.GetAsync(new Uri(new Uri(link), redirect.Headers.Location!), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    /// <summary>A page, its files and its circuit, asked for with neither a valid
    /// token nor the cookie, are 401 — before anything of the desktop app is
    /// rendered or served.</summary>
    [Theory]
    [InlineData("/window/probe")]
    [InlineData("/window/probe?t=never-minted")]
    [InlineData("/window/probe?t=")]
    [InlineData("/app.js")]
    [InlineData("/_framework/blazor.web.js")]
    [InlineData("/_content/Backlog.UI.Components/components.js")]
    [InlineData("/_blazor/negotiate?negotiateVersion=1")]
    public async Task A_page_request_without_a_token_or_the_cookie_is_401(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = listener.Client(out _);

        using var response = path.StartsWith("/_blazor", StringComparison.Ordinal)
            ? await client.PostAsync(path, content: null, TestContext.Current.CancellationToken)
            : await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.DoesNotContain("surface-window", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    /// <summary>A token admits one browser: the same link opened a second time,
    /// without the first browser's cookie, is 401. A cookie the listener never
    /// issued is no better than none.</summary>
    [Fact]
    public async Task A_token_admits_once_and_a_forged_cookie_admits_nothing()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        var link = $"/window/probe?t={listener.Tokens.Mint()}";

        using (var first = listener.Client(out _))
        using (var admitted = await first.GetAsync(link, TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Redirect, admitted.StatusCode);
        }

        using (var second = listener.Client(out _))
        using (var refused = await second.GetAsync(link, TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        using var forger = listener.Client(out var cookies);
        cookies.Add(new Uri(listener.Address), new System.Net.Cookie(SurfaceWindowPages.CookieName(listener.Settings.McpServerPort), "forged"));
        using var forged = await forger.GetAsync("/window/probe", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
    }

    /// <summary>
    /// The cookie a link buys expires after 8 idle hours (local ADR 0093 §11): a page
    /// asked for with it after that is 401 and shows the page that asks for the window
    /// to be opened again, and the page's files are refused as plainly as with no
    /// cookie. Within the 8 hours the same cookie still admits it.
    /// </summary>
    [Fact]
    public async Task A_cookie_idle_for_eight_hours_answers_the_page_asking_to_open_the_window_again()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        var clock = new SettableClock(new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero));
        using var listener = await StartAsync(clock);
        using var client = await listener.AdmittedClientAsync();
        using var fresh = await listener.AdmittedClientAsync();

        clock.Now += WindowLinkTokens.IdleTimeout - TimeSpan.FromMinutes(1);
        using (var used = await fresh.GetAsync("/window/probe?keep=1", TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        }

        clock.Now += TimeSpan.FromMinutes(2);

        using var expired = await client.GetAsync("/window/probe?keep=1", TestContext.Current.CancellationToken);
        var html = await expired.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Equal("text/html", expired.Content.Headers.ContentType?.MediaType);
        Assert.Contains("data-testid=\"window-expired\"", html, StringComparison.Ordinal);
        Assert.Contains("open_window", html, StringComparison.Ordinal);
        Assert.DoesNotContain("surface-window", html, StringComparison.Ordinal);
        Assert.False(expired.Headers.Contains("Set-Cookie"));

        using var file = await client.GetAsync("/app.js", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, file.StatusCode);
        Assert.Equal("text/plain", file.Content.Headers.ContentType?.MediaType);

        using var stillUsed = await fresh.GetAsync("/window/probe?keep=1", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, stillUsed.StatusCode);
    }

    /// <summary>A clock a test sets, for the link cookies' idle time.</summary>
    private sealed class SettableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>A browser that already has the cookie and loads an address that still
    /// carries a token — a stale link, or a second one — is sent on without it rather
    /// than refused, and a live token is spent either way.</summary>
    [Fact]
    public async Task With_the_cookie_a_token_in_the_address_is_dropped_and_spent()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();
        var unused = listener.Tokens.Mint();

        using (var stale = await client.GetAsync("/window/probe?t=spent-long-ago&keep=1", TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Redirect, stale.StatusCode);
            Assert.Equal("/window/probe?keep=1", stale.Headers.Location?.OriginalString);
        }

        using (var fresh = await client.GetAsync($"/window/probe?t={unused}", TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Redirect, fresh.StatusCode);
        }

        Assert.Null(listener.Tokens.Redeem(unused));
    }

    /// <summary>
    /// A surface interaction over the circuit, in a real browser: a press re-renders
    /// the surface, a jump through the window's <see cref="ISurfaceNavigator"/> switches
    /// the page to the surface asked for and retitles its tab, and two pages are two
    /// windows — each its own scope of the desktop container.
    /// <para>
    /// Skipped where no Playwright Chromium is installed, which is CI; run
    /// <c>pwsh tests/Backlog.EndToEndTests/bin/Debug/net11.0/playwright.ps1 install chromium</c>
    /// to have it run.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_surface_interaction_runs_over_the_pages_circuit()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();

        await using (var browser = await LaunchAsync(playwright))
        {
            var first = await browser.NewPageAsync();
            var second = await browser.NewPageAsync();
            // Two browser contexts, so two links: each redeems its own token, and
            // lands on the address without it.
            await first.GotoAsync(listener.Address + "window/probe?t=" + listener.Tokens.Mint());
            await second.GotoAsync(listener.Address + "window/probe?t=" + listener.Tokens.Mint());
            Assert.Equal(listener.Address + "window/probe", first.Url);

            // Interactive once the circuit answers a press: the prerendered button
            // does nothing until the circuit is connected.
            await WaitInteractiveAsync(first);
            await WaitInteractiveAsync(second);

            // Two pages, two windows: each circuit is its own scope of the desktop
            // container, so each has a navigator of its own.
            Assert.NotEqual(
                await first.GetByTestId("probe-window").TextContentAsync(),
                await second.GetByTestId("probe-window").TextContentAsync());

            // A jump in the first page switches that page, and only that page.
            await first.GetByTestId("probe-jump").ClickAsync();
            await Assertions.Expect(first.GetByTestId("surface-window-title")).ToHaveTextAsync("Probe target");
            await Assertions.Expect(first.GetByTestId("probe-target")).ToBeVisibleAsync();
            await Assertions.Expect(first).ToHaveTitleAsync("Probe target - Backlog");
            await Assertions.Expect(second.GetByTestId("surface-window-title")).ToHaveTextAsync("Probe");
        }
    }

    /// <summary>A page in one of the head's open windows says it is loading and leaves the surface
    /// to its circuit, so nothing is loaded twice.</summary>
    [Fact]
    public async Task A_page_in_an_open_window_of_the_heads_is_not_prerendered()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        var page = await client.GetStringAsync($"/window/probe?keep=yes&window={OpenWindow}", TestContext.Current.CancellationToken);

        Assert.DoesNotContain("data-testid=\"surface-window\"", page, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"surface-window-loading\"", page, StringComparison.Ordinal);
        Assert.Contains("id=\"blazor-error-ui\"", page, StringComparison.Ordinal);
    }

    /// <summary>The key of a window that closed is as unknown to the head as one never opened.</summary>
    [Fact]
    public async Task A_page_under_a_key_that_names_no_open_window_is_a_browsers_tab()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var client = await listener.AdmittedClientAsync();

        var page = await client.GetStringAsync("/window/probe?keep=yes&window=closed-window", TestContext.Current.CancellationToken);

        Assert.Contains("data-testid=\"probe-query\">keep=yes</", page, StringComparison.Ordinal);
        Assert.DoesNotContain("surface-window-loading", page, StringComparison.Ordinal);
        Assert.Empty(_head.Showing);
        Assert.Empty(_head.Titles);
    }

    /// <summary>The head's windows hold the tray icon, which goes when they are disposed.</summary>
    [Theory]
    [InlineData("/window/probe")]
    [InlineData("/window/probe?window=" + OpenWindow)]
    public async Task A_page_never_disposes_the_heads_windows(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        var listener = await StartAsync();
        using (var client = await listener.AdmittedClientAsync())
        {
            await client.GetStringAsync(path, TestContext.Current.CancellationToken);
        }

        listener.Dispose();

        Assert.False(_head.Disposed);
    }

    /// <summary>The key an address names a window under is never a surface's own.</summary>
    [Fact]
    public void No_surface_registers_the_key_that_names_a_window()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        _provider = MauiDesktopCompositionTests.MauiShapedServices(_temp.Path).BuildServiceProvider();
        var surfaces = _provider.GetServices<ShellSurface>().ToList();

        Assert.NotEmpty(surfaces);
        Assert.DoesNotContain(surfaces, surface => surface.QueryKeys?.Contains("window", StringComparer.OrdinalIgnoreCase) == true);
    }

    /// <summary>A page in the head's window, in a real browser: it names the window, reports what it
    /// shows there, and leaves the head's windows as they were when its circuit ends.</summary>
    [Fact]
    public async Task A_page_in_an_open_window_reaches_the_heads_windows_over_its_circuit()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        var listener = await StartAsync();
        using (listener)
        {
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await LaunchAsync(playwright);
            var page = await browser.NewPageAsync();

            await page.GotoAsync($"{listener.Address}window/probe?keep=yes&window={OpenWindow}&t={listener.Tokens.Mint()}");

            await Assertions.Expect(page.GetByTestId("probe-query")).ToHaveTextAsync("keep=yes");
            await Assertions.Expect(page.GetByTestId("surface-window-loading")).ToBeHiddenAsync();
            await Polling.WaitUntilAsync(() => Task.FromResult(_head.Attached.ContainsKey(OpenWindow)));
            Assert.Equal("Probe", _head.Titles[OpenWindow]);
            Assert.Equal("probe?keep=yes", _head.Showing[OpenWindow]);

            await page.GotoAsync("about:blank");
            await Polling.WaitUntilAsync(() => Task.FromResult(_head.Attached.IsEmpty), within: Patience);
        }

        Assert.False(_head.Disposed);
    }

    /// <summary>A demo's New window on a page in a browser's tab opens a tab beside it.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-shown-demo-opens-in-a-window-of-its-own
    /// Decision: local ADR 0098 §10.</remarks>
    [Fact]
    public async Task A_demo_opened_from_a_browsers_tab_opens_in_a_new_tab()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/probe?t={listener.Tokens.Mint()}");
        await WaitInteractiveAsync(page);

        await page.GetByTestId("probe-demo-open").ClickAsync();

        // Either window ends the wait, so opening the wrong one fails on what opened, not on a timeout.
        await Polling.WaitUntilAsync(
            () => Task.FromResult(page.Context.Pages.Count > 1 || !_head.Opened.IsEmpty),
            () => "The demo opened neither a tab nor a window.",
            Patience);
        Assert.Empty(_head.Opened);
        var tab = Assert.Single(page.Context.Pages, opened => opened != page);
        await Assertions.Expect(tab).ToHaveURLAsync(
            listener.Address + "window/devbook-demo?repo=backlog&page=domain%2Fdevbook&demo=demos%2Fopen.html&place=start");
    }

    /// <summary>A demo shown in a browser's tab leaves the tab its surface's title.</summary>
    /// <remarks>Decision: local ADR 0098 §6.</remarks>
    [Fact]
    public async Task A_demo_shown_in_a_browsers_tab_titles_nothing()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/probe?t={listener.Tokens.Mint()}");
        await WaitInteractiveAsync(page);

        await page.GetByTestId("probe-demo-title").ClickAsync();

        await Assertions.Expect(page.GetByTestId("probe-demo-title")).ToHaveTextAsync("Titled");
        await Assertions.Expect(page).ToHaveTitleAsync("Probe - Backlog");
        Assert.Empty(_head.Titles);
    }

    /// <summary>A demo's New window on a page in one of the head's windows opens another of the
    /// head's, and the demo's name goes on the window the page is in.</summary>
    /// <remarks>Decision: local ADR 0098 §6 and local ADR 0098 §10.</remarks>
    [Fact]
    public async Task A_demo_in_an_open_window_opens_and_titles_the_heads_windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/probe?window={OpenWindow}&t={listener.Tokens.Mint()}");

        await page.GetByTestId("probe-demo-open").ClickAsync();
        await page.GetByTestId("probe-demo-title").ClickAsync();

        await Assertions.Expect(page.GetByTestId("probe-demo-title")).ToHaveTextAsync("Titled");
        Assert.Equal(["devbook-demo?repo=backlog&page=domain/devbook&demo=demos/open.html&place=start"], _head.Opened);
        Assert.Equal("Shown demo", _head.Titles[OpenWindow]);
        Assert.Single(page.Context.Pages);
    }

    /// <summary>An editor sends its whole text on every keystroke, so a chapter over SignalR's own
    /// 32 KB is one message.</summary>
    [Fact]
    public async Task Text_of_40_KB_typed_on_a_page_reaches_it_and_keeps_it_connected()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/probe?t={listener.Tokens.Mint()}");
        await WaitInteractiveAsync(page);

        await page.GetByTestId("probe-text").FillAsync(new string('a', 40 * 1024));

        await Assertions.Expect(page.GetByTestId("probe-typed")).ToHaveTextAsync("40960");
    }

    /// <summary>A circuit that breaks outside every error boundary shows the page's error bar and
    /// leaves its reason in the head's log.</summary>
    [Fact]
    public async Task A_broken_circuit_is_shown_and_logged_in_the_heads_log()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/probe-breaking?window={OpenWindow}&t={listener.Tokens.Mint()}");

        await page.GetByTestId("probe-leave").ClickAsync();

        await Assertions.Expect(page.Locator("#blazor-error-ui")).ToBeVisibleAsync();
        await Polling.WaitUntilAsync(() => Task.FromResult(_log.Errors.Any(error =>
            error.Category.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal)
            && error.Text.Contains(ProbeBreakingSurface.Reason, StringComparison.Ordinal))));
    }

    /// <summary>
    /// A link followed on a page the listener serves, in a real browser: Settings, which it
    /// does not serve, opens in the desktop app's main window while the page stays and says so,
    /// and another surface's address loads.
    /// </summary>
    [Fact]
    public async Task A_link_to_settings_opens_in_the_main_window_and_leaves_the_page()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        var wentTo = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var main = _provider!.GetRequiredService<MainWindowSurfaces>().AttachPage(address =>
        {
            wentTo.Enqueue(address);
            return Task.CompletedTask;
        });
        using var playwright = await Playwright.CreateAsync();

        await using (var browser = await LaunchAsync(playwright))
        {
            var page = await browser.NewPageAsync();
            await page.GotoAsync(listener.Address + "window/probe?t=" + listener.Tokens.Mint());
            await WaitInteractiveAsync(page);
            var presses = await page.GetByTestId("probe-presses").TextContentAsync() ?? string.Empty;

            await page.GetByTestId("probe-settings-link").ClickAsync();

            await Assertions.Expect(page.GetByTestId(ShellWindowJumps.MainWindowTestId)).ToContainTextAsync("Settings opened in the main window.");
            Assert.Equal(["settings/storage#brain-folder"], wentTo);
            Assert.Equal(listener.Address + "window/probe", page.Url);
            await Assertions.Expect(page.GetByTestId("probe-presses")).ToHaveTextAsync(presses);

            await page.GetByTestId("probe-surface-link").ClickAsync();

            await Assertions.Expect(page.GetByTestId("probe-target")).ToBeVisibleAsync();
            Assert.Equal(listener.Address + "window/probe-target", page.Url);
        }
    }

    /// <summary>The map's library, its tiles and its pins on a served page, and nothing raised when
    /// the window closes.</summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-upcoming-events-on-the-map-are-numbered-in-date-order</remarks>
    [Fact]
    public async Task The_served_events_window_draws_the_map_with_its_numbered_pins()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync(compose: services => services.AddSingleton<IEventMapTiles>(new BlankTiles()));
        SwitchEventsOn();
        await SaveEventAsync(Guid.CreateVersion7(), "NDC Oslo", new DateOnly(2099, 6, 7), 59.9139, 10.7522);
        await SaveEventAsync(Guid.CreateVersion7(), "Techorama Belgium", new DateOnly(2099, 5, 12), 51.2194, 4.4025);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();

        await page.GotoAsync($"{listener.Address}window/events?window={OpenWindow}&t={listener.Tokens.Mint()}");

        await Assertions.Expect(page.GetByTestId("events-map")).ToHaveAttributeAsync("data-map-state", "ready");
        await Assertions.Expect(page.Locator("[data-testid='events-map-pin'][aria-label*='Techorama Belgium'] .tile-map__label")).ToHaveTextAsync("1");
        await Assertions.Expect(page.Locator("[data-testid='events-map-pin'][aria-label*='NDC Oslo'] .tile-map__label")).ToHaveTextAsync("2");

        await page.GotoAsync("about:blank");
        await Polling.WaitUntilAsync(() => Task.FromResult(_head.Attached.IsEmpty), within: Patience);
        Assert.DoesNotContain(_log.Errors, error => error.Category.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal));
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-the-map-says-when-it-has-no-key</summary>
    [Fact]
    public async Task The_served_events_window_says_when_the_map_has_no_key()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync();
        SwitchEventsOn();
        await SaveEventAsync(Guid.CreateVersion7(), "Techorama Belgium", new DateOnly(2099, 5, 12), 51.2194, 4.4025);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();

        await page.GotoAsync($"{listener.Address}window/events?window={OpenWindow}&t={listener.Tokens.Mint()}");

        await Assertions.Expect(page.GetByTestId("events-map")).ToHaveAttributeAsync("data-map-state", "missing-source");
        await Assertions.Expect(page.GetByTestId("events-map")).ToContainTextAsync("The map needs an Azure Maps key.");
    }

    /// <summary>The clock stands still, so the edit's own delay never ends and only the exit's
    /// flush can have saved it. The app asks the same flush before it closes any window.</summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-edit-still-waiting-is-saved-when-the-app-exits</remarks>
    [Fact]
    public async Task Exit_right_after_typing()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        // Given: the Events window on "Techorama Belgium".
        var stopped = new FakeTimeProvider(new DateTimeOffset(2099, 1, 5, 9, 0, 0, TimeSpan.Zero));
        using var listener = await StartAsync(compose: services => services.AddSingleton<TimeProvider>(stopped));
        SwitchEventsOn();
        var id = Guid.CreateVersion7();
        await SaveEventAsync(id, "Techorama Belgium", new DateOnly(2099, 5, 12), 51.2194, 4.4025);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/events?event={id}&window={OpenWindow}&t={listener.Tokens.Mint()}");
        var title = page.GetByTestId("events-field-title").Locator("input");
        await Assertions.Expect(title).ToHaveValueAsync("Techorama Belgium");

        // When: the title is changed, the page has it, and the app exits.
        await title.FillAsync("Techorama 2027");
        await Assertions.Expect(page.GetByTestId("events-editor-save")).ToContainTextAsync("Saving");
        Assert.Equal("Techorama Belgium", await TitleOfAsync(id));
        await _provider!.GetRequiredService<PendingEdits>().FlushAllAsync(TimeSpan.FromSeconds(2)).WaitAsync(Patience, TestContext.Current.CancellationToken);

        // Then
        Assert.Equal("Techorama 2027", await TitleOfAsync(id));
    }

    /// <summary>The Calendar and Insights draw on a served page, and nothing is raised when the
    /// window closes.</summary>
    /// <remarks>Decision: local ADR 0098 §10.</remarks>
    [Theory]
    [InlineData("calendar", "task-calendar-month")]
    [InlineData("insights", "dashboard-overview-tiles")]
    public async Task The_served_calendar_and_insights_windows_draw_and_close(string surfaceId, string drawn)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync(compose: IsolatedHarnessFactory<DesktopHarness::Program>.ReplaceProfileReaders);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();

        await page.GotoAsync($"{listener.Address}window/{surfaceId}?window={OpenWindow}&t={listener.Tokens.Mint()}");

        await Assertions.Expect(page.GetByTestId(drawn)).ToBeVisibleAsync();
        Assert.StartsWith(surfaceId + "?", _head.Showing[OpenWindow], StringComparison.Ordinal);

        await page.GotoAsync("about:blank");
        await Polling.WaitUntilAsync(() => Task.FromResult(_head.Attached.IsEmpty), within: Patience);
        Assert.DoesNotContain(_log.Errors, error => error.Category.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal));
    }

    /// <summary>The head asks an open window for a tab over the page's circuit.</summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-see-usage-opens-the-insights-window-on-its-sessions-tab</remarks>
    [Fact]
    public async Task The_served_insights_window_shows_the_sessions_tab_when_asked_again()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        using var listener = await StartAsync(compose: IsolatedHarnessFactory<DesktopHarness::Program>.ReplaceProfileReaders);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.GotoAsync($"{listener.Address}window/insights?tab=sessions&window={OpenWindow}&t={listener.Tokens.Mint()}");
        var sessions = page.GetByTestId("dashboard-tab-sessions");
        await Assertions.Expect(sessions).ToHaveAttributeAsync("aria-selected", "true");
        await page.GetByTestId("dashboard-tab-tasks").ClickAsync();
        await Assertions.Expect(sessions).ToHaveAttributeAsync("aria-selected", "false");

        await _head.Attached[OpenWindow](new SurfaceRequest("insights", new Dictionary<string, string> { ["tab"] = "sessions" }));

        await Assertions.Expect(sessions).ToHaveAttributeAsync("aria-selected", "true");
    }

    private void SwitchEventsOn() =>
        Assert.Null(_provider!.GetRequiredService<IAppFeatureSettings>().SetEnabled(EventsFeatures.Events, true));

    private async Task<string?> TitleOfAsync(Guid id) =>
        (await _provider!.GetRequiredService<IKnowledgeEventRepository>().GetAsync(id, TestContext.Current.CancellationToken))?.Title;

    /// <summary>An event with a place already on the map, as an address looked up earlier leaves it.</summary>
    private Task SaveEventAsync(Guid id, string title, DateOnly start, double latitude, double longitude) =>
        _provider!.GetRequiredService<IKnowledgeEventRepository>().SaveAsync(
            KnowledgeEvent.Restore(
                id,
                title,
                series: null,
                start: Value(EventDate.Create(start, time: null, utcOffset: null)),
                end: null,
                dateSource: DateSource.Typed,
                place: Value(Place.Create(
                    "Congress hall",
                    online: false,
                    Value(Address.Create("Main street 1", "1000", "Town", "BE")),
                    AddressLookup.Placed,
                    Value(MapPoint.Create(latitude, longitude)))),
                link: null,
                state: KnowledgeEventState.Going,
                skipReason: null,
                whatToLearn: null,
                keyDates: [],
                ticket: null,
                cost: null,
                notes: [],
                tasks: [],
                verdict: null),
            TestContext.Current.CancellationToken);

    private static T Value<T>(Result<T> result) => Assert.IsType<Ok<T>>(result.Value).Value;

    /// <summary>One transparent pixel for every tile, in the address itself, so nothing is requested.</summary>
    private sealed class BlankTiles : IEventMapTiles
    {
        public Task<EventMapTilesDto?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<EventMapTilesDto?>(new(
                "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7",
                "Test tiles",
                MinZoom: 2,
                MaxZoom: 18));
    }

    private static async Task<IBrowser> LaunchAsync(IPlaywright playwright)
    {
        try
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        }
        catch (PlaywrightException ex)
        {
            Assert.Skip("No Playwright Chromium is installed here: " + ex.Message.Split('\n')[0]);
            throw;
        }
    }

    public void Dispose()
    {
        _provider?.Dispose();
        _head.Dispose();
        _log.Dispose();
        HarnessDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    /// <summary>Presses until the page's circuit answers: a press before it is
    /// connected is lost, so the first one that counts is the proof.</summary>
    private static async Task WaitInteractiveAsync(IPage page)
    {
        var presses = page.GetByTestId("probe-presses");
        var deadline = DateTime.UtcNow + Patience;
        while (await presses.TextContentAsync() == "0")
        {
            Assert.True(DateTime.UtcNow < deadline, "The page's circuit never answered a press.");
            await page.GetByTestId("probe-press").ClickAsync();
            await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);
        }
    }

    [SupportedOSPlatform("windows")]
    private async Task<Listener> StartAsync(TimeProvider? clock = null, Action<IServiceCollection>? compose = null)
    {
        var services = MauiDesktopCompositionTests.MauiShapedServices(_temp.Path);
        compose?.Invoke(services);
        if (clock is not null)
        {
            Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(
                services,
                ServiceDescriptor.Singleton(new WindowLinkTokens(clock)));
        }

        services.AddSingleton(new ShellSurface("probe", "Probe", ShellSurfaceGroup.Takeover, 900, typeof(ProbeSurface), QueryKeys: ["keep"]));
        services.AddSingleton(new ShellSurface("probe-target", "Probe target", ShellSurfaceGroup.Takeover, 901, typeof(ProbeTargetSurface)));
        services.AddSingleton(new ShellSurface("probe-breaking", "Probe breaking", ShellSurfaceGroup.Takeover, 902, typeof(ProbeBreakingSurface)));
        services.AddSingleton<IShellWindows>(_head);
        services.AddLogging(logging => logging.AddProvider(_log));
        services.AddSingleton<ProbeSingleton>();
        // The grants the listener validates bearer tokens against (local ADR 0093 §10): the
        // shared token they replaced is retired, so a test's token is one minted here.
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        services.AddSingleton<Backlog.SharedKernel.Mcp.IMcpGrantStore>(grants);
        services.AddSingleton(new McpGrantTokens(grants, TimeProvider.System));
        services.AddSingleton(new DesktopServiceRegistrations([.. services]));
        _provider = services.BuildServiceProvider();

        var settings = _provider.GetRequiredService<WorkspaceSettingsStore>();
        Assert.Null(settings.SetMcpServerPort(FreePort()));

        var worker = new McpServerWorker(
            _provider,
            settings,
            log: null,
            Path.Combine(AppContext.BaseDirectory, "Backlog.Desktop.WebHarness.staticwebassets.runtime.json"));

        var deadline = DateTime.UtcNow + Patience;
        while (!worker.IsListening)
        {
            Assert.Null(worker.LastError);
            Assert.True(DateTime.UtcNow < deadline, "The listener never came up.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }

        return new Listener(worker, settings, _provider.GetRequiredService<WindowLinkTokens>(), _provider.GetRequiredService<McpGrantTokens>(), grants);
    }

    /// <summary>The head's windows as pages see them: what each reported, by the window's key.</summary>
    // Differs from RecordingShellWindows: disposable, as the head's are, and safe to call from a circuit's own thread.
    private sealed class HeadWindows(string open) : IShellWindows, IDisposable
    {
        /// <summary>Every window asked for, as its surface and query.</summary>
        public ConcurrentQueue<string> Opened { get; } = new();

        public ConcurrentDictionary<string, string> Titles { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, string> Showing { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, Func<SurfaceRequest, Task>> Attached { get; } = new(StringComparer.Ordinal);

        public bool Disposed { get; private set; }

        public bool HasWindow(string windowKey) => windowKey == open;

        public void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null) =>
            Opened.Enqueue(Describe(surfaceId, query ?? new Dictionary<string, string>()));

        public Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null)
        {
            Open(surfaceId, query);
            return Task.FromResult(false);
        }

        public void Close(string windowKey)
        {
        }

        public void SetTitle(string windowKey, string title) => Titles[windowKey] = title;

        public void ActivateMainWindow()
        {
        }

        public void ReportShowing(string windowKey, string surfaceId, IReadOnlyDictionary<string, string> query) =>
            Showing[windowKey] = Describe(surfaceId, query);

        private static string Describe(string surfaceId, IReadOnlyDictionary<string, string> query) =>
            surfaceId + "?" + string.Join('&', query.Select(pair => pair.Key + "=" + pair.Value));

        public IDisposable? Attach(string windowKey, Func<SurfaceRequest, Task> show)
        {
            Attached[windowKey] = show;
            return new Attachment(() => Attached.TryRemove(windowKey, out _));
        }

        public void Dispose() => Disposed = true;

        private sealed class Attachment(Action detach) : IDisposable
        {
            public void Dispose() => detach();
        }
    }

    /// <summary>The errors the head's log was given, with their exceptions.</summary>
    private sealed class HeadLog : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, string Text)> _errors = new();

        public IReadOnlyCollection<(string Category, string Text)> Errors => [.. _errors];

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _errors);

        public void Dispose()
        {
        }

        // Differs from RecordingLogger: one per category, all writing into the provider's shared queue, because the listener logs from its own threads while the test reads it.
        private sealed class Logger(string category, ConcurrentQueue<(string Category, string Text)> errors) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel)) errors.Enqueue((category, formatter(state, exception) + exception));
            }
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private sealed class Listener(
        McpServerWorker worker,
        WorkspaceSettingsStore settings,
        WindowLinkTokens tokens,
        McpGrantTokens grantTokens,
        FileMcpGrantStore grants) : IDisposable
    {
        public WorkspaceSettingsStore Settings { get; } = settings;

        /// <summary>A grant token with every grantable scope, as a registration presents one.</summary>
        public string GrantToken() =>
            grantTokens.Mint(grants.Create("Test agent", Backlog.SharedKernel.Mcp.McpScopes.Grantable, "test").Id).Token!.Value;

        public WindowLinkTokens Tokens { get; } = tokens;

        public string Address { get; } = $"http://127.0.0.1:{settings.McpServerPort}/";

        /// <summary>A browser of the test's own: it keeps the cookies it is given
        /// and follows no redirect, so a test sees each one.</summary>
        public HttpClient Client(out CookieContainer cookies)
        {
            cookies = new CookieContainer();
            return LoopbackBrowser.Create(cookies, new Uri(Address));
        }

        /// <summary>A browser admitted the way a person is: by a tokenized link's
        /// first load, whose cookie it then carries.</summary>
        public async Task<HttpClient> AdmittedClientAsync()
        {
            var client = Client(out _);
            using var admitted = await client.GetAsync($"/window/probe?t={Tokens.Mint()}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, admitted.StatusCode);
            return client;
        }

        public void Dispose() => worker.Dispose();
    }
}

/// <summary>A surface of the test's own: the query it was handed, a press it counts,
/// which window's navigator it was given, a jump to <see cref="ProbeTargetSurface"/>, and a link to
/// it and to Settings, the length of the text typed in it, and a Devbook demo it opens and
/// names.</summary>
public sealed class ProbeSurface : ComponentBase
{
    [Parameter]
    public IReadOnlyDictionary<string, string>? Query { get; set; }

    [Parameter]
    public EventCallback OnClose { get; set; }

    [Inject]
    private ISurfaceNavigator Navigator { get; set; } = default!;

    [Inject]
    private ProbeSingleton Shared { get; set; } = default!;

    [Inject]
    private IDevbookDemoWindows Demos { get; set; } = default!;

    private int _presses;
    private int _typed;
    private bool _titled;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "data-testid", "probe-query");
        builder.AddContent(2, string.Join('&', (Query ?? new Dictionary<string, string>()).Select(pair => pair.Key + "=" + pair.Value)));
        builder.CloseElement();

        builder.OpenElement(3, "p");
        builder.AddAttribute(4, "data-testid", "probe-presses");
        builder.AddContent(5, _presses);
        builder.CloseElement();

        builder.OpenElement(6, "p");
        builder.AddAttribute(7, "data-testid", "probe-window");
        builder.AddContent(8, RuntimeHelpers.GetHashCode(Navigator));
        builder.CloseElement();

        builder.OpenElement(9, "button");
        builder.AddAttribute(10, "data-testid", "probe-press");
        builder.AddAttribute(11, "onclick", EventCallback.Factory.Create(this, () => _presses++));
        builder.AddContent(12, "Press");
        builder.CloseElement();

        builder.OpenElement(13, "button");
        builder.AddAttribute(14, "data-testid", "probe-jump");
        builder.AddAttribute(15, "onclick", EventCallback.Factory.Create(this, () => Navigator.Show("probe-target")));
        builder.AddContent(16, "Jump");
        builder.CloseElement();

        builder.OpenElement(17, "p");
        builder.AddAttribute(18, "data-testid", "probe-singleton");
        builder.AddContent(19, Shared.Id);
        builder.CloseElement();

        builder.OpenElement(20, "a");
        builder.AddAttribute(21, "data-testid", "probe-settings-link");
        builder.AddAttribute(22, "href", "settings/storage#brain-folder");
        builder.AddContent(23, "Settings");
        builder.CloseElement();

        builder.OpenElement(24, "a");
        builder.AddAttribute(25, "data-testid", "probe-surface-link");
        builder.AddAttribute(26, "href", "window/probe-target");
        builder.AddContent(27, "Target");
        builder.CloseElement();

        builder.OpenElement(28, "textarea");
        builder.AddAttribute(29, "data-testid", "probe-text");
        builder.AddAttribute(30, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, typed => _typed = typed.Value?.ToString()?.Length ?? 0));
        builder.CloseElement();

        builder.OpenElement(31, "p");
        builder.AddAttribute(32, "data-testid", "probe-typed");
        builder.AddContent(33, _typed);
        builder.CloseElement();

        builder.OpenElement(34, "button");
        builder.AddAttribute(35, "data-testid", "probe-demo-open");
        builder.AddAttribute(36, "onclick", EventCallback.Factory.Create(this, () => Demos.Open("backlog", "domain/devbook", "demos/open.html", "start")));
        builder.AddContent(37, "New window");
        builder.CloseElement();

        builder.OpenElement(38, "button");
        builder.AddAttribute(39, "data-testid", "probe-demo-title");
        builder.AddAttribute(40, "onclick", EventCallback.Factory.Create(this, TitleDemo));
        builder.AddContent(41, _titled ? "Titled" : "Title");
        builder.CloseElement();
    }

    private void TitleDemo()
    {
        Demos.SetTitle("Shown demo");
        _titled = true;
    }
}

/// <summary>A disposable singleton of the desktop container's, which a page uses
/// and must never dispose.</summary>
public sealed class ProbeSingleton : IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();

    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

/// <summary>A surface that throws as it goes, which no error boundary catches: it is out of the
/// tree by then.</summary>
public sealed class ProbeBreakingSurface : ComponentBase, IDisposable
{
    public const string Reason = "The probe broke its circuit.";

    [Parameter]
    public IReadOnlyDictionary<string, string>? Query { get; set; }

    [Parameter]
    public EventCallback OnClose { get; set; }

    [Inject]
    private ISurfaceNavigator Navigator { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "data-testid", "probe-leave");
        builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, () => Navigator.Show("probe-target")));
        builder.AddContent(3, "Leave");
        builder.CloseElement();
    }

#pragma warning disable CA1065 // Throwing here is what the probe is for.
    public void Dispose() => throw new InvalidOperationException(Reason);
#pragma warning restore CA1065
}

/// <summary>Where <see cref="ProbeSurface"/> jumps to.</summary>
public sealed class ProbeTargetSurface : ComponentBase
{
    [Parameter]
    public IReadOnlyDictionary<string, string>? Query { get; set; }

    [Parameter]
    public EventCallback OnClose { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "data-testid", "probe-target");
        builder.AddContent(2, "Target");
        builder.CloseElement();
    }
}

/// <summary>
/// An <see cref="HttpClient"/> that holds cookies the way a browser does on loopback.
/// A browser treats <c>http://localhost</c> and <c>http://127.0.0.1</c> as a secure
/// context, so it keeps a <c>Secure</c> cookie set there and sends it back over plain
/// http; <see cref="CookieContainer"/> sends one only to an <c>https</c> address. So
/// the container is read and written under the address's <c>https</c> form, which
/// for a cookie — scoped to a host, not to a port or a scheme — is the same jar.
/// </summary>
internal static class LoopbackBrowser
{
    public static HttpClient Create(CookieContainer cookies, Uri? baseAddress = null)
    {
#pragma warning disable CA2000 // The client owns the handler chain and disposes it.
        var handler = new LoopbackCookieHandler(cookies)
        {
            InnerHandler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false },
        };
#pragma warning restore CA2000
        return new HttpClient(handler, disposeHandler: true) { BaseAddress = baseAddress };
    }

    /// <summary>The address the container is read and written under.</summary>
    public static Uri AsSecure(Uri address) => new UriBuilder(address) { Scheme = Uri.UriSchemeHttps }.Uri;

    private sealed class LoopbackCookieHandler(CookieContainer cookies) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = AsSecure(request.RequestUri!);
            var header = cookies.GetCookieHeader(address);
            if (header.Length > 0)
            {
                request.Headers.Add("Cookie", header);
            }

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.Headers.TryGetValues("Set-Cookie", out var set))
            {
                foreach (var cookie in set)
                {
                    cookies.SetCookies(address, cookie);
                }
            }

            return response;
        }
    }
}
