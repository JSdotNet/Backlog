using System.Net;

using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.UnitTests.DevPcs;

/// <summary>
/// Where the Dev PCs app reads its tool list from: GitHub's main branch without a sign-in, or a
/// checkout the settings name, and the copy it keeps for a start without either
/// (local ADR 0103 §4).
/// </summary>
public sealed class ToolListReaderTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string List = """
        {
          "format": 2,
          "claude": { "marketplaces": [ { "name": "m", "source": "https://example.invalid/m.git" } ] },
          "applications": [
            { "name": "Tool", "winget": "Vendor.Tool" },
            { "name": "Scripted", "script": "install-scripted.ps1" }
          ]
        }
        """;

    private static readonly Uri GitHub = new("https://github.invalid/main/.tools/");

    private readonly TemporaryDirectory _temp = new("devpcs-list");
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero));

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task GitHub_is_read_without_a_sign_in_and_kept_with_its_guide_and_scripts()
    {
        var github = new FakeGitHub
        {
            ["ai-tools.json"] = List,
            ["developer-pc-guide.md"] = "# Guide",
            ["scripts/install-scripted.ps1"] = "Write-Host scripted"
        };

        var reading = await Reader(github).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal(ToolListOrigin.GitHub, reading.Origin);
        Assert.False(reading.CanEdit);
        Assert.Equal(Folders.ListCopyPath, reading.CatalogPath);
        Assert.Equal(3, reading.Entries);
        Assert.Equal("Found: 3 entries on GitHub, main branch. You can use this list, but not edit it.", reading.Message);
        Assert.Equal(List, File.ReadAllText(Folders.ListCopyPath));
        Assert.Equal("# Guide", File.ReadAllText(Path.Combine(Folders.ListCopyFolder, "developer-pc-guide.md")));
        Assert.Equal("Write-Host scripted", File.ReadAllText(Path.Combine(Folders.ListCopyFolder, "scripts", "install-scripted.ps1")));
        Assert.All(github.Requests, request => Assert.Null(request.Headers.Authorization));
    }

    /// <summary>The disk-space feature runs only the worktree script the list names, so the kept copy holds it
    /// (local ADR 0103 §3).</summary>
    [Fact]
    public async Task The_worktree_script_the_list_names_is_kept_with_the_list()
    {
        var list = List.Replace("\"format\": 2,", "\"format\": 2, \"diskSpace\": { \"worktreeScript\": \"clear-gitworktrees.ps1\" },", StringComparison.Ordinal);
        var github = new FakeGitHub
        {
            ["ai-tools.json"] = list,
            ["scripts/clear-gitworktrees.ps1"] = "Write-Host worktrees"
        };

        await Reader(github).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal("Write-Host worktrees", File.ReadAllText(Path.Combine(Folders.ListCopyFolder, "scripts", "clear-gitworktrees.ps1")));
    }

    [Theory]
    [InlineData("clear-gitworktrees.ps1", true)]
    [InlineData("../clear-gitworktrees.ps1", false)]
    [InlineData(@"C:\scripts\clear-gitworktrees.ps1", false)]
    public void A_worktree_script_outside_the_scripts_folder_is_skipped(string script, bool taken)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse($$"""{ "format": 2, "diskSpace": { "worktreeScript": {{System.Text.Json.JsonSerializer.Serialize(script)}} } }""");

        Assert.Equal(taken, ToolListReader.ScriptsNamedBy(root).Contains(script));
    }

    /// <summary>The list is what the app cannot open without; a guide or script main lacks is left out.</summary>
    [Fact]
    public async Task A_script_github_does_not_hold_leaves_the_read_whole()
    {
        var reading = await Reader(new FakeGitHub { ["ai-tools.json"] = List }).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal(ToolListOrigin.GitHub, reading.Origin);
        Assert.False(File.Exists(Path.Combine(Folders.ListCopyFolder, "scripts", "install-scripted.ps1")));
    }

    [Fact]
    public async Task Offline_the_kept_copy_opens_and_says_when_it_was_read()
    {
        await Reader(new FakeGitHub { ["ai-tools.json"] = List }).ReadAsync(new DevPcsSettings(), Ct);

        var reading = await Reader(new FakeGitHub { Unreachable = true }).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal(ToolListOrigin.OfflineCopy, reading.Origin);
        Assert.False(reading.CanEdit);
        Assert.Equal(Folders.ListCopyPath, reading.CatalogPath);
        Assert.Equal(_time.GetUtcNow(), reading.ReadAt);
        Assert.StartsWith("GitHub could not be reached. Showing the copy read ", reading.Message, StringComparison.Ordinal);
        Assert.EndsWith(", 3 entries.", reading.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offline_with_no_copy_kept_finds_no_list()
    {
        var reading = await Reader(new FakeGitHub { Unreachable = true }).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal(ToolListOrigin.None, reading.Origin);
        Assert.False(reading.Found);
        Assert.Equal("GitHub could not be reached. No copy of the list was kept on this PC yet.", reading.Message);
    }

    [Fact]
    public async Task A_list_in_a_newer_format_is_refused_and_the_copy_kept_as_it_was()
    {
        await Reader(new FakeGitHub { ["ai-tools.json"] = List }).ReadAsync(new DevPcsSettings(), Ct);

        var reading = await Reader(new FakeGitHub { ["ai-tools.json"] = """{ "format": 99 }""" }).ReadAsync(new DevPcsSettings(), Ct);

        Assert.Equal(ToolListOrigin.OfflineCopy, reading.Origin);
        Assert.Equal(List, File.ReadAllText(Folders.ListCopyPath));
    }

    [Fact]
    public async Task A_github_error_is_said_by_its_status()
    {
        var reading = await Reader(new FakeGitHub()).ReadAsync(new DevPcsSettings(), Ct);

        Assert.StartsWith("GitHub answered 404 for the tool list.", reading.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_checkout_is_read_where_it_is_and_can_be_edited()
    {
        var checkout = Checkout();

        var reading = await Reader(new FakeGitHub()).ReadAsync(new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = checkout }, Ct);

        Assert.Equal(ToolListOrigin.Checkout, reading.Origin);
        Assert.True(reading.CanEdit);
        Assert.Equal(Path.Combine(checkout, ".tools", "ai-tools.json"), reading.CatalogPath);
        Assert.Equal("Found: 3 entries in the checkout. You can edit this list.", reading.Message);
        Assert.Equal(List, File.ReadAllText(Folders.ListCopyPath));
        Assert.True(File.Exists(Path.Combine(Folders.ListCopyFolder, "scripts", "install-scripted.ps1")));
    }

    [Fact]
    public async Task A_checkout_that_is_gone_falls_back_to_the_copy_it_left()
    {
        var checkout = Checkout();
        var settings = new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = checkout };
        await Reader(new FakeGitHub()).ReadAsync(settings, Ct);

        Directory.Delete(checkout, recursive: true);
        var reading = await Reader(new FakeGitHub()).ReadAsync(settings, Ct);

        Assert.Equal(ToolListOrigin.OfflineCopy, reading.Origin);
        Assert.False(reading.CanEdit);
        Assert.StartsWith($"There is no folder {checkout}.", reading.Message, StringComparison.Ordinal);
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-checkout-without-a-list-can-be-given-one</remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_checkout_without_a_list(bool withToolsFolder)
    {
        await Reader(new FakeGitHub { ["ai-tools.json"] = List }).ReadAsync(new DevPcsSettings(), Ct);
        var checkout = _temp.Combine("empty checkout");
        Directory.CreateDirectory(withToolsFolder ? Path.Combine(checkout, ".tools") : checkout);

        var reading = await Reader(new FakeGitHub()).ReadAsync(new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = checkout }, Ct);

        Assert.Equal(
            new ToolListReading(
                Path.Combine(checkout, ".tools", "ai-tools.json"),
                ToolListOrigin.None,
                CanEdit: true,
                ReadAt: null,
                Entries: 0,
                $"There is no tool list in {checkout} yet. You can create one there."),
            reading);
        Assert.False(reading.Found);
        Assert.Equal(List, File.ReadAllText(Folders.ListCopyPath));
    }

    [Theory]
    [InlineData("gone", false)]
    [InlineData("gone", true)]
    [InlineData(".", false)]
    public async Task A_checkout_folder_that_does_not_exist(string folder, bool withCopy)
    {
        if (withCopy) await Reader(new FakeGitHub { ["ai-tools.json"] = List }).ReadAsync(new DevPcsSettings(), Ct);
        var path = folder == "." ? folder : _temp.Combine(folder);

        var reading = await Reader(new FakeGitHub()).ReadAsync(new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = path }, Ct);

        Assert.Equal(withCopy ? ToolListOrigin.OfflineCopy : ToolListOrigin.None, reading.Origin);
        Assert.False(reading.CanEdit);
        Assert.StartsWith(folder == "." ? ". is not the full path of a folder." : $"There is no folder {path}.", reading.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_checkout_named_says_so()
    {
        var reading = await Reader(new FakeGitHub()).ReadAsync(new DevPcsSettings { Source = ToolListSource.Checkout }, Ct);

        Assert.Equal("No checkout is named in the settings. No copy of the list was kept on this PC yet.", reading.Message);
    }

    private ToolListReader Reader(FakeGitHub github) => new(Folders, new HttpClient(github), GitHub, _time);

    private string Checkout()
    {
        var checkout = _temp.Combine("checkout");
        var scripts = Path.Combine(checkout, ".tools", "scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(checkout, ".tools", "ai-tools.json"), List);
        File.WriteAllText(Path.Combine(checkout, ".tools", "developer-pc-guide.md"), "# Guide");
        File.WriteAllText(Path.Combine(scripts, "install-scripted.ps1"), "Write-Host scripted");
        return checkout;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>GitHub's raw files under <see cref="GitHub"/>, by path relative to it; anything else is a 404.</summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

        public bool Unreachable { get; init; }

        public List<HttpRequestMessage> Requests { get; } = [];

        public string this[string path]
        {
            set => _files[path] = value;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (Unreachable) throw new HttpRequestException("No route to host.");

            var relative = GitHub.MakeRelativeUri(request.RequestUri!).ToString();

            return Task.FromResult(_files.TryGetValue(relative, out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
