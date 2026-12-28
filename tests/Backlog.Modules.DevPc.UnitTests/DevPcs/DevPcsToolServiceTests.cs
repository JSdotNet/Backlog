using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.UnitTests.DevPcs;

/// <summary>
/// The tools service over the list the settings name: only a list read from a checkout can be
/// edited (local ADR 0103 §4), and no list found leaves the pane with the reason.
/// </summary>
public sealed class DevPcsToolServiceTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string List = """{ "format": 2, "applications": [ { "name": "Tool", "winget": "Vendor.Tool" } ] }""";

    private readonly TemporaryDirectory _temp = new("devpcs-service");

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_list_read_from_github_cannot_be_edited()
    {
        using var service = Service(ToolListOrigin.GitHub, canEdit: false);
        await service.ReloadAsync(Ct);

        var catalog = await service.ListAsync(Ct);
        var add = await service.AddAsync(new DevToolDraft(DevToolKind.Application, "Vendor.Other"), Ct);
        var remove = await service.RemoveAsync("Tool", Ct);

        Assert.False(catalog.CanEditCatalog);
        Assert.Equal(new DevToolActionResult(false, DevPcsToolService.ReadOnlyMessage), add);
        Assert.False(remove.Succeeded);
        Assert.Equal(List, File.ReadAllText(ListPath));
    }

    /// <summary>A checkout that could not be read opens its kept copy, which says why it is read-only.</summary>
    [Fact]
    public async Task The_kept_copy_cannot_be_edited_and_says_so()
    {
        using var service = Service(ToolListOrigin.OfflineCopy, canEdit: false);
        await service.ReloadAsync(Ct);

        var add = await service.AddAsync(new DevToolDraft(DevToolKind.Application, "Vendor.Other"), Ct);

        Assert.Equal(new DevToolActionResult(false, DevPcsToolService.CopyMessage), add);
    }

    [Fact]
    public async Task A_list_read_from_a_checkout_can_be_edited()
    {
        using var service = Service(ToolListOrigin.Checkout, canEdit: true);
        await service.ReloadAsync(Ct);

        var catalog = await service.ListAsync(Ct);

        Assert.True(catalog.CanEditCatalog);
        Assert.True(catalog.CatalogExists);
    }

    [Fact]
    public async Task No_list_found_lists_nothing_and_says_why()
    {
        var reading = new ToolListReading(null, ToolListOrigin.None, false, null, 0, "GitHub could not be reached. No copy of the list was kept on this PC yet.");
        using var service = new DevPcsToolService(new DevPcsSettingsStore(Folders.SettingsPath), new FixedReader(reading), _ => throw new InvalidOperationException("No list to open."));

        var catalog = await service.ListAsync(Ct);

        Assert.False(catalog.CatalogExists);
        Assert.Equal(reading.Message, catalog.Message);
    }

    [Fact]
    public async Task A_reload_says_so_and_keeps_the_reading()
    {
        using var service = Service(ToolListOrigin.GitHub, canEdit: false);
        var reloaded = 0;
        service.Reloaded += () => reloaded++;

        var reading = await service.ReloadAsync(Ct);

        Assert.Equal(1, reloaded);
        Assert.Same(reading, service.Current);
    }

    /// <summary>Following the list changes this PC's choices alone, so it runs nothing and is no change
    /// the AI tools script has to be protected from.</summary>
    [Fact]
    public async Task A_plugin_the_script_manages_follows_the_list_without_a_command_running()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListPath)!);
        Directory.CreateDirectory(Folders.Root);
        File.WriteAllText(ListPath, """
            {
              "format": 2,
              "plugins": [ { "name": "qa", "enabled": true } ],
              "applications": [ { "id": "ai-tools", "name": "AI tools", "provider": "command", "script": "install-or-update-my-ai-tools.ps1", "enabled": true } ]
            }
            """);
        File.WriteAllText(Folders.PcConfigPath, """{ "plugins": [ { "name": "qa", "enabled": false } ] }""");
        var runner = new NoProcessRunner();
        using var service = new DevPcsToolService(
            new DevPcsSettingsStore(Folders.SettingsPath),
            new FixedReader(new ToolListReading(ListPath, ToolListOrigin.GitHub, false, DateTimeOffset.UnixEpoch, 2, "Found.")),
            path => new DevToolService(path, runner, DevToolService.DefaultConcurrency)
            {
                Pc = TestMachine.DevPc,
                PcConfigPath = Folders.PcConfigPath
            });

        var followed = await service.FollowListAsync("plugin:qa", Ct);

        Assert.True(followed.Succeeded, followed.Message);
        Assert.Empty(runner.Ran);
        Assert.Empty(await DevToolConfiguration.ReadEnabledOverridesAsync(Folders.PathsFor(ListPath), Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_list_created_in_a_checkout_without_one_opens_for_editing(bool fromThisPc)
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        var service = checkout.Tools;
        var before = await service.ListAsync(Ct);

        var created = fromThisPc ? await service.CreateCatalogFromMachineAsync(Ct) : await service.CreateCatalogAsync(Ct);

        Assert.False(before.CatalogExists);
        Assert.True(before.CanEditCatalog);
        Assert.Equal($"There is no tool list in {checkout.Folder} yet. You can create one there.", before.Message);
        Assert.True(created.Succeeded, created.Message);
        Assert.Equal((ToolListOrigin.Checkout, true, checkout.ListPath), (service.Current!.Origin, service.Current.CanEdit, service.Current.CatalogPath));
        Assert.True((await service.ListAsync(Ct)).CatalogExists);
        Assert.True((await service.AddAsync(new DevToolDraft(DevToolKind.Application, "Vendor.Other"), Ct)).Succeeded);
    }

    [Fact]
    public async Task A_list_imported_into_a_checkout_without_one_opens_for_editing()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        var service = checkout.Tools;

        var imported = await service.ImportAsync("""{ "format": 2, "applications": [ { "id": "Vendor.Tool", "provider": "winget" } ] }""", Ct);

        Assert.True(imported.Succeeded, imported.Message);
        Assert.Equal((ToolListOrigin.Checkout, 1), (service.Current!.Origin, service.Current.Entries));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_catalog_appears_meanwhile(bool fromThisPc)
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        var service = checkout.Tools;
        await service.ReloadAsync(Ct);
        checkout.WriteList(List);

        var created = fromThisPc ? await service.CreateCatalogFromMachineAsync(Ct) : await service.CreateCatalogAsync(Ct);

        Assert.False(created.Succeeded);
        Assert.Contains("already exists", created.Message, StringComparison.Ordinal);
        Assert.Equal(List, File.ReadAllText(checkout.ListPath));
        Assert.Equal(ToolListOrigin.Checkout, service.Current!.Origin);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_list_in_a_folder_that_cannot_be_written_fails_with_the_reason(bool fromThisPc)
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        var service = checkout.Tools;
        checkout.BlockWriting();

        var created = fromThisPc ? await service.CreateCatalogFromMachineAsync(Ct) : await service.CreateCatalogAsync(Ct);

        Assert.False(created.Succeeded);
        Assert.Contains(".tools", created.Message, StringComparison.Ordinal);
        Assert.False(service.Current!.Found);
        Assert.False(File.Exists(checkout.ListPath));
    }

    [Fact]
    public async Task Without_a_list_or_a_checkout_an_edit_says_why_there_is_no_list()
    {
        var reading = new ToolListReading(null, ToolListOrigin.None, false, null, 0, "GitHub could not be reached. No copy of the list was kept on this PC yet.");
        using var service = new DevPcsToolService(new DevPcsSettingsStore(Folders.SettingsPath), new FixedReader(reading), _ => throw new InvalidOperationException("No list to open."));

        var created = await service.CreateCatalogAsync(Ct);

        Assert.Equal(new DevToolActionResult(false, reading.Message), created);
    }

    private string ListPath => _temp.Combine("list", "ai-tools.json");

    private DevPcsToolService Service(ToolListOrigin origin, bool canEdit)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListPath)!);
        File.WriteAllText(ListPath, List);

        var reading = new ToolListReading(ListPath, origin, canEdit, DateTimeOffset.UnixEpoch, 1, "Found.");

        return new DevPcsToolService(
            new DevPcsSettingsStore(Folders.SettingsPath),
            new FixedReader(reading),
            path => DevToolService.CatalogOnly(path, TestMachine.DevPc, Folders.PcConfigPath));
    }

    private sealed class FixedReader(ToolListReading reading) : IToolListReader
    {
        public Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default) => Task.FromResult(reading);
    }
}
