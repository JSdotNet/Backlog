using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.UnitTests;

/// <summary>
/// A push may never move a repository's factory record backwards, and an echo is not news
/// (local ADR 0094 §22): one desktop changes its autonomy record, the other wakes up holding the
/// copy it pulled the day before and pushes that. The replica keeps the later record, whole,
/// whichever arrives last. A record of the retired configuration kind is never handed out.
/// </summary>
public class InMemoryFactoryConfigurationReplicaTests
{
    private static readonly OwnerId Mine = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly OwnerScope Desktop = new(Mine, new DeviceId(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001")));
    private static readonly OwnerScope Laptop = new(Mine, new DeviceId(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002")));
    private static readonly DateTimeOffset First = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Second = new(2026, 12, 4, 11, 30, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_older_record_pushed_after_a_later_one_does_not_replace_it()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var id = Guid.CreateVersion7();

        await replica.Upsert(Desktop, [Record(id, First, level: "assisted")], Cancellation);
        await replica.Upsert(Desktop, [Record(id, Second, level: "dark")], Cancellation);

        var accepted = await replica.Upsert(Laptop, [Record(id, First, level: "assisted")], Cancellation);

        Assert.Equal(0, accepted);
        var stored = await Stored(replica, id);
        Assert.Equal(Text("dark"), Assert.Single(stored.Change.Configuration.Versions).Configuration);
        Assert.Equal(Desktop.DeviceId.Value, stored.DeviceId);
    }

    [Fact]
    public async Task A_tie_is_refused_and_does_not_move_in_the_feed()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var id = Guid.CreateVersion7();

        await replica.Upsert(Desktop, [Record(id, Second, level: "assisted")], Cancellation);
        var caughtUp = (await replica.ReadChanges(Mine, cursor: null, maxItems: 10, Cancellation)).Cursor;

        // Two devices that saved in one tick: nothing can order them, so the first stands.
        var accepted = await replica.Upsert(Laptop, [Record(id, Second, level: "manual", by: "DEV-LAPTOP")], Cancellation);

        Assert.Equal(0, accepted);
        Assert.Empty((await replica.ReadChanges(Mine, caughtUp, maxItems: 10, Cancellation)).Changes);
        Assert.Equal("DEV-TOWER", Assert.Single((await Stored(replica, id)).Change.Configuration.Versions).By);
    }

    [Fact]
    public async Task A_later_record_replaces_the_stored_one_whole_and_is_counted()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var id = Guid.CreateVersion7();

        await replica.Upsert(Desktop, [Record(id, First, level: "dark")], Cancellation);
        var accepted = await replica.Upsert(Laptop, [Record(id, Second, level: "manual", by: "DEV-LAPTOP")], Cancellation);

        Assert.Equal(1, accepted);
        var stored = await Stored(replica, id);
        var version = Assert.Single(stored.Change.Configuration.Versions);
        Assert.Equal("DEV-LAPTOP", version.By);
        Assert.Equal(Laptop.DeviceId.Value, stored.DeviceId);
    }

    [Fact]
    public async Task A_batch_counts_only_what_it_wrote()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var stale = Guid.CreateVersion7();
        var fresh = Guid.CreateVersion7();

        await replica.Upsert(Desktop, [Record(stale, Second)], Cancellation);

        var accepted = await replica.Upsert(Laptop, [Record(stale, First), Record(fresh, First)], Cancellation);

        Assert.Equal(1, accepted);
    }

    [Fact]
    public async Task Another_owners_feed_holds_none_of_it()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var somebodyElse = new OwnerId(Guid.Parse("99999999-9999-9999-9999-999999999999"));

        await replica.Upsert(Desktop, [Record(Guid.CreateVersion7(), Second)], Cancellation);

        Assert.Empty((await replica.ReadChanges(somebodyElse, cursor: null, maxItems: 10, Cancellation)).Changes);
    }

    [Fact]
    public async Task The_feed_pages_and_says_when_it_is_drained()
    {
        var replica = new InMemoryFactoryConfigurationReplica();

        await replica.Upsert(Desktop, [Record(Guid.CreateVersion7(), First), Record(Guid.CreateVersion7(), First), Record(Guid.CreateVersion7(), First)], Cancellation);

        var first = await replica.ReadChanges(Mine, cursor: null, maxItems: 2, Cancellation);
        var rest = await replica.ReadChanges(Mine, first.Cursor, maxItems: 2, Cancellation);

        Assert.Equal(2, first.Changes.Count);
        Assert.True(first.HasMore);
        Assert.Single(rest.Changes);
        Assert.False(rest.HasMore);
    }

    [Theory]
    [InlineData(1, true)]   // later
    [InlineData(0, false)]  // the same stamp: the same version, or a race nobody can order
    [InlineData(-1, false)] // older
    public void Precedence_is_the_stamp_alone(int minutesApart, bool expected)
    {
        var id = Guid.CreateVersion7();

        Assert.Equal(
            expected,
            FactoryConfigurationChangePrecedence.Supersedes(Record(id, Second.AddMinutes(minutesApart), level: "manual"), Record(id, Second, level: "dark")));
    }

    /// <summary>A repository's lanes no longer replicate: a configuration document written
    /// before they moved to <c>.devbook/factory.json</c> stays, but no read hands it out, and
    /// the autonomy record beside it still travels.</summary>
    [Fact]
    public async Task A_configuration_record_is_never_handed_out_and_the_autonomy_record_still_is()
    {
        var replica = new InMemoryFactoryConfigurationReplica();
        var autonomy = Guid.CreateVersion7();

        await replica.Upsert(Desktop, [Configuration(Guid.CreateVersion7(), First), Record(autonomy, Second)], Cancellation);

        var page = await replica.ReadChanges(Mine, cursor: null, maxItems: 10, Cancellation);

        var record = Assert.Single(page.Changes);
        Assert.Equal(autonomy, record.Change.Id);
        Assert.Equal(FactoryRecordKinds.Autonomy, record.Change.Configuration.Kind);
        Assert.False(page.HasMore);
    }

    private static async Task<FactoryConfigurationChangeRecord> Stored(InMemoryFactoryConfigurationReplica replica, Guid id)
    {
        var page = await replica.ReadChanges(Mine, cursor: null, maxItems: 100, Cancellation);

        return Assert.Single(page.Changes, record => record.Change.Id == id);
    }

    private static string Text(string level) => $$"""{"level":"{{level}}"}""";

    private static FactoryConfigurationChange Record(Guid id, DateTimeOffset updatedAt, string level = "assisted", string by = "DEV-TOWER") =>
        new(id, updatedAt, new FactoryConfigurationPayload(
            "JSdotNet/Backlog",
            FactoryRecordKinds.Autonomy,
            [new FactoryConfigurationVersionPayload(1, Text(level), by, updatedAt)]));

    private static FactoryConfigurationChange Configuration(Guid id, DateTimeOffset updatedAt) =>
        new(id, updatedAt, new FactoryConfigurationPayload(
            "JSdotNet/Backlog",
            FactoryRecordKinds.Configuration,
            [new FactoryConfigurationVersionPayload(1, """{"lanes":[{"name":"v1"}]}""", "DEV-TOWER", updatedAt)]));
}
