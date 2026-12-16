using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Sync;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sync;

/// <summary>
/// The Factory's half of the factory configuration exchange after the lanes moved to
/// <c>.devbook/factory.json</c> (local ADR 0081 as amended): a configuration saved here never
/// leaves the device, and one that arrives from another device, or from the service's older
/// documents, is skipped and never filed.
/// </summary>
public sealed class FactoryConfigurationReplicationTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly TemporaryDirectory _temp = new("factory-configuration-replication-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FactoryConfigurationStore _store;
    private readonly FactoryConfigurations _configurations;
    private readonly FactoryConfigurationReplication _replication;

    public FactoryConfigurationReplicationTests()
    {
        _store = new FactoryConfigurationStore(_temp.Path);
        _configurations = new FactoryConfigurations(_store, new UnreadableFactoryConfigurationFiles(), _time);
        _replication = new FactoryConfigurationReplication(new FactoryAutonomyStore(_temp.Path), _time);
    }

    public void Dispose() => _temp.Dispose();

    private static FactoryConfigurationChange Change(string alias, DateTimeOffset at, params string[] configurations) =>
        new(
            FactoryConfigurationIds.For(alias),
            at,
            new FactoryConfigurationPayload(
                alias,
                FactoryConfigurationRecordLimits.ConfigurationKind,
                [.. configurations.Select((c, i) => new FactoryConfigurationVersionPayload(i + 1, c, "Other desk", at))]));

    [Fact]
    public async Task The_push_never_lists_a_configuration()
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        await _configurations.SaveAsync(Repository, FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 3", StringComparison.Ordinal), "Jobs", TestContext.Current.CancellationToken);

        Assert.Empty(_replication.ListChangedSince(DateTimeOffset.MinValue));
    }

    [Fact]
    public void A_configuration_from_another_device_is_skipped_and_never_filed()
    {
        Assert.False(_replication.Offer(Change(Repository, _time.GetUtcNow().AddMinutes(1), FactoryContractResources.DefaultLanes, FactoryContractResources.DefaultLanes)));

        Assert.Null(_store.Read(Repository));
        Assert.Null(_store.ReadStoredLive(Repository));
        Assert.Null(new FactoryAutonomyStore(_temp.Path).Read(Repository));
    }

    [Fact]
    public void The_retired_kind_is_the_one_the_wire_names()
    {
        Assert.Equal(FactoryConfigurationRecordLimits.ConfigurationKind, FactoryConfigurationIds.ConfigurationKind);
    }

    [Fact]
    public void The_id_folds_the_alias_and_differs_per_repository()
    {
        Assert.Equal(FactoryConfigurationIds.For("JSdotNet/Backlog"), FactoryConfigurationIds.For(" jsdotnet/backlog "));
        Assert.NotEqual(FactoryConfigurationIds.For("JSdotNet/Backlog"), FactoryConfigurationIds.For("JSdotNet/devbook"));
        Assert.NotEqual(FactoryConfigurationIds.For("JSdotNet/Backlog"), FactoryConfigurationIds.For("JSdotNet/Backlog", "autonomy"));
    }
}
