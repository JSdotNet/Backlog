using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace Backlog.EndToEndTests;

/// <summary>
/// One Brain scenario's setting: a browser on the desktop harness, and a Brain
/// folder of the scenario's own under the temp folder — outside every repository,
/// and never the person's.
///
/// <para>The harness's Brain setting is this worktree's, but somebody may have
/// pointed it at a folder of their own. The folder the card held is remembered
/// before the scenario touches it and typed back in when the scenario is disposed,
/// pass or fail; the scenario's folder is then deleted. Nothing is ever written
/// into the remembered folder.</para>
/// </summary>
internal sealed class BrainScenario : IAsyncDisposable
{
    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;
    private readonly string _remembered;
    private readonly TemporaryDirectory _folder;
    private readonly List<string> _filed = [];

    private BrainScenario(IPlaywright playwright, IBrowser browser, AspireAppHost appHost, DesktopHarness desktop, string remembered, TemporaryDirectory folder, Evidence evidence, string token)
    {
        _playwright = playwright;
        _browser = browser;
        AppHost = appHost;
        Desktop = desktop;
        _remembered = remembered;
        _folder = folder;
        Evidence = evidence;
        Token = token;
    }

    public AspireAppHost AppHost { get; }

    /// <summary>The desktop page; replaced by <see cref="ReopenAsync"/>.</summary>
    public DesktopHarness Desktop { get; private set; }

    /// <summary>The scenario's Brain folder, created empty.</summary>
    public string Folder => _folder.Path;

    public Evidence Evidence { get; }

    /// <summary>Stamped on every title the scenario writes into the shared
    /// workspace, so it only ever looks for its own rows.</summary>
    public string Token { get; }

    public static async Task<BrainScenario> OpenAsync(string scenario, CancellationToken cancellationToken)
    {
        E2EBrowser.SkipUnlessEnabled();

        var appHost = AspireAppHost.ForThisWorktree();
        await appHost.WaitHealthyAsync(DesktopHarness.Resource, TimeSpan.FromMinutes(10), cancellationToken);

        var token = DateTime.Now.ToString("MMdd-HHmmss", CultureInfo.InvariantCulture);
        var folder = new TemporaryDirectory($"backlog-e2e-brain-{scenario}-{token}");

        var playwright = await Playwright.CreateAsync();
        var browser = await E2EBrowser.LaunchAsync(playwright);

        var desktop = await DesktopHarness.OpenAsync(browser, appHost, cancellationToken);
        var remembered = await desktop.BrainFolderAsync();
        TestContext.Current.SendDiagnosticMessage($"Brain folder before the run: '{remembered}'; this scenario's: {folder.Path}");

        return new BrainScenario(playwright, browser, appHost, desktop, remembered, folder, Evidence.For($"brain-{scenario}"), token);
    }

    /// <summary>Points the harness at the scenario's folder.</summary>
    public async Task UseFolderAsync()
    {
        await Desktop.OpenBrainCardAsync();
        await Desktop.SetBrainFolderAsync(Folder);
    }

