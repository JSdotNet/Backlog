using System.Net;
using System.Net.Http.Json;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Sync;
using Backlog.Modules.Work.Tasks.Domain;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>The real task sync worker over a scripted replica, and whole cycles of it, for the
/// tests of what a window does with one.</summary>
internal static class SyncCycles
{
    /// <summary>Registers the worker, writing through a repository of its own over
    /// <paramref name="store"/>'s folder, and the port the windows read it through, as
    /// <c>AddTaskSyncClient</c> does.</summary>
    public static OnePullReplica AddTaskSyncOver(
        this IServiceCollection services, OnePullReplica replica, WorkspaceSettingsStore store, AppFeatureSettingsStore features)
    {
        var credentials = new InMemoryDeviceCredentialStore(
            new DeviceCredential(Guid.NewGuid(), Guid.NewGuid(), "Workshop PC", "a-registration-credential"));
        var http = new HttpClient(replica) { BaseAddress = new Uri("https://sync.test") };
        var tasks = TasksTestHost.RepositoryFor(store);
        var syncState = new SettingsDevicesTests.ForgetfulTaskSyncStateStore();

        services.AddSingleton<IDeviceCredentialStore>(credentials);
        services.AddSingleton<ITaskSyncStateStore>(syncState);
        services.AddSingleton(_ => new TaskSyncSession(
            new TaskSyncClient(http), new TaskFeedMerge(new TaskReplication(tasks)), new TaskReplication(tasks), syncState, credentials, TimeProvider.System));
        services.AddSingleton(sp => new TaskSyncWorker(
            sp, features, credentials, syncState, new FakeTimeProvider()));
        services.AddSingleton<ITaskSyncCycles>(sp => sp.GetRequiredService<TaskSyncWorker>());

        return replica;
    }

    /// <summary>One whole sync cycle without a dispatch to a window, so it can run while
    /// the renderer is held.</summary>
    public static async Task RunToLastRaiseAsync(TaskSyncWorker worker, TimeSpan? patience = null)
    {
        var raises = 0;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged()
        {
            if (Interlocked.Increment(ref raises) == 2) finished.TrySetResult();
        }

        worker.Changed += OnChanged;
        try
        {
            worker.RequestSync();
            await finished.Task.WaitAsync(patience ?? TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            worker.Changed -= OnChanged;
        }
    }
}

/// <summary>
/// The renderer kept busy until disposed, so whatever a window dispatches meanwhile
/// queues. An idle bUnit dispatcher may run a dispatch inline, on the raising thread.
/// </summary>
internal sealed class HeldRenderer : IAsyncDisposable
{
    private readonly ManualResetEventSlim _released = new();
    private readonly Task _holding;

    private HeldRenderer(Func<Action, Task> dispatch, ManualResetEventSlim occupied) =>
        // A thread of its own: a blocked pool thread could starve the cycles run meanwhile.
        _holding = Task.Factory.StartNew(
            () => dispatch(() =>
            {
                occupied.Set();
                Assert.True(_released.Wait(TimeSpan.FromSeconds(60)), "The renderer was never released.");
            }),
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();

    public static HeldRenderer Hold<TComponent>(IRenderedComponent<TComponent> component)
        where TComponent : IComponent
    {
        using var occupied = new ManualResetEventSlim();
        var held = new HeldRenderer(component.InvokeAsync, occupied);
        Assert.True(occupied.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "The renderer was never free to be held.");
        return held;
    }

    public async ValueTask DisposeAsync()
    {
        _released.Set();
        await _holding.WaitAsync(TimeSpan.FromSeconds(10));
        _released.Dispose();
    }
}

/// <summary>A replica with one task to give: every push is accepted and
/// the first pull hands the task back, on a cursor that then stays put —
/// until it is told to fail, when every pull is refused. Every request waits
/// for <see cref="BeforeAnswer"/> first, when it is set.</summary>
internal sealed class OnePullReplica(TaskItem task) : HttpMessageHandler
{
    public bool Failing { get; set; }

    public Func<Task>? BeforeAnswer { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (BeforeAnswer is { } before) await before().WaitAsync(cancellationToken);

        if (Failing && request.Method != HttpMethod.Post)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }

        if (request.Method == HttpMethod.Post)
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { accepted = 0 })
            };
        }

        var firstPull = !request.RequestUri!.Query.Contains("since=cursor-1", StringComparison.Ordinal);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                tasks = firstPull
                    ? new[] { new { change = TaskReplicaDocuments.ToChange(task), deviceId = Guid.NewGuid(), serverTimestamp = 100L } }
                    : [],
                since = "cursor-1",
                hasMore = false
            })
        };
    }
}
