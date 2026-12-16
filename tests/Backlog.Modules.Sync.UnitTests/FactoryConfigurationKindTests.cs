using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.PullFactoryConfigurations;
using Backlog.Modules.Sync.Features.PushFactoryConfigurations;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;

namespace Backlog.Modules.Sync.UnitTests;

/// <summary>
/// A repository's lanes moved to its own <c>.devbook/factory.json</c> (local ADR 0081 as
/// amended), so the factory exchange carries the autonomy record alone: a push refuses a record
/// of the retired configuration kind without counting it and still writes the rest of its batch,
/// and a pull leaves one out whatever the replica holds.
/// </summary>
public class FactoryConfigurationKindTests
{
    private static readonly OwnerId Mine = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly OwnerScope Desktop = new(Mine, new DeviceId(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001")));
    private static readonly DateTimeOffset At = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_push_refuses_a_configuration_uncounted_and_writes_the_autonomy_record_beside_it()
    {
        var replica = new RecordingReplica();
        var autonomy = Change(FactoryRecordKinds.Autonomy);

        var result = await new PushFactoryConfigurationsCommandHandler(replica).Handle(
            new PushFactoryConfigurationsCommand(Desktop, [Change(FactoryRecordKinds.Configuration), autonomy]), Cancellation);

        var response = Assert.IsType<Ok<PushFactoryConfigurationsResponse>>(result.Value).Value;
        Assert.Equal(1, response.Accepted);
        Assert.Equal([autonomy], replica.Written);
    }

    [Fact]
    public async Task A_push_of_configurations_alone_writes_nothing()
    {
        var replica = new RecordingReplica();

        var result = await new PushFactoryConfigurationsCommandHandler(replica).Handle(
            new PushFactoryConfigurationsCommand(Desktop, [Change(FactoryRecordKinds.Configuration)]), Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<PushFactoryConfigurationsResponse>>(result.Value).Value.Accepted);
        Assert.Empty(replica.Written);
        Assert.Equal(0, replica.Upserts);
    }

    [Fact]
    public async Task A_pull_leaves_a_stored_configuration_out_and_hands_the_autonomy_record_on()
    {
        var autonomy = Change(FactoryRecordKinds.Autonomy);
        var replica = new RecordingReplica
        {
            Stored =
            [
                new FactoryConfigurationChangeRecord(Change(FactoryRecordKinds.Configuration), Desktop.DeviceId.Value, 1),
                new FactoryConfigurationChangeRecord(autonomy, Desktop.DeviceId.Value, 2),
            ],
        };

        var result = await new PullFactoryConfigurationsQueryHandler(replica, new PlainCursors()).Handle(
            new PullFactoryConfigurationsQuery(Desktop, Since: null, MaxItems: 10), Cancellation);

        var page = Assert.IsType<Ok<PullFactoryConfigurationsResponse>>(result.Value).Value;
        Assert.Equal(autonomy, Assert.Single(page.Configurations).Change);
        Assert.Equal("2", page.Since);
    }

    private static FactoryConfigurationChange Change(string kind) =>
        new(Guid.CreateVersion7(), At, new FactoryConfigurationPayload(
            "JSdotNet/Backlog",
            kind,
            [new FactoryConfigurationVersionPayload(1, """{"level":"assisted"}""", "DEV-TOWER", At)]));

    private sealed class RecordingReplica : IFactoryConfigurationReplica
    {
        public List<FactoryConfigurationChange> Written { get; } = [];

        public int Upserts { get; private set; }

        public IReadOnlyList<FactoryConfigurationChangeRecord> Stored { get; init; } = [];

        public Task<int> Upsert(OwnerScope scope, IReadOnlyList<FactoryConfigurationChange> changes, CancellationToken cancellationToken = default)
        {
            Upserts++;
            Written.AddRange(changes);
            return Task.FromResult(changes.Count);
        }

        public Task<FactoryConfigurationReplicaPage> ReadChanges(
            OwnerId owner,
            FactoryConfigurationReplicaCursor? cursor,
            int maxItems,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new FactoryConfigurationReplicaPage(
                Stored,
                new FactoryConfigurationReplicaCursor(owner, Stored.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                HasMore: false));
    }

    /// <summary>A cursor that is its continuation, unsigned: these tests start from the
    /// beginning and never hand one back.</summary>
    private sealed class PlainCursors : ISyncCursorCodec
    {
        public string Mint(OwnerId owner, string continuation) => continuation;

        public Result<SyncCursor> Verify(string cursor, OwnerId caller) =>
            throw new InvalidOperationException("These tests never resume from a cursor.");
    }
}
