using System.Net;

using Backlog.Modules.Devbook.Sync;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.DevbookSubjects;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Sync.Adapters.FactoryConfigurations;
using Backlog.Modules.Sync.Adapters.KnowledgeEvents;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Sync;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// How a sync loop ends when its host is disposed under a running cycle: silently. The same
/// <see cref="ObjectDisposedException"/> from a host still alive is a fault and is reported.
/// </summary>
public sealed class SyncWorkerHostShutdownTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Instance = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly Uri SyncAddress = new("https://sync.test");

    /// <summary>A real container and the real resilience pipeline, whose disposal order is what
    /// takes the pipeline away while the worker still runs.</summary>
    [Fact]
    public async Task A_host_disposed_during_a_session_cycle_logs_no_error()
    {
        var requests = new List<string>();
        var sessions = new HeldSessionReplication();
        var log = new RecordingLogger<SessionSyncWorker>();
        var container = Host(
            request =>
            {
                requests.Add($"{request.Method} {request.RequestUri?.AbsolutePath}");
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"sessions":[],"since":"cursor-1","hasMore":false}""");
            },
            services => services
                .AddSingleton<ISessionReplication>(sessions)
                .AddSingleton<ILogger<SessionSyncWorker>>(log)
                .AddSingleton<CycleGate>());

        // Disposal runs backwards through this order: the pipeline the first cycle builds, the
        // gate, the worker. That first cycle also mints the token the second one bears.
        var worker = container.GetRequiredService<SessionSyncWorker>();
        var gate = container.GetRequiredService<CycleGate>();
        await worker.RequestSyncAsync().WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.NotNull(worker.LastSummary);
        requests.Clear();

        sessions.HoldUntil(gate.Opened);
        gate.Cycle = worker.RequestSyncAsync();
        await sessions.Reached.WaitAsync(Patience, TestContext.Current.CancellationToken);

        await container.DisposeAsync().AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken);
        await gate.Cycle.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Empty(requests);
        var errors = log.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => $"{entry.Message} {entry.Exception}").ToList();
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
        Assert.Null(worker.LastError);
    }

    [Theory]
    [InlineData(nameof(TaskSyncWorker))]
    [InlineData(nameof(SessionSyncWorker))]
    [InlineData(nameof(AnnotationSyncWorker))]
    [InlineData(nameof(DevbookSubjectSyncWorker))]
    [InlineData(nameof(FactoryConfigurationSyncWorker))]
    [InlineData(nameof(KnowledgeEventSyncWorker))]
    [InlineData(nameof(NotificationSyncWorker))]
    public async Task A_cycle_whose_host_is_gone_reports_nothing(string worker)
    {
        using var loop = Loop.Create(worker, hostGoesDuringTheCycle: true);

        await loop.RunCycleAsync().WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.True(loop.HostIsGone, "The cycle never reached the wire.");
        Assert.DoesNotContain(LogLevel.Error, loop.Levels());
        Assert.Null(loop.LastError());
    }

    [Theory]
    [InlineData(nameof(TaskSyncWorker))]
    [InlineData(nameof(SessionSyncWorker))]
    [InlineData(nameof(AnnotationSyncWorker))]
    [InlineData(nameof(DevbookSubjectSyncWorker))]
    [InlineData(nameof(FactoryConfigurationSyncWorker))]
    [InlineData(nameof(KnowledgeEventSyncWorker))]
    [InlineData(nameof(NotificationSyncWorker))]
    public async Task A_disposed_dependency_in_a_live_host_is_reported_as_an_error(string worker)
    {
        using var loop = Loop.Create(worker, hostGoesDuringTheCycle: false);

        await loop.RunCycleAsync().WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Contains(LogLevel.Error, loop.Levels());
        Assert.Equal("The sync service could not be reached. Try again in a moment.", loop.LastError());
    }

    /// <summary>A paired host with sync on and the token, version and clock in place, whose
    /// replication requests <paramref name="replicate"/> answers.</summary>
    private static ServiceProvider Host(Func<HttpRequestMessage, HttpResponseMessage> replicate, Action<IServiceCollection> compose)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Noon));
        services.AddSingleton<IAppFeatureSettings>(new StubFeatureSettings(enabled: true));
        services.AddSingleton<IDeviceCredentialStore>(new InMemoryDeviceCredentialStore(new DeviceCredential(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Workshop PC",
            "a-registration-credential")));
        services.AddSingleton<ISessionSyncStateStore>(new InMemorySessionSyncStateStore());

        services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler((request, _) =>
            request.RequestUri?.AbsolutePath switch
            {
                "/" => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"version":"0.1.122"}"""),
                { } path when path.Contains("token", StringComparison.Ordinal) => StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    """{"accessToken":"token","expiresAt":"2026-09-07T12:30:00Z","tokenType":"Bearer"}"""),
                _ => replicate(request)
            })));
        services.AddSyncClient(SyncAddress);
        services.AddSyncAppVersion(_ => "0.1.122");
        services.AddSessionSyncClient(SyncAddress);
        compose(services);

        return services.BuildServiceProvider();
    }

    /// <summary>Disposed between the pipeline and the worker: lets the held cycle go on and
    /// waits for it, so the cycle ends with the first gone and the second not.</summary>
    private sealed class CycleGate : IDisposable
    {
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Opened => _opened.Task;

        public Task Cycle { get; set; } = Task.CompletedTask;

        public void Dispose()
        {
            _opened.TrySetResult();
            Cycle.Wait(Patience);
        }
    }

    /// <summary>This machine's sessions: none, then, once held, one that is handed over only
    /// when the test lets it.</summary>
    private sealed class HeldSessionReplication : ISessionReplication
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task? _until;

        public Task Reached => _reached.Task;

        public void HoldUntil(Task until) => _until = until;

        public async Task<IReadOnlyList<OutgoingSessionRecord>> ListChangedSinceAsync(DateTimeOffset watermark, CancellationToken cancellationToken = default)
        {
            if (_until is not { } until) return [];

            _reached.TrySetResult();
            await until.ConfigureAwait(false);

            return [new("s-1", "A session", Noon, new SessionRecord("s-1", "claude", "Workshop PC", "backlog", "main", null, Noon, 3, 0))];
        }

        public void Keep(IReadOnlyList<SessionRecordEntry> entries)
        {
        }
    }

    /// <summary>One of the seven workers over a wire that throws
    /// <see cref="ObjectDisposedException"/>, with or without its host going at that moment.</summary>
    private sealed class Loop : IDisposable
    {
        private readonly ServiceProvider _container;
        private readonly HostProvider _host;
        private IDisposable? _worker;

        private Loop(bool hostGoesDuringTheCycle)
        {
            _container = Host(
                _ =>
                {
                    _host!.IsGone = hostGoesDuringTheCycle;
                    throw new ObjectDisposedException("ResiliencePipeline");
                },
                Compose);
            _host = new HostProvider(_container);
        }

        public Func<Task> RunCycleAsync { get; private set; } = null!;

        public Func<string?> LastError { get; private set; } = null!;

        public Func<IReadOnlyList<LogLevel>> Levels { get; private set; } = null!;

        public bool HostIsGone => _host.IsGone;

        public static Loop Create(string worker, bool hostGoesDuringTheCycle)
        {
            var loop = new Loop(hostGoesDuringTheCycle);

            return worker switch
            {
                nameof(TaskSyncWorker) => loop.Over<TaskSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(SessionSyncWorker) => loop.Over<SessionSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(AnnotationSyncWorker) => loop.Over<AnnotationSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(DevbookSubjectSyncWorker) => loop.Over<DevbookSubjectSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(FactoryConfigurationSyncWorker) => loop.Over<FactoryConfigurationSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(KnowledgeEventSyncWorker) => loop.Over<KnowledgeEventSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                nameof(NotificationSyncWorker) => loop.Over<NotificationSyncWorker>(it => it.RequestSyncAsync(), it => it.LastError),
                _ => throw new ArgumentOutOfRangeException(nameof(worker), worker, null)
            };
        }

        public void Dispose()
        {
            _worker?.Dispose();
            _container.Dispose();
        }

        private Loop Over<TWorker>(Func<TWorker, Task> runCycle, Func<TWorker, string?> lastError)
            where TWorker : class, IDisposable
        {
            var log = new RecordingLogger<TWorker>();
            var worker = ActivatorUtilities.CreateInstance<TWorker>(_container, _host, log);

            _worker = worker;
            RunCycleAsync = () => runCycle(worker);
            LastError = () => lastError(worker);
            Levels = () => log.Levels;
            return this;
        }

        private static void Compose(IServiceCollection services)
        {
            var annotations = new InMemoryDevbookAnnotationStore();
            var events = new InMemoryKnowledgeEventReplication();

            services.AddSingleton<ISessionReplication>(new HeldSessionReplication());

            services.AddSingleton<ITaskReplication>(new TaskReplication(new InMemoryTaskStore()));
            services.AddSingleton<ITaskSyncStateStore>(new InMemoryTaskSyncStateStore());
            services.AddTaskSyncClient(SyncAddress);

            services.AddSingleton<IAnnotationReplication>(AnnotationReplicationDoubles.Over(annotations));
            services.AddSingleton<IAnnotationSyncStateStore>(new InMemoryAnnotationSyncStateStore());
            services.AddAnnotationSyncClient(SyncAddress);

            services.AddSingleton<IDevbookSubjectReplication>(new DevbookSubjectReplication(new InMemoryDevbookSubjectStateStore()));
            services.AddSingleton<IDevbookSubjectSyncStateStore>(new InMemoryDevbookSubjectSyncStateStore());
            services.AddDevbookSubjectSyncClient(SyncAddress);

            services.AddSingleton<IFactoryConfigurationReplication>(new InMemoryFactoryConfigurationReplication());
            services.AddSingleton<IFactoryConfigurationSyncStateStore>(new InMemoryFactoryConfigurationSyncStateStore());
            services.AddFactoryConfigurationSyncClient(SyncAddress);

            services.AddSingleton<IEventReplication>(EventPorts.Over(events));
            services.AddSingleton<IKnowledgeEventSyncStateStore>(new InMemoryKnowledgeEventSyncStateStore());
            services.AddKnowledgeEventSyncClient(SyncAddress);

            services.AddSingleton<INotificationReplication>(ExchangeDoubles.Replication(new OneOpenNotification(), new NoReplies()));
            services.AddSingleton<INotificationSyncStateStore>(new InMemoryNotificationSyncStateStore());
            services.AddSingleton<IDeviceIdentitySource>(new StubDeviceIdentity(new(Instance, "WORKSHOP-PC")));
            services.AddNotificationSyncClient(_ => SyncAddress);
        }
    }

    /// <summary>The container as the worker sees it; once gone it refuses every request, as a
    /// disposed one does.</summary>
    private sealed class HostProvider(IServiceProvider container) : IServiceProvider
    {
        public bool IsGone { get; set; }

        public object? GetService(Type serviceType)
        {
            ObjectDisposedException.ThrowIf(IsGone, typeof(IServiceProvider));
            return container.GetService(serviceType);
        }
    }

    /// <summary>One notification is open: with none, a notification cycle sends no request.</summary>
    private sealed class OneOpenNotification : SnapshotReadsDouble
    {
        private static readonly NotificationSnapshot Open = new(
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            Instance,
            new NotificationSource("sessions", "run-1"),
            new NotificationSubject("sessions", "session", "run-1"),
            NotificationKind.Question,
            NotificationSeverity.Warning,
            "Approve run-1?",
            "Personal Validation",
            "One file changed",
            new AnswerSpec([new AnswerChoice("approve", "Approve")]),
            DeepLink: null,
            IsPrivate: false,
            CreatedAt: Noon,
            State: NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);

        public override Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationSnapshot>>([Open]);

        public override Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult<NotificationSnapshot?>(Open);

        public override Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private sealed class NoReplies : RepliesDouble
    {
        public override Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No reply is expected.");

        public override Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No acknowledgement is expected.");
    }

    private sealed class InMemoryNotificationSyncStateStore : INotificationSyncStateStore
    {
        public NotificationSyncState Current { get; private set; } = NotificationSyncState.Nowhere;

        public string StorePath => "in memory";

        public void Save(NotificationSyncState state) => Current = state;
    }
}
