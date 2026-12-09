using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Sync;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sync;

/// <summary>
/// The Factory's half of the factory configuration exchange (local ADR 0081 §1): valid versions
/// leave the device and a draft never does; a record from another device is taken when it is
/// later and can be filed — under the id its alias and kind give, with a live version this
/// device's checker passes.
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
        _replication = new FactoryConfigurationReplication(_store, new FactoryAutonomyStore(_temp.Path));
    }

    public void Dispose() => _temp.Dispose();

    private static string Invalid()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["start"] = new JsonArray("scope");
        return configuration.ToJsonString();
    }

    private static FactoryConfigurationChange Change(string alias, DateTimeOffset at, params string[] configurations) =>
        new(
            FactoryConfigurationIds.For(alias),
            at,
            new FactoryConfigurationPayload(
                alias,
                FactoryConfigurationRecordLimits.ConfigurationKind,
                [.. configurations.Select((c, i) => new FactoryConfigurationVersionPayload(i + 1, c, "Other desk", at))]));

    [Fact]
    public void The_push_carries_the_valid_versions_and_never_the_draft()
    {
        _configurations.Open(Repository, "Jobs");
        _configurations.Save(Repository, Invalid(), "Jobs");

        var change = Assert.Single(_replication.ListChangedSince(DateTimeOffset.MinValue));

        Assert.Equal(FactoryConfigurationIds.For(Repository), change.Id);
        Assert.Equal(FactoryConfigurationRecordLimits.ConfigurationKind, change.Configuration.Kind);
        var version = Assert.Single(change.Configuration.Versions);
        Assert.Equal(FactoryContractResources.DefaultLanes, version.Configuration);
        Assert.Equal("Jobs", version.By);
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(change));
        Assert.DoesNotContain(Invalid(), change.Configuration.Versions.Select(v => v.Configuration));
    }

    [Fact]
    public void A_change_maps_back_to_the_record_it_came_from()
    {
        _configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        _configurations.Save(Repository, FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 3", StringComparison.Ordinal), "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        _configurations.Revert(Repository, 1, "Pat");
        var record = _configurations.Get(Repository)!;

        var back = FactoryConfigurationReplicaDocuments.ToRecord(FactoryConfigurationReplicaDocuments.ToChange(record));

        Assert.NotNull(back);
        Assert.Equal(record.Versions, back.Versions);
        Assert.Equal(1, back.Live.RevertedFrom);
        Assert.Equal(record.UpdatedAt, back.UpdatedAt);
        Assert.Null(back.Draft);
    }

    [Fact]
    public void A_later_record_from_another_device_is_taken()
    {
        var held = _configurations.Open(Repository, "Jobs");

        Assert.True(_replication.Offer(Change(Repository, held.UpdatedAt.AddMinutes(1), FactoryContractResources.DefaultLanes, FactoryContractResources.DefaultLanes)));

        Assert.Equal(2, _configurations.Get(Repository)!.Live.Number);
        Assert.Equal("Other desk", _configurations.Get(Repository)!.Live.By);
    }

    [Fact]
    public void A_record_this_device_cannot_file_is_skipped()
    {
        var at = _time.GetUtcNow();

        // Filed under another repository's id.
        Assert.False(_replication.Offer(Change(Repository, at, FactoryContractResources.DefaultLanes) with { Id = FactoryConfigurationIds.For("JSdotNet/Other") }));
        // A live version the contract refuses: a draft never replicates.
        Assert.False(_replication.Offer(Change(Repository, at, Invalid())));
        // A change the wire's own rule refuses.
        Assert.False(_replication.Offer(Change(Repository, at)));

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
