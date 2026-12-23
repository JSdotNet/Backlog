using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per Dev PC Management invariant a rule enforces
/// (<c>.devbook/domain/dev-pc-management/domain.invariants.md</c>, local ADR 0079): each runs
/// with its rule on and again knocked out, and passes only when the knockout turns it red. The
/// per-PC folder has no aggregate class, so the rule sits on the type its <c>Enforced at:</c>
/// line names: <see cref="DevToolConfiguration"/>.
/// </summary>
public sealed class DevPcRuleProofs : IDisposable
{
    private const string TowerKey = "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71";

    private static readonly PcFolder Tower = new(TowerKey, "DEV-TOWER");

    private readonly TemporaryDirectory _temp = new("backlog-dev-pc-rules");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [ProofFact("dev-pc-management.machine-registry.per-pc-choices-follow-the-machine")]
    public async Task The_choices_kept_under_the_machines_name_are_read_under_its_id()
    {
        var toolFolder = Path.Combine(_temp.Path, DevToolConfigurationPaths.ToolFolderName);
        var named = Path.Combine(toolFolder, "dev-tower");
        Directory.CreateDirectory(named);
        await File.WriteAllTextAsync(Path.Combine(named, DevToolConfigurationPaths.CatalogFileName), """{"plugins":[]}""", Ct);

        var paths = DevToolConfiguration.AdoptLegacyPcFolder(DevToolConfigurationPaths.FromStorageRoot(_temp.Path, Tower));

        Assert.Equal(Path.Combine(toolFolder, TowerKey, DevToolConfigurationPaths.CatalogFileName), paths.PcConfigPath);
        Assert.True(File.Exists(paths.PcConfigPath));
        Assert.Equal("""{"plugins":[]}""", await File.ReadAllTextAsync(paths.PcConfigPath, Ct));
    }
}
