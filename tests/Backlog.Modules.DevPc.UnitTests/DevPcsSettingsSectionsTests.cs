using Backlog.Modules.DevPc.ToolList;
using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.UI.Components.AppUpdate;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// Dev PCs' Settings, its sections on this PC's own choices, app updates and Backlog
/// (.devbook/domain/dev-pc-management/features.md#settings). The choices are real files and the tools
/// service is the app's, over a runner that starts nothing.
/// </summary>
public sealed class DevPcsSettingsSectionsTests : IDisposable
{
    private const string OnInTheList = """{ "format": 2, "plugins": [ { "name": "qa", "enabled": true } ] }""";

    private const string OffInTheList = """{ "format": 2, "plugins": [ { "name": "qa", "enabled": false } ] }""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _temp = new("devpcs-settings-sections");
    private readonly NoProcessRunner _runner = new();
    private readonly BunitContext _context = DevPcsToolListTests.OverviewContext(new ToolsPaneTests.FakeDevToolService());
    private readonly DevPcsToolService _tools;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _references = new();

    public DevPcsSettingsSectionsTests()
    {
        Directory.CreateDirectory(Folders.Root);

        var reading = new ToolListReading(ListPath, ToolListOrigin.GitHub, CanEdit: false, DateTimeOffset.UnixEpoch, 1, "Found.");
        _tools = new DevPcsToolService(
            new DevPcsSettingsStore(Folders.SettingsPath),
            new FixedReader(reading),
            path => new DevToolService(path, _runner, DevToolService.DefaultConcurrency)
            {
                Pc = TestMachine.DevPc,
                PcConfigPath = Folders.PcConfigPath
            });

        _context.Services.AddSingleton(Folders);
        _context.Services.AddSingleton<IDevToolService>(_tools);
        _context.Services.AddSingleton<IDevPcsToolList>(_tools);
        _context.Services.AddSingleton<IPerPcChoicesImport>(new PerPcChoicesImport(Folders));
    }

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    private string ListPath => _temp.Combine("ai-tools.json");

    public void Dispose()
    {
        _context.Dispose();
        _tools.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task An_entry_off_here_and_on_in_the_list()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        Assert.Contains("On in the list, off here", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);
        Assert.Equal("Follow the list for qa", FollowButton(settings, "plugin:qa").GetAttribute("aria-label"));
    }

    [Fact]
    public async Task An_entry_on_here_and_off_in_the_list()
    {
        var settings = await OpenAsync(OffInTheList, """{ "plugins": [ { "name": "qa", "enabled": true } ] }""");

        Assert.Contains("Off in the list, on here", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_choice_equal_to_the_list_is_listed_too()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": true } ] }""");

        Assert.Contains("On in the list and on here, by this PC's own choice", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);
        Assert.Equal("Follow the list", FollowButton(settings, "plugin:qa").TextContent.Trim());
    }

    [Fact]
    public async Task A_choice_for_an_entry_that_left_the_list_is_not_listed()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "gone", "enabled": false }, { "name": "qa", "enabled": false } ] }""");

        Assert.Contains("qa", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);
        Assert.Single(settings.FindAll("[data-testid='devpcs-settings-choice']"));
    }

    [Fact]
    public async Task Following_the_list_removes_the_override()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        Follow(settings, "plugin:qa");

        Assert.DoesNotContain("enabled", File.ReadAllText(Folders.PcConfigPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_change_to_the_list_reaches_this_PC()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": true } ] }""");
        Follow(settings, "plugin:qa");

        File.WriteAllText(ListPath, OffInTheList);

        Assert.False((await RowInTheToolListAsync("plugin:qa")).ConfiguredEnabled);
    }

    [Fact]
    public async Task Done_here_stays_when_the_list_is_followed()
    {
        var settings = await OpenAsync(
            """{ "format": 2, "applications": [ { "id": "signed-in", "name": "Signed in", "provider": "manual", "enabled": true } ] }""",
            """{ "applications": [ { "id": "signed-in", "enabled": false, "acknowledged": true } ] }""");

        Follow(settings, "app:signed-in");

        var row = await RowInTheToolListAsync("app:signed-in");
        Assert.Equal((true, true), (row.ConfiguredEnabled, row.Acknowledged));
    }

    [Fact]
    public async Task Following_the_list_installs_nothing()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        Follow(settings, "plugin:qa");

        Assert.Empty(_runner.Ran);
    }

    /// <summary>Said without a list too: the same file names the herdr folders, which would otherwise
    /// read as none.</summary>
    [Theory]
    [InlineData(OnInTheList)]
    [InlineData(null)]
    public async Task Choices_that_cannot_be_read_are_said_so(string? list)
    {
        var settings = await OpenAsync(list, "{ not json");

        settings.WaitForAssertion(() => Assert.StartsWith(
            "This PC's choices could not be read",
            settings.Find("[data-testid='devpcs-settings-choices-problem']").TextContent.Trim(),
            StringComparison.Ordinal));
    }

    /// <summary>The pressed button goes with its row, so the focus moves on instead of falling off the page.</summary>
    [Fact]
    public async Task Following_the_list_moves_the_focus_to_the_next_entry()
    {
        var settings = await OpenAsync(
            """{ "format": 2, "plugins": [ { "name": "qa", "enabled": true }, { "name": "devbook", "enabled": true } ] }""",
            """{ "plugins": [ { "name": "qa", "enabled": false }, { "name": "devbook", "enabled": false } ] }""");

        FollowButton(settings, "plugin:devbook");

        Follow(settings, "plugin:qa");

        settings.WaitForAssertion(() => Assert.Equal(_references["Follow the list for devbook"], LastFocused()));
    }

    [Fact]
    public async Task Following_the_list_on_the_last_entry_moves_the_focus_to_the_sections_heading()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        Follow(settings, "plugin:qa");

        settings.WaitForAssertion(() => Assert.Equal(_references["Different on this PC"], LastFocused()));
    }

    [Fact]
    public async Task A_list_read_again_changes_what_is_different()
    {
        var settings = await OpenAsync(OnInTheList, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");
        Assert.Contains("On in the list, off here", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);

        File.WriteAllText(ListPath, OffInTheList);
        await _tools.ReloadAsync(Ct);

        settings.WaitForAssertion(() => Assert.Contains("Off in the list and off here, by this PC's own choice", TextOf(settings, "devpcs-settings-choice"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Imported_choices_are_listed()
    {
        var old = _temp.Combine(".tools", "this-pc");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "ai-tools.json"), """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");
        var settings = await OpenAsync(OnInTheList, choices: null);
        Assert.Empty(settings.FindAll("[data-testid='devpcs-settings-choice']"));

        settings.Find("[data-testid='devpcs-settings-import-open']").Click();
        settings.Find("[data-testid='devpcs-import-folder']").Input(old);
        settings.Find("[data-testid='devpcs-import-run']").Click();

        Assert.Contains("On in the list, off here", RowOf(settings, "plugin:qa"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dev_PCs_is_up_to_date()
    {
        var settings = await OpenAsync(new FakeAppUpdate(AppUpdateCheckResult.UpToDate()));

        settings.WaitForAssertion(() => Assert.Contains("Dev PCs is up to date", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_now_finds_a_new_version()
    {
        var settings = await OpenAsync(new FakeAppUpdate(AppUpdateCheckResult.UpToDate(), AppUpdateCheckResult.Available()));
        settings.WaitForAssertion(() => Assert.Contains("Dev PCs is up to date", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal));

        settings.Find("[data-testid='devpcs-settings-update-check']").Click();

        settings.WaitForAssertion(() => Assert.Contains("A new version of Dev PCs is available", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_check_fails()
    {
        var settings = await OpenAsync(new FakeAppUpdate(AppUpdateCheckResult.UpToDate(), AppUpdateCheckResult.Failed("Check your connection and try again.")));

        settings.WaitForElement("[data-testid='devpcs-settings-update-check']").Click();

        settings.WaitForAssertion(() =>
        {
            Assert.Contains("Dev PCs could not check for a new version", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal);
            Assert.Contains("Check your connection and try again.", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_copy_that_is_not_updated_this_way()
    {
        var settings = await OpenAsync(new FakeAppUpdate(AppUpdateCheckResult.Unsupported("This copy was not installed from its installer file.")));

        settings.WaitForAssertion(() => Assert.Contains("This copy was not installed from its installer file.", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal));
        Assert.Contains("Dev PCs does not update this copy itself", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal);
        Assert.Empty(settings.FindAll("[data-testid='devpcs-settings-update-check']"));
    }

    /// <summary>A check takes a moment, so what it is doing is on screen until it answers.</summary>
    [Fact]
    public async Task A_check_still_running_says_so()
    {
        var update = new FakeAppUpdate(AppUpdateCheckResult.UpToDate()) { Holding = new TaskCompletionSource() };
        var settings = await OpenAsync(update);

        Assert.Contains("Checking for a new version", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal);
        Assert.Equal("true", settings.Find("[data-testid='devpcs-settings-update-check']").GetAttribute("aria-busy"));

        update.Holding.SetResult();
        settings.WaitForAssertion(() => Assert.Contains("Dev PCs is up to date", TextOf(settings, "devpcs-settings-update"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Open_Backlog_opens_it()
    {
        var backlog = new FakeBacklog { Installed = true, Opens = true };
        var settings = await OpenAsync(backlog);
        settings.WaitForAssertion(() => Assert.Contains("Backlog is installed on this PC", TextOf(settings, "devpcs-settings-backlog"), StringComparison.Ordinal));
        Assert.Contains("Backlog registers its own MCP server", TextOf(settings, "devpcs-settings-backlog"), StringComparison.Ordinal);

        settings.Find("[data-testid='devpcs-settings-backlog-open']").Click();

        settings.WaitForAssertion(() => Assert.True(backlog.Opened));
        Assert.Empty(settings.FindAll("[data-testid='devpcs-settings-backlog-problem']"));
    }

    [Fact]
    public async Task Backlog_is_not_installed()
    {
        var settings = await OpenAsync(new FakeBacklog());

        settings.WaitForAssertion(() => Assert.Contains("Backlog is not installed on this PC", TextOf(settings, "devpcs-settings-backlog"), StringComparison.Ordinal));
        Assert.Contains("Backlog registers its own MCP server", TextOf(settings, "devpcs-settings-backlog"), StringComparison.Ordinal);
        Assert.Empty(settings.FindAll("[data-testid='devpcs-settings-backlog-open']"));
    }

    [Fact]
    public async Task Backlog_does_not_open()
    {
        var settings = await OpenAsync(new FakeBacklog { Installed = true, Opens = false });

        settings.WaitForElement("[data-testid='devpcs-settings-backlog-open']").Click();

        settings.WaitForAssertion(() => Assert.Equal(
            "Backlog could not be opened.",
            settings.Find("[data-testid='devpcs-settings-backlog-problem']").TextContent.Trim()));
    }

    // Settings can redraw while its window closes, when the window's services can no longer be
    // asked for anything. Each section below still draws what it drew.

    [Fact]
    public async Task App_updates_still_redraw_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        window.Add<IDevPcsAppUpdate>(_context.Services, new FakeAppUpdate(AppUpdateCheckResult.UpToDate()));
        var fields = _context.Render<AppUpdateFields>();

        window.Close();
        fields.Render();

        Assert.Contains("Dev PCs is up to date", fields.Find("[data-testid='devpcs-settings-update']").TextContent, StringComparison.Ordinal);
        await ClosingWindow.AssertNoRedrawFailedAsync(_context);
    }

    [Fact]
    public async Task A_folder_field_still_offers_Browse_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        window.Add<IDevPcsFolderPicker>(_context.Services, new CancelledPicker());
        var field = _context.Render<FolderField>(parameters => parameters
            .Add(p => p.Label, "Folder")
            .Add(p => p.BrowseTestId, "browse"));

        window.Close();
        field.Render();

        Assert.Equal("Browse", field.Find("[data-testid='browse']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(_context);
    }

    [Fact]
    public async Task The_MCP_server_still_redraws_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var server = new FakeMcpServer { Address = new Uri("http://localhost:5010/mcp") };
        window.Add<IDevPcsMcpServer>(_context.Services, server);
        window.Add<IDevPcsClaudeRegistration>(_context.Services, new RegisteredInClaude());
        var fields = _context.Render<McpServerFields>();

        window.Close();
        server.Address = new Uri("http://localhost:5011/mcp");
        fields.Render();

        Assert.Contains("Listening on http://localhost:5011/mcp", fields.Markup, StringComparison.Ordinal);
        Assert.Equal("Registered.", fields.Find("[data-testid='devpcs-settings-mcp-claude']").TextContent);
        Assert.NotNull(fields.Find("[data-testid='devpcs-settings-mcp-remove']"));
        await ClosingWindow.AssertNoRedrawFailedAsync(_context);
    }

    [Fact]
    public async Task The_MCP_server_is_let_go_of_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var server = new FakeMcpServer();
        window.Add<IDevPcsMcpServer>(_context.Services, server);
        _context.Render<McpServerFields>();
        Assert.Equal(1, server.Listeners);

        window.Close();
        await _context.DisposeComponentsAsync();

        Assert.Equal(0, server.Listeners);
    }

    private async Task<IRenderedComponent<DevPcsSettingsScreen>> OpenAsync(string? list, string? choices)
    {
        if (list is not null) File.WriteAllText(ListPath, list);
        if (choices is not null) File.WriteAllText(Folders.PcConfigPath, choices);
        await _tools.ReloadAsync(Ct);

        // On the dispatcher, so no render comes between the first one and the recording.
        return await _context.Renderer.Dispatcher.InvokeAsync(() =>
        {
            var settings = _context.Render<DevPcsSettingsScreen>();
            settings.OnMarkupUpdated += (_, _) => RecordReferences(settings);
            RecordReferences(settings);
            return settings;
        });
    }

    private Task<IRenderedComponent<DevPcsSettingsScreen>> OpenAsync(IDevPcsAppUpdate update)
    {
        _context.Services.AddSingleton(update);
        return OpenAsync(OnInTheList, choices: null);
    }

    private Task<IRenderedComponent<DevPcsSettingsScreen>> OpenAsync(IBacklogLauncher backlog)
    {
        _context.Services.AddSingleton(backlog);
        return OpenAsync(OnInTheList, choices: null);
    }

    private static string RowOf(IRenderedComponent<DevPcsSettingsScreen> settings, string key) =>
        settings.WaitForElement($"[data-tool-key='{key}']").TextContent;

    private static AngleSharp.Dom.IElement FollowButton(IRenderedComponent<DevPcsSettingsScreen> settings, string key) =>
        settings.WaitForElement($"[data-tool-key='{key}'] button");

    /// <summary>Presses Follow the list and waits for the row to go, which is when the choice is out.</summary>
    private static void Follow(IRenderedComponent<DevPcsSettingsScreen> settings, string key)
    {
        FollowButton(settings, key).Click();
        settings.WaitForAssertion(() => Assert.Empty(settings.FindAll($"[data-tool-key='{key}']")));
    }

    /// <summary>Keeps the reference of each element by its name. Blazor writes a reference in the render
    /// that creates the element only, so it is gone from the markup after the next one.</summary>
    private void RecordReferences(IRenderedComponent<DevPcsSettingsScreen> settings)
    {
        foreach (var element in settings.FindAll("*"))
        {
            if (element.GetAttribute("blazor:elementreference") is { Length: > 0 } reference)
            {
                _references[element.GetAttribute("aria-label") ?? element.TextContent.Trim()] = reference;
            }
        }
    }

    private string? LastFocused() =>
        _context.JSInterop.Invocations
            .LastOrDefault(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal))
            .Arguments is [Microsoft.AspNetCore.Components.ElementReference reference, ..] ? reference.Id : null;

    private static string TextOf(IRenderedComponent<DevPcsSettingsScreen> settings, string section) =>
        settings.Find($"[data-testid='{section}']").TextContent;

    private async Task<DevToolInfo> RowInTheToolListAsync(string key) =>
        Assert.Single((await _tools.ListAsync(Ct)).Tools, tool => tool.Key == key);

    /// <summary>Answers the results given, one per check, the last again after that.</summary>
    private sealed class FakeAppUpdate(params AppUpdateCheckResult[] results) : IDevPcsAppUpdate
    {
        private int _checks;

        /// <summary>Holds every check until it completes; null answers at once.</summary>
        public TaskCompletionSource? Holding { get; init; }

        public async Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
        {
            if (Holding is { } holding) await holding.Task;

            return results[Math.Min(_checks++, results.Length - 1)];
        }
    }

    private sealed class CancelledPicker : IDevPcsFolderPicker
    {
        public Task<string?> PickFolderAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
    }

    /// <summary>A server that counts who listens to it.</summary>
    private sealed class FakeMcpServer : IDevPcsMcpServer
    {
        public Uri? Address { get; set; }

        public string? LastError => null;

        public int Listeners { get; private set; }

        public event Action? Changed
        {
            add => Listeners++;
            remove => Listeners--;
        }
    }

    private sealed class RegisteredInClaude : IDevPcsClaudeRegistration
    {
        private static readonly Task<DevPcsClaudeOutcome> Registered =
            Task.FromResult(new DevPcsClaudeOutcome(DevPcsClaudeState.Registered, "Registered."));

        public Task<DevPcsClaudeOutcome> DescribeAsync(CancellationToken ct = default) => Registered;

        public Task<DevPcsClaudeOutcome> RegisterAsync(CancellationToken ct = default) => Registered;

        public Task<DevPcsClaudeOutcome> RemoveAsync(CancellationToken ct = default) => Registered;
    }

    private sealed class FakeBacklog : IBacklogLauncher
    {
        public bool Installed { get; init; }

        public bool Opens { get; init; }

        public bool Opened { get; private set; }

        public Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default) => Task.FromResult(Installed);

        public Task<bool> OpenAsync(CancellationToken cancellationToken = default)
        {
            Opened = Opens;
            return Task.FromResult(Opens);
        }
    }

    private sealed class FixedReader(ToolListReading reading) : IToolListReader
    {
        public Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default) => Task.FromResult(reading);
    }
}
