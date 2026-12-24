using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Rules;

/// <summary>
/// One proving test per Dev PC Management invariant a rule enforces
/// (<c>.devbook/domain/dev-pc-management/domain.invariants.md</c>, local ADR 0079): each runs
/// with its rule on and again knocked out, and passes only when the knockout turns it red. The
/// machine registry has no aggregate class, so each rule sits on the type its <c>Enforced at:</c>
/// line names.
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

    [ProofFact("dev-pc-management.machine-registry.versions-are-compared-within-one-authority")]
    public void Two_columns_from_two_authorities_are_never_an_update()
    {
        var state = new DevToolHostState(DevToolHosts.Claude, Installed: true, "0.7.0", "0.8.0", "Configured plugin")
        {
            InstalledAuthority = DevToolVersionAuthority.ClaudeMarketplace,
            AvailableAuthority = DevToolVersionAuthority.CopilotSource
        };

        Assert.False(state.ReportsUpdate);
    }

    [ProofFact("dev-pc-management.machine-registry.only-a-newer-dotted-version-is-an-update")]
    public void An_installed_version_ahead_of_the_available_one_is_not_an_update() =>
        Assert.False(DevToolInfo.VersionDiffers("1.34493.1.0", "1.30096.1"));

    [ProofFact("dev-pc-management.machine-registry.a-version-without-an-order-updates-on-any-difference")]
    public void Two_different_commits_differ_in_either_direction()
    {
        Assert.True(DevToolInfo.VersionDiffers("9921470", "1234560"));
        Assert.True(DevToolInfo.VersionDiffers("1234560", "9921470"));
    }

    [ProofFact("dev-pc-management.machine-registry.an-extensions-available-version-is-never-a-pre-release")]
    public void A_pre_release_is_not_the_available_version()
    {
        var versions = DevToolOutput.ParseMarketplaceExtensionVersions("""
            {
              "results": [
                {
                  "extensions": [
                    {
                      "publisher": { "publisherName": "ms-vscode" },
                      "extensionName": "PowerShell",
                      "versions": [
                        {
                          "version": "2026.1.2",
                          "properties": [ { "key": "Microsoft.VisualStudio.Code.PreRelease", "value": "true" } ]
                        },
                        { "version": "2025.4.0" }
                      ]
                    }
                  ]
                }
              ]
            }
            """);

        Assert.Equal("2025.4.0", versions["ms-vscode.PowerShell"]);
    }

    [ProofFact("dev-pc-management.machine-registry.update-all-takes-only-missing-marketplaces-and-installable-applications")]
    public void Update_all_leaves_out_a_missing_plugin_and_an_application_that_cannot_be_installed()
    {
        Assert.False(DevToolRunQueueItem.InUpdateAll(Missing(DevToolKind.Plugin)));
        Assert.False(DevToolRunQueueItem.InUpdateAll(Missing(DevToolKind.Application) with { Installable = false }));
    }

    private static DevToolInfo Missing(DevToolKind kind) => new(
        "missing",
        kind,
        "missing",
        Source: null,
        ConfiguredEnabled: true,
        Installed: false,
        DevToolOutput.NotInstalled,
        "1.1.0",
        "Not installed");
}
