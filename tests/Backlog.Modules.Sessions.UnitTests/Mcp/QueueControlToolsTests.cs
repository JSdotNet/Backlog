using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Tests;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// <c>set_dispatch_paused</c>, the herdr mods' pause and resume of the session request queue
/// (local ADR 0093 §11): it sets the queue's paused state and answers it read back.
/// </summary>
public sealed class QueueControlToolsTests
{
    private readonly InMemorySessionRequestStore _queue = new(new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Pausing_holds_the_queue_and_resuming_runs_it_again()
    {
        var tools = new QueueControlToolsUnderTest(_queue);

        var paused = await tools.SetDispatchPaused.SetDispatchPausedAsync(true, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(paused.Paused);
        Assert.True(await _queue.IsPausedAsync(TestContext.Current.CancellationToken));

        var resumed = await tools.SetDispatchPaused.SetDispatchPausedAsync(false, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(resumed.Paused);
        Assert.False(await _queue.IsPausedAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_paused_queue_refuses_a_dispatcher_s_claim()
    {
        var request = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UnixEpoch));

        await new QueueControlToolsUnderTest(_queue).SetDispatchPaused.SetDispatchPausedAsync(true, cancellationToken: TestContext.Current.CancellationToken);
        var claim = await _queue.ClaimAsync(request.Id, "manager-1", TestContext.Current.CancellationToken);

        Assert.False(claim.Succeeded);
    }
}
