using Backlog.Modules.Factory.Adapters.Sessions;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sessions;

/// <summary>
/// A ship request lands in the session queue only for a run a session request started
/// (local ADR 0038 §1 as amended by ADR 0079 §6): the entry's request, Started or Linked, in
/// the same repository, whose clone folder the ship session starts in.
/// </summary>
public sealed class SessionShipQueueTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid EntryId = Guid.Parse("e500411f-1974-4b38-9490-5746c419d26d");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly InMemorySessionRequestStore _store;

    public SessionShipQueueTests() => _store = new InMemorySessionRequestStore(_clock);

    private static ShipRequest Ship(string block = "fix-pr-checks") => new("jsdotnet/backlog", EntryId, block, 2280, "0a1b2c3d4e5f");

    private SessionRequest Held(SessionRequestState state, Guid? entryId = null, string repository = "JSdotNet/Backlog") =>
        _store.Add(SessionRequests.ForEntry(entryId ?? EntryId, repository, @"D:\Repos\Backlog", Noon.AddHours(-1)) with { State = state });

    [Theory]
    [InlineData(SessionRequestState.Started)]
    [InlineData(SessionRequestState.Linked)]
    public async Task A_run_a_session_request_started_queues_the_ship_request_in_its_clone_folder(SessionRequestState state)
    {
        Held(state);

        Assert.Null(await new SessionShipQueue(_store, _clock).QueueAsync(Ship(), Ct));

        var ship = Assert.Single(await _store.ListAsync(SessionRequestState.Requested, Ct));
        Assert.Equal(SessionRequestKind.Ship, ship.Kind);
        Assert.Equal(EntryId, ship.EntryId);
        Assert.Equal("JSdotNet/Backlog", ship.Repository);
        Assert.Equal(@"D:\Repos\Backlog", ship.CloneFolder);
        Assert.Equal(new ShipRequestTarget("fix-pr-checks", 2280, "0a1b2c3d4e5f"), ship.Ship);
    }

    [Fact]
    public async Task A_run_no_session_request_started_queues_nothing_and_says_why()
    {
        Held(SessionRequestState.Cancelled);
        Held(SessionRequestState.Started, entryId: Guid.NewGuid());
        Held(SessionRequestState.Started, repository: "JSdotNet/Other");

        var refusal = await new SessionShipQueue(_store, _clock).QueueAsync(Ship(), Ct);

        Assert.Contains("jsdotnet/backlog#2280", refusal, StringComparison.Ordinal);
        Assert.Empty(await _store.ListAsync(SessionRequestState.Requested, Ct));
    }

    [Fact]
    public async Task An_unknown_block_or_a_host_without_a_queue_is_a_refusal()
    {
        Held(SessionRequestState.Started);

        Assert.NotNull(await new SessionShipQueue(_store, _clock).QueueAsync(Ship("merge-it"), Ct));
        Assert.NotNull(await new SessionShipQueue(null, _clock).QueueAsync(Ship(), Ct));
        Assert.Empty(await _store.ListAsync(SessionRequestState.Requested, Ct));
    }
}
