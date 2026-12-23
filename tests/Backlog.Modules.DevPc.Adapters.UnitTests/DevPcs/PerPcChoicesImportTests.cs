using Backlog.Modules.DevPc.Adapters.FileSystem;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.DevPcs;

/// <summary>
/// The one-time import of the per-PC choices an older build kept under <c>.tools</c>, from a folder
/// the person points at (local ADR 0103 §5).
/// </summary>
public sealed class PerPcChoicesImportTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Choices = """{ "format": 2, "applications": [ { "name": "Tool", "enabled": false } ] }""";

    private readonly TemporaryDirectory _temp = new("devpcs-import");

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_per_pc_folder_itself_is_taken_with_its_last_run()
    {
        var pc = PcFolder("checkout", "dev-pc", lastRun: true);

        var result = await Import().ImportAsync(pc, Ct);

        Assert.True(result.Imported, result.Message);
        Assert.Equal($"Imported this PC's choices and its last run from {pc}.", result.Message);
        Assert.Equal(Choices, File.ReadAllText(Folders.PcConfigPath));
        Assert.Equal("{}", File.ReadAllText(Folders.PathsFor(Folders.ListCopyPath).LastRunPath));
    }

    [Fact]
    public async Task A_checkout_holding_several_pcs_takes_the_one_named_after_this_pc()
    {
        PcFolder("checkout", "other-pc");
        var mine = PcFolder("checkout", "dev-pc");

        var result = await Import(machineName: "DEV PC").ImportAsync(_temp.Combine("checkout"), Ct);

        Assert.True(result.Imported, result.Message);
        Assert.Equal($"Imported this PC's choices from {mine}.", result.Message);
    }

    [Fact]
    public async Task A_tools_folder_with_one_pc_takes_that_one()
    {
        PcFolder("checkout", "0f3c2b1a-8d4e-4c6f-9a7b-2e5d1c0b9f84");

        var result = await Import().ImportAsync(_temp.Combine("checkout", ".tools"), Ct);

        Assert.True(result.Imported, result.Message);
    }

    [Fact]
    public async Task Several_pcs_none_named_after_this_one_are_named_back()
    {
        PcFolder("checkout", "pc-a");
        PcFolder("checkout", "pc-b");

        var result = await Import().ImportAsync(_temp.Combine("checkout"), Ct);

        Assert.False(result.Imported);
        Assert.Contains("2 PCs", result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Folders.PcConfigPath));
    }

    [Fact]
    public async Task A_folder_without_choices_imports_nothing()
    {
        Directory.CreateDirectory(_temp.Combine("empty"));

        var result = await Import().ImportAsync(_temp.Combine("empty"), Ct);

        Assert.False(result.Imported);
        Assert.StartsWith("No per-PC choices were found", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_that_does_not_exist_imports_nothing()
    {
        var result = await Import().ImportAsync(_temp.Combine("nowhere"), Ct);

        Assert.Equal(new PerPcChoicesImportResult(false, "That folder does not exist."), result);
    }

    [Fact]
    public async Task Choices_already_here_are_kept_aside_before_the_import()
    {
        Directory.CreateDirectory(Folders.Root);
        File.WriteAllText(Folders.PcConfigPath, """{ "format": 2 }""");

        await Import().ImportAsync(PcFolder("checkout", "dev-pc"), Ct);

        Assert.Equal("""{ "format": 2 }""", File.ReadAllText(Folders.PcConfigPath + ".before-import"));
        Assert.Equal(Choices, File.ReadAllText(Folders.PcConfigPath));
    }

    [Fact]
    public async Task Choices_in_a_newer_format_are_refused()
    {
        var pc = PcFolder("checkout", "dev-pc");
        File.WriteAllText(Path.Combine(pc, "ai-tools.json"), """{ "format": 99 }""");

        var result = await Import().ImportAsync(pc, Ct);

        Assert.False(result.Imported);
        Assert.False(File.Exists(Folders.PcConfigPath));
    }

    private PerPcChoicesImport Import(string machineName = "dev-pc") => new(Folders, machineName);

    private string PcFolder(string checkout, string name, bool lastRun = false)
    {
        var folder = _temp.Combine(checkout, ".tools", name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "ai-tools.json"), Choices);
        if (lastRun) File.WriteAllText(Path.Combine(folder, "last-run.json"), "{}");
        return folder;
    }
}
