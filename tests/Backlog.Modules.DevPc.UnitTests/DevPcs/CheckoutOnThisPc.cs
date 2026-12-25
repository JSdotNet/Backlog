using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.UnitTests.DevPcs;

/// <summary>
/// An existing checkout folder without a tool list, and the app's own tools service and reader over it.
/// "This PC" is a temporary home folder, and no command starts.
/// </summary>
internal sealed class CheckoutOnThisPc : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-checkout");
    private readonly DevToolHostManifestPaths _manifests;

    public CheckoutOnThisPc()
    {
        Directory.CreateDirectory(Folder);
        Settings = new DevPcsSettingsStore(Folders.SettingsPath);

        var home = _temp.Combine("home");
        _manifests = DevToolHostManifestPaths.ForUser(home, Path.Combine(home, "roaming"), Path.Combine(home, "local"));
        Tools = new DevPcsToolService(
            Settings,
            new ToolListReader(Folders, new HttpClient(new GitHub(this))),
            path => new DevToolService(path, new NoProcessRunner(), DevToolService.DefaultConcurrency, claudeDesktopConfigPaths: [])
            {
                Pc = TestMachine.DevPc,
                PcConfigPath = Folders.PcConfigPath,
                ClaudeFolder = Path.Combine(home, ".claude"),
                HostManifestPaths = _manifests
            });
    }

    public DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    public DevPcsSettingsStore Settings { get; }

    public DevPcsToolService Tools { get; }

    public string Folder => _temp.Combine("checkout");

    public string ListPath => Path.Combine(Folder, ".tools", "ai-tools.json");

    /// <summary>The list GitHub answers; null while GitHub cannot be reached.</summary>
    public string? GitHubList { get; set; }

    /// <summary>Makes the checkout the source the settings name.</summary>
    public void Choose() =>
        Assert.True(Settings.Save(Settings.Load() with { Source = ToolListSource.Checkout, CheckoutPath = Folder }));

    public void WriteList(string list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListPath)!);
        File.WriteAllText(ListPath, list);
    }

    /// <summary>A file named <c>.tools</c> keeps the list's folder from being made on every platform.</summary>
    public void BlockWriting() => File.WriteAllText(Path.Combine(Folder, ".tools"), "in the way");

    /// <summary>Registers an MCP server with Claude for this user, with a token in a header and in its environment.</summary>
    public void RegisterServerWithToken(string token) => Write(_manifests.ClaudeUserConfig, $$"""
        {
          "mcpServers": {
            "tracker": { "type": "http", "url": "https://tracker.example/mcp", "headers": { "Authorization": "Bearer {{token}}" }, "env": { "TRACKER_KEY": "{{token}}" } }
          }
        }
        """);

    /// <summary>Installs one Claude plugin for a single project only.</summary>
    public void InstallProjectPlugin() => Write(_manifests.ClaudeInstalledPlugins, """
        {
          "version": 2,
          "plugins": { "finance-only@team": [ { "scope": "project", "projectPath": "D:\\Repos\\finance" } ] }
        }
        """);

    public void Dispose()
    {
        Tools.Dispose();
        _temp.Dispose();
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>GitHub holding <see cref="GitHubList"/> and none of the files beside it.</summary>
    private sealed class GitHub(CheckoutOnThisPc pc) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (pc.GitHubList is not { } list) throw new HttpRequestException("No route to host.");

            return Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/ai-tools.json", StringComparison.Ordinal)
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(list) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }
}