    /// <summary>Writes a file into the scenario's folder, creating its folder.</summary>
    public void Write(string relativePath, string content)
    {
        var path = Path.Combine(Folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Files <paramref name="count"/> tasks through the harness's <c>/mcp</c>, against
    /// <paramref name="repository"/> (<c>owner/name</c>) or, when null, against none. Every one
    /// is deleted again when the scenario is disposed.</summary>
    public async Task FileTasksAsync(int count, string? repository, CancellationToken cancellationToken)
    {
        using var mcp = await HarnessMcp.ConnectAsync(AppHost, cancellationToken);
        for (var filed = 0; filed < count; filed++)
        {
            var created = await mcp.CallAsync("create_item", new JsonObject
            {
                ["rawText"] = $"# Brain scenario {Token} task {_filed.Count + 1}\n`task`",
                ["repository"] = repository
            }, cancellationToken);
            _filed.Add(created["id"]!.GetValue<string>());
        }
    }

    /// <summary>The Markdown files in one area folder of the scenario's Brain.</summary>
    public IReadOnlyList<string> NotesIn(string area) =>
        Directory.Exists(Path.Combine(Folder, area))
            ? Directory.GetFiles(Path.Combine(Folder, area), "*.md").Order(StringComparer.Ordinal).ToList()
            : [];

    /// <summary>A fresh page on the harness, after it was restarted.</summary>
    public async Task ReopenAsync(CancellationToken cancellationToken)
    {
        await Desktop.Page.Context.CloseAsync();
        Desktop = await DesktopHarness.OpenAsync(_browser, AppHost, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            // Where it stands: a tab closed while busy says no goodbye, and the server keeps its
            // circuit for minutes, writing the scope that circuit holds at every task change.
            if (await Desktop.Page.GetByTestId("repository-scope").CountAsync() > 0) await Desktop.ClearScopeAsync();
        }
        catch (Exception exception)
        {
            TestContext.Current.SendDiagnosticMessage(
                $"Could not clear the repository scope on the scenario's own page: {exception.Message}. A fresh page clears it next.");
        }

        try
        {
            // Before a header below is opened: the harness counts a tab as open until its connection
            // drops, and a Brain tab still open would have that header say so.
            foreach (var page in _browser.Contexts.SelectMany(context => context.Pages).ToList()) await page.CloseAsync();

            // A token of its own, as in every step here: a test that ran into its timeout has its
            // own cancelled.
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var desktop = await DesktopHarness.OpenAsync(_browser, AppHost, deadline.Token);
            // The scope is remembered for the next run too, where it would hide another test's tasks.
            await desktop.ShowTasksAsync();
            await desktop.ClearScopeAsync();
        }
        catch (Exception exception)
        {
            TestContext.Current.SendDiagnosticMessage(
                $"Could not clear the repository scope: {exception.Message}. Let go of its pressed chips by hand.");
        }

        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var desktop = await DesktopHarness.OpenAsync(_browser, AppHost, deadline.Token);
            await desktop.OpenBrainCardAsync();
            await desktop.SetBrainFolderAsync(_remembered);
        }
        catch (Exception exception)
        {
            TestContext.Current.SendDiagnosticMessage(
                $"Could not set the Brain folder back to '{_remembered}': {exception.Message}. Type it into Settings › Storage by hand.");
        }

        await DeleteFiledTasksAsync();

        await _browser.DisposeAsync();
        _playwright.Dispose();

        _folder.Dispose();
    }

    private async Task DeleteFiledTasksAsync()
    {
        if (_filed.Count == 0) return;

        // A token of its own: a test that ran into its timeout has its own cancelled.
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var left = _filed.Count;
        try
        {
            var desktop = await DesktopHarness.OpenAsync(_browser, AppHost, deadline.Token);
            await desktop.ShowAllTasksAsync();
            await desktop.ClearScopeAsync();

            // Last filed first: a delete ranks, and so saves, every entry after it again.
            for (; left > 0; left--)
            {
                deadline.Token.ThrowIfCancellationRequested();
                await TryDeleteAsync(desktop, _filed[left - 1]);
            }
        }
        catch (Exception exception)
        {
            TestContext.Current.SendDiagnosticMessage(
                $"Could not delete {left} of this scenario's {_filed.Count} tasks: {exception.Message}. Delete 'Brain scenario {Token} task 1' to 'task {left}' by hand.");
        }
    }

    /// <summary>Deletes one task; one that will not go does not keep the others.</summary>
    private async Task TryDeleteAsync(DesktopHarness desktop, string id)
    {
        try
        {
            await desktop.DeleteTaskByIdAsync(id);
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            TestContext.Current.SendDiagnosticMessage(
                $"Could not delete the task {id}: {exception.Message}. Look for 'Brain scenario {Token} task <n>' and delete it by hand.");
        }
    }
}
