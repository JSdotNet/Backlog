using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans;
using System.Reflection;

using Backlog.Modules.Work.UnitTests.Plans.Storage;

using Backlog.Modules.Work.UnitTests.Storage;

using Backlog.Modules.Work.UnitTests.Tasks.Storage;
using Backlog.Modules.Work.Services;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Sessions.Adapters.Sqlite;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.FileSystem;

/// <summary>
/// The plan filter chip's queue port, answered through the roadmap's plan session queue
/// (local ADR 0094 §2): a plan request read from the filter bar carries what the
/// roadmap's own read does, when it was requested included.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class RoadmapPlanTagSessionRequestsTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-plan-tag-session-requests");

    private string _root => _temp.Combine("data");
    private readonly FakeTimeProvider _clock = new(Noon);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    [Fact]
    public async Task A_plan_request_read_from_the_filter_bar_carries_when_it_was_requested()
    {
        var queue = new SessionRequestActions(new SqliteSessionRequestStore(_root, _clock), clock: _clock);
        IPlanTagSessionRequests port = new RoadmapPlanTagSessionRequests(Unused<IQueryHandler<GetPlan.Query, RoadmapPlanDto>>(), Unused<IPlanChangeNotice>(), queue);

        var requested = await port.RequestAsync("session-dispatch", "JSdotNet/Backlog", @"D:\Repos\Backlog", Ct);
        _clock.Advance(TimeSpan.FromMinutes(7));

        Assert.Equal(Noon, requested.RequestedAt);
        Assert.Equal(Noon, (await port.OpenAsync(Ct))["session-dispatch"].RequestedAt);
    }

    /// <summary>A port this case never calls: any call fails it.</summary>
    private static T Unused<T>() where T : class => DispatchProxy.Create<T, Throwing>();

    /// <summary>Public and unsealed because <see cref="DispatchProxy"/> derives from it.</summary>
    public class Throwing : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"{targetMethod?.Name} was not expected to be called.");
    }
}
