namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// Both hosts name the per-PC choices file on the catalog they hand the pane,
/// whether or not the catalog is there yet.
///
/// <para>The pane's Overview footer names that file. Without it on the catalog
/// the only place it appeared was the status sentence, which says it in two
/// different phrasings depending on whether the file exists.</para>
/// </summary>
public sealed class DevToolPcConfigPathTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-pc-config-path-tests");

    private string ToolFolder => _temp.Combine(".tools");

    private string ExpectedPcConfigPath =>
        Path.Combine(ToolFolder, TestMachine.Folder, "ai-tools.json");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_desktop_host_names_the_choices_file_when_there_is_no_catalog_yet()
    {
        var service = new DevToolService(configPath: Path.Combine(ToolFolder, "ai-tools.json")) { Pc = TestMachine.DevPc };

        var catalog = await service.ListAsync(TestContext.Current.CancellationToken);

        Assert.False(catalog.CatalogExists);
        Assert.Equal(ExpectedPcConfigPath, catalog.PcConfigPath, ignoreCase: true);
    }

    [Fact]
    public async Task The_catalog_only_host_names_the_choices_file_when_there_is_no_catalog_yet()
    {
        var catalog = await new CatalogOnlyDevTools(CatalogPath, TestMachine.DevPc).ListAsync(TestContext.Current.CancellationToken);

        Assert.False(catalog.CatalogExists);
        Assert.Equal(ExpectedPcConfigPath, catalog.PcConfigPath, ignoreCase: true);
    }

    [Fact]
    public async Task The_catalog_only_host_names_the_choices_file_beside_the_catalog_it_read()
    {
        Directory.CreateDirectory(ToolFolder);
        await File.WriteAllTextAsync(
            Path.Combine(ToolFolder, "ai-tools.json"),
            """{ "plugins": [], "mcpServers": [] }""",
            TestContext.Current.CancellationToken);

        var catalog = await new CatalogOnlyDevTools(CatalogPath, TestMachine.DevPc).ListAsync(TestContext.Current.CancellationToken);

        Assert.True(catalog.CatalogExists);
        Assert.Equal(ExpectedPcConfigPath, catalog.PcConfigPath, ignoreCase: true);
    }

    /// <summary>Both hosts hand the adapter the catalog under the task store's root; the path
    /// they build is the one the storage-root paths name.</summary>
    [Fact]
    public void The_catalog_path_under_a_root_is_the_one_its_storage_root_paths_name()
    {
        Assert.Equal(CatalogPath, DevToolConfigurationPaths.CatalogPathUnder(_temp.Path));
        Assert.Equal(DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc).CatalogPath, DevToolConfigurationPaths.CatalogPathUnder(_temp.Path));
    }

    /// <summary>The catalog-only composition still knows the catalog it was given, so a member
    /// that reads the path before delegating reads a real one.</summary>
    [Fact]
    public void The_catalog_only_composition_is_keyed_by_the_catalog_it_was_given()
    {
        Assert.Throws<ArgumentException>(() => DevToolService.CatalogOnly(" ", TestMachine.DevPc, ExpectedPcConfigPath));
    }

    private string CatalogPath => Path.Combine(ToolFolder, "ai-tools.json");
}
