using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Adapters.FileSystem;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.DevPcs;

/// <summary>
/// The Dev PCs app's settings file: where the list comes from and whether the first start ran,
/// beside the pane's own choices in the same file (local ADR 0103 §5).
/// </summary>
public sealed class DevPcsSettingsStoreTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-settings");

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void No_file_yet_reads_as_github_with_no_first_start()
    {
        var settings = new DevPcsSettingsStore(Folders.SettingsPath).Load();

        Assert.Equal(new DevPcsSettings(), settings);
        Assert.Equal(ToolListSource.GitHub, settings.Source);
    }

    [Fact]
    public void A_saved_source_survives_a_new_instance_on_the_same_file()
    {
        var saved = new DevPcsSettings
        {
            Source = ToolListSource.Checkout,
            CheckoutPath = @"D:\Repos\Backlog",
            FirstStartDone = true,
            ImportOffered = true
        };

        Assert.True(new DevPcsSettingsStore(Folders.SettingsPath).Save(saved));

        Assert.Equal(saved, new DevPcsSettingsStore(Folders.SettingsPath).Load());
        var list = JsonNode.Parse(File.ReadAllText(Folders.SettingsPath))?["list"];
        Assert.Equal("checkout", list?["source"]?.GetValue<string>());
    }

    /// <summary>The pane writes its tab and host filter to the same file; a save of the source keeps them.</summary>
    [Fact]
    public void Saving_keeps_the_panes_choices()
    {
        new ToolsViewPreferences(Folders.SettingsPath).SetTab("plugins");

        new DevPcsSettingsStore(Folders.SettingsPath).Save(new DevPcsSettings { FirstStartDone = true });

        Assert.Equal("plugins", new ToolsViewPreferences(Folders.SettingsPath).Tab);
        Assert.True(new DevPcsSettingsStore(Folders.SettingsPath).Load().FirstStartDone);
    }

    /// <summary>Dev PCs' MCP server has a port of its own (local ADR 0103 §6), written only when one was chosen.</summary>
    [Fact]
    public void The_mcp_port_is_its_own_and_written_only_when_chosen()
    {
        var store = new DevPcsSettingsStore(Folders.SettingsPath);

        store.Save(new DevPcsSettings { FirstStartDone = true });
        var unchosen = JsonNode.Parse(File.ReadAllText(Folders.SettingsPath))?["mcp"]?["port"];

        store.Save(new DevPcsSettings { McpPort = 6123 });

        Assert.Equal(DevPcsSettings.DefaultMcpPort, new DevPcsSettings().McpPort);
        Assert.NotEqual(5757, DevPcsSettings.DefaultMcpPort);
        Assert.Null(unchosen);
        Assert.Equal(6123, new DevPcsSettingsStore(Folders.SettingsPath).Load().McpPort);
    }

    [Fact]
    public void A_file_that_is_not_json_is_left_as_it_is()
    {
        Directory.CreateDirectory(Folders.Root);
        File.WriteAllText(Folders.SettingsPath, "not json {");

        var store = new DevPcsSettingsStore(Folders.SettingsPath);

        Assert.Equal(new DevPcsSettings(), store.Load());
        Assert.False(store.Save(new DevPcsSettings { FirstStartDone = true }));
        Assert.Equal("not json {", File.ReadAllText(Folders.SettingsPath));
    }

    // ---- Disk limits (.devbook/domain/dev-pc-management/features.md#disk-space) -------------------

    [Fact]
    public void A_disk_limit_survives_a_new_instance_on_the_same_file()
    {
        var saved = new DevPcsSettings { DiskLimits = DiskLimits.Defaults.With("D:", 20) };

        Assert.True(new DevPcsSettingsStore(Folders.SettingsPath).Save(saved));

        var limits = new DevPcsSettingsStore(Folders.SettingsPath).Load().DiskLimits;
        Assert.Equal(20, limits.For("D:"));
        Assert.Equal(15, limits.For("C:"));
        Assert.Equal(20, JsonNode.Parse(File.ReadAllText(Folders.SettingsPath))?["disk"]?["limits"]?["D:"]?.GetValue<int>());
    }

    [Fact]
    public void A_file_without_disk_limits_reads_every_drive_at_15()
    {
        Directory.CreateDirectory(Folders.Root);
        File.WriteAllText(Folders.SettingsPath, """{ "list": { "source": "github" }, "firstStartDone": true }""");

        var limits = new DevPcsSettingsStore(Folders.SettingsPath).Load().DiskLimits;

        Assert.Equal(15, limits.For("C:"));
        Assert.Equal(15, limits.For("D:"));
    }

    [Fact]
    public void Saving_a_disk_limit_keeps_the_panes_choices_and_the_list()
    {
        new ToolsViewPreferences(Folders.SettingsPath).SetTab("plugins");
        var store = new DevPcsSettingsStore(Folders.SettingsPath);
        store.Save(new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = @"D:\Repos\Backlog" });

        store.Save(store.Load() with { DiskLimits = DiskLimits.Defaults.With("C:", 10) });

        Assert.Equal("plugins", new ToolsViewPreferences(Folders.SettingsPath).Tab);
        Assert.Equal(@"D:\Repos\Backlog", store.Load().CheckoutPath);
        Assert.Equal(10, store.Load().DiskLimits.For("C:"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(-5)]
    public void A_disk_limit_outside_1_to_99_is_refused_and_nothing_is_written(int percent)
    {
        var store = new DevPcsSettingsStore(Folders.SettingsPath);
        store.Save(new DevPcsSettings { DiskLimits = DiskLimits.Defaults.With("D:", 20) });

        Assert.False(store.Save(new DevPcsSettings { DiskLimits = DiskLimits.Defaults.With("D:", percent) }));

        Assert.Equal(20, store.Load().DiskLimits.For("D:"));
    }

    [Fact]
    public void A_disk_limit_out_of_range_in_the_file_reads_as_15()
    {
        Directory.CreateDirectory(Folders.Root);
        File.WriteAllText(Folders.SettingsPath, """{ "disk": { "limits": { "D:": 150, "C:": 30 } } }""");

        var limits = new DevPcsSettingsStore(Folders.SettingsPath).Load().DiskLimits;

        Assert.Equal(15, limits.For("D:"));
        Assert.Equal(30, limits.For("C:"));
    }

    [Fact]
    public void The_app_folder_is_DevPCs_under_local_app_data_and_a_debug_build_its_own()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.Equal(Path.Combine(local, "DevPCs", "settings.json"), DevPcsFolders.ForCurrentUser(debug: false).SettingsPath);
        Assert.Equal(Path.Combine(local, "DevPCs.Debug"), DevPcsFolders.ForCurrentUser(debug: true).Root);
    }
}
