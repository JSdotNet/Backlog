using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per Dev PC Management invariant a rule enforces
/// (<c>.devbook/domain/dev-pc-management/domain.invariants.md</c>, local ADR 0079): each runs
/// with its rule on and again knocked out, and passes only when the knockout turns it red. The
/// Machine Registry has no aggregate class, so each rule sits on the type its
/// <c>Enforced at:</c> line names: <see cref="SessionMachineRegistry"/> and
/// <see cref="DevToolConfiguration"/>.
/// </summary>
public sealed class DevPcRuleProofs : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid ThisDevice = new("6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71");

    private const string Laptop = "0f4c2a9e-0000-4000-8000-000000000001";

    private static readonly Machine Tower = Machine.FromDevice(new DeviceIdentity(ThisDevice, "DEV-TOWER"));

    private readonly TemporaryDirectory _temp = new("backlog-dev-pc-rules");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [ProofFact("dev-pc-management.machine-registry.machine-is-known-by-its-device-identity")]
    public async Task A_machine_that_sent_two_records_and_this_device_echoed_back_are_one_row_each()
    {
        var registry = new SessionMachineRegistry(
            new StubDeviceIdentity(new DeviceIdentity(ThisDevice, "DEV-TOWER")),
            new StubSessionSource(
                Session(Laptop, "DEV-LAPTOP"),
                Session(Laptop, "DEV-LAPTOP-RENAMED"),
                Session(ThisDevice.ToString(), "DEV-TOWER-RENAMED")));

        var machines = await registry.GetMachinesAsync(Noon.AddDays(-84), Ct);

        Assert.Equal([ThisDevice.ToString(), Laptop], machines.Select(machine => machine.Id.ToString()));
    }

    [ProofFact("dev-pc-management.machine-registry.per-pc-choices-follow-the-machine")]
    public async Task The_choices_kept_under_the_machines_name_are_read_under_its_id()
    {
        var toolFolder = Path.Combine(_temp.Path, DevToolConfigurationPaths.ToolFolderName);
        var named = Path.Combine(toolFolder, "dev-tower");
        Directory.CreateDirectory(named);
        await File.WriteAllTextAsync(Path.Combine(named, DevToolConfigurationPaths.CatalogFileName), """{"plugins":[]}""", Ct);

        var paths = DevToolConfiguration.AdoptLegacyPcFolder(DevToolConfigurationPaths.FromStorageRoot(_temp.Path, Tower));

        Assert.Equal(Path.Combine(toolFolder, Tower.Id.ToString(), DevToolConfigurationPaths.CatalogFileName), paths.PcConfigPath);
        Assert.True(File.Exists(paths.PcConfigPath));
        Assert.Equal("""{"plugins":[]}""", await File.ReadAllTextAsync(paths.PcConfigPath, Ct));
    }

    private static AgentSession Session(string environmentId, string environment) =>
        new(
            Id: Guid.NewGuid().ToString("N"),
            Kind: AgentSessionKind.Claude,
            EnvironmentId: environmentId,
            Environment: environment,
            Title: "session",
            WorkingFolder: @"D:\Repos\Backlog",
            Repository: null,
            Branch: null,
            StartedAt: Noon.AddHours(-2),
            LastActivityAt: Noon.AddHours(-1),
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local);
}
