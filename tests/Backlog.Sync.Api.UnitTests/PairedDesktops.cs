using System.Net.Http.Json;
using Backlog.Modules.Events.Storage;
using Backlog.Modules.Inbox.Storage;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.Storage;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Work.Sync;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Storage;

using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Backlog.Tests;

namespace Backlog.Sync.Api.UnitTests;

/// <summary>
/// Two desktops paired through one real sync service, each the real Work module over
/// its own <c>backlog.db</c>, the real merge and session between it and the API — what
/// <see cref="GoalSyncBetweenDevicesTests"/> and <see cref="ImpedimentSyncBetweenDevicesTests"/>
/// both run on (<c>.devbook/domain/work/requirements.goals.md#syncing-goals-and-impediments</c>).
/// </summary>
internal sealed class PairedDesktops : IDisposable
{
    /// <summary>The day every desktop's clock reads.</summary>
    public static readonly DateTimeOffset Morning = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The one clock both desktops and their stores read (app-defaults ADR 0007).
    /// Shared, and a millisecond on with every read, so two writes in a row — on either
    /// desktop — are stamped in the order they were made, as the wall clock stamped them
    /// before the stores took the injected clock.</summary>
    private readonly FakeTimeProvider _clock = new(Morning) { AutoAdvanceAmount = TimeSpan.FromMilliseconds(1) };

    private readonly SyncServiceFactory _service = new();
    private readonly TemporaryDirectory _temp = new("desktop-sync");
    private readonly List<Desktop> _desktops = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The temporary folder both desktops keep their files under.</summary>
    public string Folder => _temp.Path;

    /// <summary>Registers the study desktop, pairs the laptop to it with a code, and
    /// answers both.</summary>
    public async Task<(Desktop A, Desktop B)> PairAsync()
    {
        var aHttp = _service.CreateClient();
        var registration = await aHttp.RegisterDevice("Study desktop");
        aHttp.Bearing(await aHttp.DeviceToken(registration));

        var code = await aHttp.MintPairingCode();
        var bHttp = _service.CreateClient();
        var paired = await bHttp.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.RedeemPairingCode),
            new RedeemPairingCodeRequest(code.Code, "Laptop"),
            Cancellation);
        var laptop = (await paired.Content.ReadFromJsonAsync<DeviceRegistrationResponse>(Cancellation))!;
        bHttp.Bearing(await bHttp.DeviceToken(laptop));

        var a = new Desktop(_temp.Combine("a"), aHttp, _clock,
            new DeviceCredential(registration.OwnerId, registration.DeviceId, "Study desktop", registration.Credential!));
        var b = new Desktop(_temp.Combine("b"), bHttp, _clock,
            new DeviceCredential(laptop.OwnerId, laptop.DeviceId, "Laptop", laptop.Credential!));
        _desktops.Add(a);
        _desktops.Add(b);

        return (a, b);
    }

    public void Dispose()
    {
        foreach (var desktop in _desktops) desktop.Dispose();
        _service.Dispose();
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    /// <summary>One desktop: its own <c>backlog.db</c> and sync state, the Work module
    /// and the SQLite stores composed through the registrations a host calls.</summary>
    internal sealed class Desktop : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly HttpClient _http;
        private readonly TaskSyncSession _session;
        private readonly IServiceScope _screen;
        private readonly SqliteTaskRepository _tasks;

        public Desktop(string root, HttpClient http, TimeProvider clock, DeviceCredential credential)
        {
            Directory.CreateDirectory(root);
            _http = http;

            var services = new ServiceCollection();
            services.AddSingleton(clock);
            services.AddSqlite(_ => root).AddWorkSqlite(_ => root).AddGoalsSqlite(_ => root).AddInboxSqlite(_ => root).AddNotificationsSqlite(_ => root).AddEventsSqlite(_ => root).AddSessionsSqlite(_ => root);
            services.AddGoalsModule();

            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            _screen = _provider.CreateScope();

            var goals = _provider.GetRequiredService<IGoalReplication>();
            var impediments = _provider.GetRequiredService<IImpedimentReplication>();
            _tasks = new SqliteTaskRepository(root);

            _session = new TaskSyncSession(
                new TaskSyncClient(http),
                new TaskFeedMerge(new TaskReplication(_tasks, goals: goals, impediments: impediments)),
                new TaskReplication(_tasks, goals: goals, impediments: impediments),
                new FileTaskSyncStateStore(Path.Combine(root, "sync-state.json")),
                new InMemoryDeviceCredentialStore(credential),
                TimeProvider.System);
        }

        /// <summary>The HTTP client this desktop talks to the service through, already
        /// bearing its token.</summary>
        public HttpClient Http => _http;

        /// <summary>What a screen holding the goals port hears.</summary>
        public event Action? GoalsChanged
        {
            add => _screen.ServiceProvider.GetRequiredService<IGoalChangeNotice>().Changed += value;
            remove => _screen.ServiceProvider.GetRequiredService<IGoalChangeNotice>().Changed -= value;
        }

        /// <summary>What a screen holding the impediments port hears.</summary>
        public event Action? ImpedimentsChanged
        {
            add => _screen.ServiceProvider.GetRequiredService<IImpedimentChangeNotice>().Changed += value;
            remove => _screen.ServiceProvider.GetRequiredService<IImpedimentChangeNotice>().Changed -= value;
        }

        public Task<T> Goals<T>(Func<GoalCalls, Task<Result<T>>> use) => UseAsync(services => use(new GoalCalls(services)));

        public Task<T> Impediments<T>(Func<ImpedimentCalls, Task<Result<T>>> use) => UseAsync(services => use(new ImpedimentCalls(services)));

        public async Task DeleteGoalAsync(Guid id)
        {
            using var scope = _provider.CreateScope();
            var deleted = await new GoalCalls(scope.ServiceProvider).DeleteAsync(id, Cancellation);
            Assert.IsType<Ok>(deleted.Value);
        }

        public async Task<GoalReplicaCopyDto?> GoalCopyAsync(Guid id) =>
            (await _provider.GetRequiredService<IGoalReplication>().ReadAllAsync(Cancellation))
                .SingleOrDefault(copy => copy.Id == id);

        public async Task<ImpedimentReplicaCopyDto?> ImpedimentCopyAsync(Guid id) =>
            (await _provider.GetRequiredService<IImpedimentReplication>().ReadAllAsync(Cancellation))
                .SingleOrDefault(copy => copy.Id == id);

        /// <summary>Whether this desktop's task store holds a row under the id.</summary>
        public async Task<bool> HoldsTaskAsync(Guid id) => await _tasks.GetAsync(id, Cancellation) is not null;

        public Task<Result<TaskSyncSummary>> SyncAsync() => _session.SyncAsync(Cancellation);

        public void Dispose()
        {
            _screen.Dispose();
            _provider.Dispose();
            _http.Dispose();
        }

        private async Task<T> UseAsync<T>(Func<IServiceProvider, Task<Result<T>>> use)
        {
            using var scope = _provider.CreateScope();
            return Assert.IsType<Ok<T>>((await use(scope.ServiceProvider)).Value).Value;
        }
    }

}
