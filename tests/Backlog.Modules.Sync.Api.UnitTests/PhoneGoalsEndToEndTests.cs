using Backlog.Modules.Work.Adapters.Sync;
using System.Net.Http.Json;
using Backlog.Modules.Sessions.Adapters.Sqlite;
using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Notifications.Adapters.Sqlite;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Goals.Sqlite;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sync.Adapters;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Goals;
using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.Adapters.Sqlite;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// Goals, impediments and the stand-up reaching the phone, and the phone's impediment edits
/// reaching the desktop, end to end through this service (local ADR 0035 §8, §9,
/// <c>.devbook/domain/work/features.goals.md#goals-on-the-phone</c>).
/// <para>
/// Every piece is the real one: the desktop's Work module over its own
/// <c>backlog.db</c>, its merge and session; the phone's Goals view over its own SQLite
/// file, and its outbox. Only GitHub is a stand-in: the desktop reads pull requests through
/// a fake reader, which is the point — the phone reads them without asking GitHub at all.
/// </para>
/// </summary>
public sealed class PhoneGoalsEndToEndTests : IDisposable
{
    private static readonly DateOnly Due = new(2026, 10, 31);

    private readonly SyncServiceFactory _service = new();
    private readonly TemporaryDirectory _temp = new("phone-progress");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _service.Dispose();
        _temp.Dispose();
    }

    /// <summary>The service passes every Goals kind through untouched, beside the tasks, and
    /// the inbox listing offers none of them.</summary>
    [Fact]
    public async Task Goal_impediment_context_and_edit_documents_come_back_from_the_task_feed_whole()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");
        var at = new DateTimeOffset(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);
        TaskChange[] documents =
        [
            Document(Guid.NewGuid(), "goal", """{"title":"Customers get paid faster","dueDate":"2026-10-31"}""", at),
            Document(Guid.NewGuid(), "impediment", """{"title":"Bank sample files missing","history":[{"state":"New","on":"2026-10-14"}]}""", at),
            Document(StandUpContextReplicaDocuments.ContextId, "stand-up-context", """{"readAt":"2026-10-19T09:00:00+00:00","pullRequests":[]}""", at),
            Document(Guid.NewGuid(), "impediment-edit", """{"impedimentId":"55555555-5555-5555-5555-555555555555","kind":"Note","note":"x","askedAt":"2026-10-19T09:00:00+00:00"}""", at),
        ];

        await device.PushChanges(documents);

        var pulled = (await device.PullTasks()).Tasks.Select(record => record.Change).ToList();
        Assert.Equal(documents.Length, pulled.Count);
        foreach (var sent in documents)
        {
            var back = Assert.Single(pulled, change => change.Id == sent.Id);
            Assert.Equal(sent.Task.Type, back.Task.Type);
            Assert.Equal(sent.Task.ContentMd, back.Task.ContentMd);
            Assert.Equal(sent.UpdatedAt, back.UpdatedAt);
        }

        var inbox = (await device.GetFromJsonAsync<List<InboxItem>>(SyncRoutes.Absolute(SyncRoutes.Inbox), Cancellation))!;
        Assert.Empty(inbox);
    }

    /// <summary>The phone duplicates the desktop's literals rather than seeing its sync client;
    /// this is where the two are held equal.</summary>
    [Fact]
    public void The_phone_and_the_desktop_agree_on_every_token_and_the_context_id()
    {
        Assert.Equal(StandUpContextReplicaDocuments.ContextId, GoalsViewProjection.StandUpContextId);
        Assert.Equal(StandUpContextReplicaDocuments.ContextType, GoalsFold.StandUpContextType);
        Assert.Equal(ImpedimentEditReplicaDocuments.EditType, GoalsFold.ImpedimentEditType);
        Assert.Equal(ImpedimentEditReplicaDocuments.EditType, ImpedimentEditOutboxKind.Token);
        Assert.Equal(GoalReplicaDocuments.GoalType, GoalsFold.GoalType);
        Assert.Equal(ImpedimentReplicaDocuments.ImpedimentType, GoalsFold.ImpedimentType);
    }

    [Fact]
    public async Task The_phone_reads_goals_impediments_pull_request_status_and_the_stand_up_without_github()
    {
        await using var devices = await PairedAsync();
        var goal = await devices.Desktop.Goals(goals => goals.CreateAsync(new SetGoalRequest("Merge without opening GitHub", null, Due), Cancellation));
        await devices.Desktop.Goals(goals => goals.AttachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1364), cancellationToken: Cancellation));
        var impediment = await devices.Desktop.Impediments(impediments => impediments.RaiseAsync(new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);

        await devices.Phone.PullAsync(Cancellation);

        var view = Assert.Single(devices.Phone.Goals());
        Assert.Equal("Merge without opening GitHub", view.Goal.Title);
        var pull = Assert.Single(view.PullRequests);
        Assert.Equal(LinkedPullRequestState.Open, pull.State);
        Assert.Equal(12, pull.Checks!.Passed);
        Assert.Equal(14, pull.Checks.Total);
        Assert.Equal(new GoalPullRequestApprovalsDto(1, 2), pull.Approvals);
        Assert.True(pull.ReviewRequested);
        Assert.Equal(impediment.Id, Assert.Single(devices.Phone.Impediments()).Id);

        var standUp = devices.StandUp.Read();
        var counted = Assert.Single(standUp.Goals);
        Assert.Equal(new GoalProgressDto(Done: 0, Total: 1, Doing: 1, Blocked: 0, ToDo: 0, DoneInWindow: 0), counted.Progress);
        Assert.Equal("Bank sample files missing", Assert.Single(standUp.Impediments).Title);
    }

    /// <summary>The outbox round trip: the phone's three edits leave through its outbox, the
    /// desktop applies them through its impediment features and sends the impediment back
    /// with each edit retired, and the phone reads the change. A desktop replaying the whole
    /// feed afterwards applies none of them again.</summary>
    [Fact]
    public async Task An_impediment_edited_on_the_phone_changes_on_the_desktop_and_comes_back_to_the_phone()
    {
        await using var devices = await PairedAsync();
        var impediment = await devices.Desktop.Impediments(impediments => impediments.RaiseAsync(new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);
        await devices.Phone.PullAsync(Cancellation);
        await Task.Delay(20, Cancellation);

        var checkAgain = DateOnly.FromDateTime(DateTime.Today).AddDays(2);
        Assert.NotNull(await devices.Phone.MoveImpedimentAsync(impediment.Id, ImpedimentState.Reported, "bank support", Cancellation));
        Assert.NotNull(await devices.Phone.SetCheckAgainAsync(impediment.Id, checkAgain, Cancellation));
        Assert.NotNull(await devices.Phone.EditNoteAsync(impediment.Id, "Asked twice", Cancellation));
        await devices.Outbox.FlushAsync(Cancellation);
        Assert.Empty(devices.Outbox.Entries);

        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);

        var onDesktop = await devices.Desktop.Impediments(impediments => impediments.GetAsync(impediment.Id, Cancellation));
        Assert.Equal(ImpedimentState.Reported, onDesktop.State);
        Assert.Equal("bank support", onDesktop.ReportedTo);
        Assert.Equal(checkAgain, onDesktop.CheckAgain);
        Assert.Equal("Asked twice", onDesktop.Note);

        await devices.Phone.PullAsync(Cancellation);
        var onPhone = devices.Phone.FindImpediment(impediment.Id)!;
        Assert.Equal(ImpedimentState.Reported, onPhone.State);
        Assert.Equal(checkAgain, onPhone.CheckAgain);
        Assert.Equal("Asked twice", onPhone.Note);

        // Every edit is a tombstone on the replica now: a desktop reading the feed from the
        // start meets none of them live.
        var feed = (await devices.Clients[0].PullTasks()).Tasks.Select(record => record.Change).ToList();
        var edits = feed.Where(change => change.Task.Type == "impediment-edit").ToList();
        Assert.Equal(3, edits.Count);
        Assert.All(edits, edit => Assert.NotNull(edit.DeletedAt));

        var history = onDesktop.History.Count;
        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.ReplayAsync()).Value);
        Assert.Equal(history, (await devices.Desktop.Impediments(impediments => impediments.GetAsync(impediment.Id, Cancellation))).History.Count);
    }

    /// <summary>ADR 0075 §5, toward the phone: a desktop still on a build from before goals
    /// moved into Work writes a goal, an impediment and the stand-up context in the shapes
    /// that build knew, under the kinds <c>goal</c>, <c>impediment</c> and
    /// <c>stand-up-context</c>. A phone reads each, and the feed hands each back unchanged —
    /// the same text at the same stamp — to every device that pulls it.</summary>
    [Fact]
    public async Task What_an_older_desktop_wrote_reaches_the_phone_and_comes_back_from_the_feed_unchanged()
    {
        await using var devices = await PairedAsync();
        var at = DateTimeOffset.UtcNow.AddMinutes(-5);
        var goal = Guid.NewGuid();
        var impediment = Guid.NewGuid();
        TaskChange[] older =
        [
            Document(goal, "goal", $$"""{"version":1,"id":"{{goal}}","title":"Customers get paid faster","dueDate":"2026-10-31","attachments":[{"kind":"PullRequest","repository":"JSdotNet/Backlog","number":1364,"attachedOn":"2026-10-12"}]}""", at),
            Document(impediment, "impediment", $$"""{"version":2,"id":"{{impediment}}","title":"Bank sample files missing","history":[{"state":"New","on":"2026-10-14"}],"holdsBack":[],"heldBack":[{"kind":"Plan","plan":"bank-files"}]}""", at),
            Document(StandUpContextReplicaDocuments.ContextId, "stand-up-context", """{"readAt":"2026-10-19T09:00:00+00:00","pullRequests":[],"pointsPerWeek":12.5,"length":"TwoWeeks","twoWeekStart":"2026-10-19"}""", at),
        ];
        (await devices.Clients[0].PushChanges(older)).EnsureSuccessStatusCode();

        await devices.Phone.PullAsync(Cancellation);

        var view = Assert.Single(devices.Phone.Goals());
        Assert.Equal(goal, view.Goal.Id);
        Assert.Equal("Customers get paid faster", view.Goal.Title);
        Assert.Equal(Due, view.Goal.DueDate);
        var held = Assert.Single(devices.Phone.Impediments());
        Assert.Equal(impediment, held.Id);
        Assert.Equal([HeldBackItemDto.ForPlan("bank-files")], held.HoldsBack);
        var context = devices.Phone.Context();
        Assert.NotNull(context);
        Assert.Equal(12.5m, context.PointsPerWeek);
        Assert.Equal(IterationLength.TwoWeeks, context.Length);
        Assert.Equal(new DateOnly(2026, 10, 19), context.TwoWeekStart);

        var feed = (await devices.Clients[1].PullTasks()).Tasks.Select(record => record.Change).ToList();
        foreach (var sent in older)
        {
            var back = Assert.Single(feed, change => change.Id == sent.Id);
            Assert.Equal(sent.Task.Type, back.Task.Type);
            Assert.Equal(sent.Task.ContentMd, back.Task.ContentMd);
            Assert.Equal(sent.UpdatedAt, back.UpdatedAt);
        }
    }

    /// <summary>ADR 0075 §5, from the phone: a phone still on a build from before goals moved
    /// into Work asks for a note on an impediment in the shape that build wrote — an
    /// <c>impediment-edit</c> document carrying the note and the one it saw. A desktop on this
    /// build applies it through Work's impediment features and retires it, and the phone
    /// reads the note back.</summary>
    [Fact]
    public async Task An_impediment_edit_an_older_phone_wrote_is_applied_on_the_desktop_and_retired()
    {
        await using var devices = await PairedAsync();
        var impediment = await devices.Desktop.Impediments(impediments => impediments.RaiseAsync(new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);
        await Task.Delay(20, Cancellation);

        var edit = Guid.NewGuid();
        var askedAt = DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        (await devices.Clients[1].PushChanges(
        [
            Document(edit, "impediment-edit", $$"""{"impedimentId":"{{impediment.Id}}","kind":"Note","note":"Asked the bank twice","askedAt":"{{askedAt}}"}""", DateTimeOffset.Parse(askedAt, System.Globalization.CultureInfo.InvariantCulture)),
        ])).EnsureSuccessStatusCode();

        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);

        Assert.Equal("Asked the bank twice", (await devices.Desktop.Impediments(impediments => impediments.GetAsync(impediment.Id, Cancellation))).Note);
        var retired = Assert.Single((await devices.Clients[0].PullTasks()).Tasks, record => record.Change.Id == edit).Change;
        Assert.Equal("impediment-edit", retired.Task.Type);
        Assert.NotNull(retired.DeletedAt);

        await devices.Phone.PullAsync(Cancellation);
        Assert.Equal("Asked the bank twice", devices.Phone.FindImpediment(impediment.Id)!.Note);
    }

    /// <summary>The phone sends a move and restarts before any desktop has applied it; the
    /// move it asks next names the first one's state, so the desktop applies both in order
    /// rather than dropping the second as stale.</summary>
    [Fact]
    public async Task Two_moves_with_a_phone_restart_between_them_are_both_applied_on_the_desktop()
    {
        await using var devices = await PairedAsync();
        var impediment = await devices.Desktop.Impediments(impediments => impediments.RaiseAsync(new RaiseImpedimentRequest("Bank sample files missing"), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);
        await devices.Phone.PullAsync(Cancellation);
        await Task.Delay(20, Cancellation);

        Assert.NotNull(await devices.Phone.MoveImpedimentAsync(impediment.Id, ImpedimentState.Reported, "bank support", Cancellation));
        await devices.Outbox.FlushAsync(Cancellation);
        Assert.Empty(devices.Outbox.Entries);

        using var restarted = new GoalsViewProjection(
            new SqliteGoalsViewStore(_temp.Combine("phone", "device.db")), devices.Outbox, new CloudSyncClient(devices.Clients[1]), TimeProvider.System);
        var second = await restarted.MoveImpedimentAsync(impediment.Id, ImpedimentState.Escalated, "account manager", Cancellation);
        Assert.Equal(ImpedimentState.Reported, second!.WasState);
        await devices.Outbox.FlushAsync(Cancellation);

        Assert.IsType<Ok<TaskSyncSummary>>((await devices.Desktop.SyncAsync()).Value);

        var onDesktop = await devices.Desktop.Impediments(impediments => impediments.GetAsync(impediment.Id, Cancellation));
        Assert.Equal(ImpedimentState.Escalated, onDesktop.State);

        await restarted.PullAsync(Cancellation);
        Assert.Equal(ImpedimentState.Escalated, restarted.FindImpediment(impediment.Id)!.State);
        Assert.Null(restarted.AskedFor(impediment.Id, ImpedimentEditKind.State));
    }

    private static TaskChange Document(Guid id, string type, string content, DateTimeOffset at) =>
        new(id, at, DeletedAt: null, TaskSyncClientExtensions.Payload("Goals document") with { Type = type, ContentMd = content, InMyDayOn = null });

    private async Task<Devices> PairedAsync()
    {
        var desktopHttp = _service.CreateClient();
        var registration = await desktopHttp.RegisterDevice("Study desktop");
        desktopHttp.Bearing(await desktopHttp.DeviceToken(registration));

        var code = await desktopHttp.MintPairingCode();
        var phoneHttp = _service.CreateClient();
        var paired = await phoneHttp.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.RedeemPairingCode),
            new RedeemPairingCodeRequest(code.Code, "Phone"),
            Cancellation);
        phoneHttp.Bearing(await phoneHttp.DeviceToken((await paired.Content.ReadFromJsonAsync<DeviceRegistrationResponse>(Cancellation))!));

        var desktop = new Desktop(
            _temp.Combine("desktop"),
            desktopHttp,
            new DeviceCredential(registration.OwnerId, registration.DeviceId, "Study desktop", registration.Credential!));

        var phoneDatabase = _temp.Combine("phone", "device.db");
        var sync = new CloudSyncClient(phoneHttp);
        var outbox = new DeviceOutbox(new SqliteDeviceStore(phoneDatabase), [new ImpedimentEditOutboxKind(sync)], TimeProvider.System);
        var progress = new GoalsViewProjection(new SqliteGoalsViewStore(phoneDatabase), outbox, sync, TimeProvider.System);
        var tasks = new Mobile.UI.Tasks.TaskViewProjection(new Mobile.UI.Tasks.SqliteTaskViewStore(phoneDatabase), outbox, sync, TimeProvider.System);

        return new Devices(desktop, progress, new PhoneStandUp(progress, tasks), tasks, outbox, [desktopHttp, phoneHttp]);
    }

    private sealed record Devices(
        Desktop Desktop,
        GoalsViewProjection Phone,
        PhoneStandUp StandUp,
        Mobile.UI.Tasks.TaskViewProjection PhoneTasks,
        DeviceOutbox Outbox,
        IReadOnlyList<HttpClient> Clients) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            Phone.Dispose();
            PhoneTasks.Dispose();
            Outbox.Dispose();
            Desktop.Dispose();
            foreach (var client in Clients) client.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>One desktop: its own <c>backlog.db</c> and sync state, the Work module and
    /// its SQLite stores composed through the registrations a host calls, and a session built
    /// the way <c>AddTaskSyncClient</c> composes one.</summary>
    private sealed class Desktop : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly HttpClient _http;
        private readonly DeviceCredential _credential;
        private readonly string _root;
        private readonly SqliteTaskRepository _tasks;

        public Desktop(string root, HttpClient http, DeviceCredential credential)
        {
            Directory.CreateDirectory(root);
            _root = root;
            _http = http;
            _credential = credential;

            var services = new ServiceCollection();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<IGoalPullRequestReader, OneOpenPullRequest>();
            services.AddSqlite(_ => root).AddWorkSqlite(_ => root).AddGoalsSqlite(_ => root).AddInboxSqlite(_ => root).AddNotificationsSqlite(_ => root).AddEventsSqlite(_ => root).AddSessionsSqlite(_ => root);
            services.AddGoalsModule();
            services.AddSingleton<PhoneRequestRetirements>();

            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            _tasks = new SqliteTaskRepository(root);
            Session = SessionAt(Path.Combine(root, "sync-state.json"));
        }

        private TaskSyncSession Session { get; }

        public async Task<T> Goals<T>(Func<IGoals, Task<Result<T>>> use)
        {
            using var scope = _provider.CreateScope();
            return Assert.IsType<Ok<T>>((await use(scope.ServiceProvider.GetRequiredService<IGoals>())).Value).Value;
        }

        public async Task<T> Impediments<T>(Func<IImpediments, Task<Result<T>>> use)
        {
            using var scope = _provider.CreateScope();
            return Assert.IsType<Ok<T>>((await use(scope.ServiceProvider.GetRequiredService<IImpediments>())).Value).Value;
        }

        public Task<Result<TaskSyncSummary>> SyncAsync() => Session.SyncAsync(Cancellation);

        /// <summary>A pull from the start of the feed, on a state of its own.</summary>
        public Task<Result<TaskSyncSummary>> ReplayAsync() =>
            SessionAt(Path.Combine(_root, "replay-" + Guid.NewGuid().ToString("N") + ".json")).PullAsync(Cancellation);

        public void Dispose()
        {
            _provider.Dispose();
            _http.Dispose();
        }

        private TaskSyncSession SessionAt(string statePath)
        {
            var goals = _provider.GetRequiredService<IGoalReplication>();
            var impediments = _provider.GetRequiredService<IImpedimentReplication>();
            var retirements = _provider.GetRequiredService<PhoneRequestRetirements>();

            return new TaskSyncSession(
                new TaskSyncClient(_http),
                new TaskFeedMerge(
                    new TaskReplication(_tasks),
                    goals: goals,
                    impediments: impediments,
                    impedimentEdits: _provider.GetRequiredService<IImpedimentEditIntake>(),
                    retirements: retirements),
                new TaskReplication(_tasks),
                new FileTaskSyncStateStore(statePath),
                new InMemoryDeviceCredentialStore(_credential),
                TimeProvider.System,
                goals: goals,
                impediments: impediments,
                standUpContext: _provider.GetRequiredService<IStandUpContextSource>(),
                retirements: retirements);
        }
    }


    /// <summary>GitHub's answer, as the desktop's reader would give it: every pull request
    /// asked about is open, 12 of 14 checks passed, with one of two approvals, and asks for
    /// the viewer's review.</summary>
    private sealed class OneOpenPullRequest : IGoalPullRequestReader
    {
        public Task<IReadOnlyList<GoalPullRequestDto>> ReadAsync(IReadOnlyList<PullRequestRefDto> pullRequests, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GoalPullRequestDto>>(
            [
                .. pullRequests.Select(pull => new GoalPullRequestDto(
                    pull.Repository, pull.Number, LinkedPullRequestState.Open, null,
                    new GoalPullRequestChecksDto(12, 0, 2, []), new GoalPullRequestApprovalsDto(1, 2), ReviewRequested: true))
            ]);
    }
}
