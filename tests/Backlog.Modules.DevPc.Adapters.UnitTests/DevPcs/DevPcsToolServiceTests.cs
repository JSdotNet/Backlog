using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.DevPc.Adapters.ToolList;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.DevPcs;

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
