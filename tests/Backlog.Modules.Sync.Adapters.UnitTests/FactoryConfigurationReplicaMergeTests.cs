using Backlog.Modules.Sync.Adapters.FactoryConfigurations;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The rules two desktops have to agree on for a repository's factory record: which of two
/// records in one page is later, and that only the winner of each is offered to the Factory,
/// which decides whether it replaces the copy held (local ADR 0081 §1).
/// </summary>
public class FactoryConfigurationReplicaMergeTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid DeviceA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000000");
    private static readonly Guid DeviceB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000000");

    [Fact]
    public void The_replica_stamp_decides_first_then_the_device_stamp_then_the_device_id()
    {
        var earlier = FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceA, 10);
        var later = FactoryRecords.Record(FactoryRecords.Change(Noon.AddMinutes(-5), versions: 2), DeviceB, 11);
        Assert.True(FactoryConfigurationReplicaMerge.Wins(later, earlier));
        Assert.False(FactoryConfigurationReplicaMerge.Wins(earlier, later));

        var olderDevice = FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceA, 10);
        var newerDevice = FactoryRecords.Record(FactoryRecords.Change(Noon.AddMinutes(1)), DeviceB, 10);
        Assert.True(FactoryConfigurationReplicaMerge.Wins(newerDevice, olderDevice));

        var a = FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceA, 10);
        var b = FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceB, 10);
        Assert.True(FactoryConfigurationReplicaMerge.Wins(b, a));
        Assert.False(FactoryConfigurationReplicaMerge.Wins(a, b));
    }

    [Fact]
    public void A_record_this_device_has_never_seen_is_written()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        var merge = new FactoryConfigurationReplicaMerge(factory);

        var outcome = merge.Apply([FactoryRecords.Record(FactoryRecords.Change(Noon, versions: 3), DeviceB, 1)]);

        Assert.Equal(1, outcome.Applied);
        var written = Assert.Single(factory.Applied);
        Assert.Equal(FactoryRecords.BacklogId, written.Id);
        Assert.Equal(3, written.Configuration.Versions.Count);
    }

    /// <summary>One copy per record per page: the page's later record is the only one the
    /// Factory is offered, so an earlier one in the same page never lands first and is then
    /// replaced.</summary>
    [Fact]
    public void A_page_is_reduced_to_one_copy_per_record_before_anything_is_offered()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        var merge = new FactoryConfigurationReplicaMerge(factory);
        var other = FactoryRecords.Change(Noon, repository: "JSdotNet/Devbook");

        var outcome = merge.Apply(
        [
            FactoryRecords.Record(FactoryRecords.Change(Noon, versions: 1), DeviceA, 5),
            FactoryRecords.Record(FactoryRecords.Change(Noon.AddMinutes(5), versions: 2), DeviceB, 6),
            FactoryRecords.Record(other, DeviceB, 7),
        ]);

        Assert.Equal(2, outcome.Applied);
        Assert.Equal(2, factory.Offered.Count);
        Assert.Equal(2, factory.Find(FactoryRecords.BacklogId)!.Configuration.Versions.Count);
        Assert.NotNull(factory.Find(other.Id));
    }

    [Fact]
    public void This_devices_own_echo_changes_nothing()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon));
        var merge = new FactoryConfigurationReplicaMerge(factory);

        var outcome = merge.Apply([FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceA, 5)]);

        Assert.Equal(0, outcome.Applied);
        Assert.Empty(factory.Applied);
    }

    /// <summary>A record the Factory cannot file is skipped where it decides, never thrown
    /// on, so it cannot stop the rest of the page.</summary>
    [Fact]
    public void A_record_this_device_cannot_file_is_skipped_and_the_rest_applied()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        var merge = new FactoryConfigurationReplicaMerge(factory);

        var outcome = merge.Apply(
        [
            FactoryRecords.Record(FactoryRecords.Change(Noon, repository: "JSdotNet/Devbook", kind: "autonomy"), DeviceB, 1),
            FactoryRecords.Record(FactoryRecords.Change(Noon), DeviceB, 2),
        ]);

        Assert.Equal(1, outcome.Applied);
        Assert.Equal(FactoryRecords.BacklogId, Assert.Single(factory.Applied).Id);
    }
}
