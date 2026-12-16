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
        _configurations = new FactoryConfigurations(_store, _time);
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
    public void The_push_never_lists_a_configuration()
    {
        _configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        _configurations.Save(Repository, FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 3", StringComparison.Ordinal), "Jobs");

        Assert.Empty(_replication.ListChangedSince(DateTimeOffset.MinValue));
    }

    [Fact]
    public void A_configuration_from_another_device_is_skipped_and_never_filed()
    {
        var held = _configurations.Open(Repository, "Jobs");

        Assert.False(_replication.Offer(Change(Repository, held.UpdatedAt.AddMinutes(1), FactoryContractResources.DefaultLanes, FactoryContractResources.DefaultLanes)));

        var kept = _configurations.Get(Repository)!;
        Assert.Equal(1, kept.Live.Number);
        Assert.Equal("Jobs", kept.Live.By);
        Assert.Null(new FactoryAutonomyStore(_temp.Path).Read(Repository));
    }

    [Fact]
    public void A_configuration_for_a_repository_this_device_never_saw_is_skipped()
    {
        Assert.False(_replication.Offer(Change(Repository, _time.GetUtcNow(), FactoryContractResources.DefaultLanes)));

        Assert.Null(_configurations.Get(Repository));
    }

    [Fact]
    public void The_store_keeps_records_inside_the_bounds_the_wire_holds_them_to()
    {
        Assert.Equal(FactoryConfigurationRecordLimits.MaxVersions, FactoryConfigurations.MaxVersions);
        Assert.Equal(FactoryConfigurationRecordLimits.ConfigurationLength, FactoryConfigurations.MaxConfigurationLength);
        Assert.Equal(FactoryConfigurationRecordLimits.RepositoryAliasLength, FactoryConfigurations.MaxRepositoryAliasLength);
        Assert.Equal(FactoryConfigurationRecordLimits.ByLength, FactoryConfigurations.MaxByLength);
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
