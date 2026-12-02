using System.Net.Http.Json;

using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// Two paired desktops sharing their impediments through this service, end to end — the
/// twin of <see cref="GoalSyncBetweenDevicesTests"/>: each Work's real impediments over
/// real <c>work_impediment</c> rows in its own <c>backlog.db</c>, the real merge and
/// session, and the real sync API between them
/// (<c>.devbook/domain/work/requirements.goals.md#syncing-goals-and-impediments</c>).
/// </summary>
public sealed class ImpedimentSyncBetweenDevicesTests : IDisposable
{
    private readonly PairedDesktops _desktops = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _desktops.Dispose();
        GC.SuppressFinalize(this);
    }

    private static readonly HeldBackItemDto PullRequest = HeldBackItemDto.ForPullRequest("acme/payments", 412);
    private static readonly HeldBackItemDto Plan = HeldBackItemDto.ForPlan("goals-standup");

    /// <summary>Scenarios "An impediment reaches the other desktop" and "holding back all
    /// three kinds": raised on A with the task, pull request and plan it holds back and a
    /// note, it is on B after B's next pull, the same document at the same stamp, and B's
    /// screens hear it without a Refresh.</summary>
    [Fact]
    public async Task An_impediment_raised_on_one_desktop_appears_on_the_other()
    {
        var (a, b) = await _desktops.PairAsync();
        var task = Guid.NewGuid();
        var raised = await a.Impediments(impediments => impediments.RaiseAsync(
            new RaiseImpedimentRequest("Bank sample files missing", [HeldBackItemDto.ForTask(task), PullRequest, Plan], "Asked the bank on Friday"), Cancellation));

        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        var heard = 0;
        b.ImpedimentsChanged += () => heard++;

        var pulled = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;

        Assert.Equal(1, pulled.Applied);
        var there = await b.Impediments(impediments => impediments.GetAsync(raised.Id, Cancellation));
        Assert.Equal("Bank sample files missing", there.Title);
        Assert.Equal(ImpedimentState.New, there.State);
        Assert.Equal("Asked the bank on Friday", there.Note);
        Assert.Equal([HeldBackItemDto.ForTask(task), PullRequest, Plan], there.HoldsBack);
        Assert.Equal(raised.History, there.History);
        Assert.Equal(await a.ImpedimentCopyAsync(raised.Id), await b.ImpedimentCopyAsync(raised.Id));
        Assert.True(heard > 0);
    }

    /// <summary>ADR 0075 §5: a desktop still on a build from before impediments moved into
    /// Work writes one — version 2, holding back a task, a pull request and a plan, under the
    /// kind <c>impediment</c>. A desktop on this build applies it through Work's replication
    /// port and reads it back unchanged: the same text at the same stamp, never a task, and
    /// its own sync sends no rewritten copy back to the feed.</summary>
    [Fact]
    public async Task An_impediment_an_older_desktop_wrote_applies_and_reads_back_unchanged()
    {
        var (a, b) = await _desktops.PairAsync();
        var id = Guid.NewGuid();
        var task = Guid.NewGuid();
        var older = new ImpedimentReplicaCopyDto(
            id,
            "Bank sample files missing",
            $$"""{"version":2,"id":"{{id}}","title":"Bank sample files missing","reportedTo":"bank support","note":"Asked the bank on Friday","history":[{"state":"New","on":"2026-10-14"},{"state":"Reported","on":"2026-10-15","with":"bank support"}],"holdsBack":["{{task}}"],"heldBack":[{"kind":"Task","taskId":"{{task}}"},{"kind":"PullRequest","repository":"acme/payments","number":412},{"kind":"Plan","plan":"goals-standup"}]}""",
            PairedDesktops.Morning);
        var pushed = await a.Http.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Tasks), new PushTasksRequest([Backlog.Modules.Sync.Adapters.ImpedimentReplicaDocuments.ToChange(older)]), Cancellation);
        pushed.EnsureSuccessStatusCode();

        var pulled = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;

        Assert.Equal(1, pulled.Applied);
        var there = await b.Impediments(impediments => impediments.GetAsync(id, Cancellation));
        Assert.Equal("Bank sample files missing", there.Title);
        Assert.Equal(ImpedimentState.Reported, there.State);
        Assert.Equal("bank support", there.ReportedTo);
        Assert.Equal("Asked the bank on Friday", there.Note);
        Assert.Equal([HeldBackItemDto.ForTask(task), PullRequest, Plan], there.HoldsBack);
        Assert.Equal(older, await b.ImpedimentCopyAsync(id));
        Assert.False(await b.HoldsTaskAsync(id));

        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);
        var onTheFeed = Assert.Single((await a.Http.PullTasks()).Tasks, record => record.Change.Id == id).Change;
        Assert.Equal("impediment", onTheFeed.Task.Type);
        Assert.Equal(older.Content, onTheFeed.Task.ContentMd);
        Assert.Equal(older.UpdatedAt, onTheFeed.UpdatedAt);
    }

    /// <summary>Mixed versions (local ADR 0035 §9, Verification 11): a desktop still on
    /// version 1 renames the impediment and writes it back with its tasks alone. B takes the
    /// newer title and tasks and keeps the pull request and plan it held, at the stamp the
    /// version 1 write carried, so B pushes no change of its own back.</summary>
    [Fact]
    public async Task A_version_1_write_keeps_the_pull_requests_and_plans_a_version_2_desktop_holds()
    {
        var (a, b) = await _desktops.PairAsync();
        var task = Guid.NewGuid();
        var raised = await a.Impediments(impediments => impediments.RaiseAsync(
            new RaiseImpedimentRequest("Bank sample files missing", [HeldBackItemDto.ForTask(task), PullRequest, Plan]), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);

        var version1 = new ImpedimentReplicaCopyDto(
            raised.Id,
            "Bank sample files still missing",
            $$"""{"version":1,"id":"{{raised.Id}}","title":"Bank sample files still missing","history":[{"state":"New","on":"2026-10-17"}],"holdsBack":["{{task}}"]}""",
            DateTimeOffset.UtcNow.AddHours(1));
        var pushed = await a.Http.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Tasks), new PushTasksRequest([Backlog.Modules.Sync.Adapters.ImpedimentReplicaDocuments.ToChange(version1)]), Cancellation);
        pushed.EnsureSuccessStatusCode();

        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);

        var there = await b.Impediments(impediments => impediments.GetAsync(raised.Id, Cancellation));
        Assert.Equal("Bank sample files still missing", there.Title);
        Assert.Equal([HeldBackItemDto.ForTask(task), PullRequest, Plan], there.HoldsBack);
        Assert.Equal(version1.UpdatedAt, (await b.ImpedimentCopyAsync(raised.Id))!.UpdatedAt);
    }

    /// <summary>Both move one impediment before either syncs — A reports it, B resolves it
    /// later; once both have synced both hold B's move, and A's report is lost.</summary>
    [Fact]
    public async Task The_newer_move_wins_per_impediment_on_both_desktops()
    {
        var (a, b) = await _desktops.PairAsync();
        var raised = await a.Impediments(impediments => impediments.RaiseAsync(
            new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);

        await a.Impediments(impediments => impediments.MoveAsync(raised.Id, ImpedimentState.Reported, "Finance", Cancellation));
        await b.Impediments(impediments => impediments.MoveAsync(raised.Id, ImpedimentState.Resolved, cancellationToken: Cancellation));
        var later = await b.ImpedimentCopyAsync(raised.Id);
        Assert.True(later!.UpdatedAt > (await a.ImpedimentCopyAsync(raised.Id))!.UpdatedAt);

        for (var round = 0; round < 2; round++)
        {
            Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
            Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);
        }

        Assert.Equal(later, await a.ImpedimentCopyAsync(raised.Id));
        Assert.Equal(later, await b.ImpedimentCopyAsync(raised.Id));
        var onA = await a.Impediments(impediments => impediments.GetAsync(raised.Id, Cancellation));
        Assert.Equal(ImpedimentState.Resolved, onA.State);
        Assert.Null(onA.ReportedTo);
        Assert.Empty(await a.Impediments(impediments => impediments.ListAsync(cancellationToken: Cancellation)));
    }

    /// <summary>A <c>sprint-series</c> document an older build left on the replica (local
    /// ADR 0035 retires sprints) reaches a desktop that keeps impediments and is dropped:
    /// counted as nothing to do, never written as a task, and the impediment pulled beside
    /// it is taken as ever.</summary>
    [Fact]
    public async Task A_sprint_series_on_the_replica_is_still_dropped_beside_an_impediment()
    {
        var (a, b) = await _desktops.PairAsync();
        var raised = await a.Impediments(impediments => impediments.RaiseAsync(
            new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);

        var series = SprintSeries();
        var pushed = await a.Http.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Tasks), new PushTasksRequest([series]), Cancellation);
        pushed.EnsureSuccessStatusCode();
        Assert.Equal(1, (await pushed.Content.ReadFromJsonAsync<PushTasksResponse>(Cancellation))!.Accepted);

        var pulled = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;

        Assert.Equal(2, pulled.Pulled);
        Assert.Equal(1, pulled.Applied);
        Assert.Equal(0, pulled.Skipped);
        Assert.False(await b.HoldsTaskAsync(series.Id));
        Assert.Equal(raised.Id, Assert.Single(await b.Impediments(impediments => impediments.ListAsync(cancellationToken: Cancellation))).Id);
    }

    /// <summary>The sprint series an older desktop pushed: a whole document on the task
    /// feed under the retired <c>sprint-series</c> kind token.</summary>
    private static TaskChange SprintSeries()
    {
        var at = PairedDesktops.Morning;
        return new TaskChange(Guid.NewGuid(), at, DeletedAt: null, new TaskPayload(
            "Platform",
            """{"version":1,"name":"Platform","sprints":[]}""",
            "sprint-series",
            Status: "draft",
            Priority: "medium",
            Order: 0,
            Area: null,
            CreatedAt: at,
            SourceInboxId: null,
            RecurrenceSourceId: null,
            DueOn: null,
            RemindAt: null,
            Recurrence: null,
            InMyDayOn: null,
            View: null,
            Effort: null,
            ImportPlanId: null,
            ImportItemId: null,
            AttachmentPath: null,
            Tags: [],
            RepoIds: [],
            DependsOn: [],
            SubItems: [],
            UsageEvents: [],
            ProjectionRefs: []));
    }
}
