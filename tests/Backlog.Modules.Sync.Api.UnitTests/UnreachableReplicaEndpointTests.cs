using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// A Cosmos account that is configured but does not answer, and how long the
/// service takes to say so.
/// <para>
/// The shape is the one a local run has with Docker Desktop down: the AppHost's
/// proxy still owns the emulator's port and accepts the connection, and nothing
/// behind it ever replies. The SDK's first call reads the account (<c>GET /</c>)
/// with timeouts of 5, 10 and 20 seconds and no regard for the request's
/// cancellation, so a registration used to hang for a minute or more — long
/// past the desktop's own 10-second attempt timeout, which then reported "the
/// sync service did not answer in time" instead of the coded 503 the client
/// branches on.
/// </para>
/// </summary>
public sealed class UnreachableReplicaEndpointTests : IDisposable
{
    /// <summary>Well inside the desktop's 10-second attempt timeout: the most the
    /// readiness budget may be for its 503 to reach the desktop in time.</summary>
    private static readonly TimeSpan Promptly = TimeSpan.FromSeconds(6);

    /// <summary>When a wait that should end is called hung: under the 35 seconds the SDK's own
    /// timeouts add up to, so a request that sat those out fails.</summary>
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    private static readonly string PlaceholderKey = Convert.ToBase64String(new byte[64]);

    private readonly TcpListener _silentAccount = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _held = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly ReadinessClock _clock = new(TimeSpan.FromSeconds(new CosmosOptions().ReadinessTimeoutSeconds));
    private readonly SyncServiceFactory _service;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public UnreachableReplicaEndpointTests()
    {
        _silentAccount.Start();
        _ = AcceptAndSayNothing();

        var port = ((IPEndPoint)_silentAccount.LocalEndpoint).Port;

        _service = new SyncServiceFactory
        {
            Configuration = (
                "ConnectionStrings:backlog",
                $"AccountEndpoint=https://127.0.0.1:{port}/;AccountKey={PlaceholderKey};"),
            TestServices = services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock)),
        };
    }

    public void Dispose()
    {
        _stop.Cancel();
        _silentAccount.Stop();

        lock (_held)
        {
            foreach (var connection in _held)
            {
                connection.Dispose();
            }
        }

        _service.Dispose();
        _stop.Dispose();
    }

    [Fact]
    public async Task Registering_against_an_account_that_does_not_answer_is_a_prompt_503()
    {
        var client = _service.CreateClient();

        var response = await RegisterOnceTheBudgetPasses(client, "Study desktop");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(
            SyncErrorCodes.ReplicaUnavailable,
            (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
    }

    /// <summary>The account read that made the first caller wait is still in
    /// flight for the second; the second must not wait for it either.</summary>
    [Fact]
    public async Task A_second_caller_while_the_account_is_still_silent_is_turned_away_as_promptly()
    {
        var client = _service.CreateClient();

        await RegisterOnceTheBudgetPasses(client, "First");
        var response = await RegisterOnceTheBudgetPasses(client, "Second");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    /// <summary>Registers, and moves the service's clock on by the readiness budget and no
    /// further once the request is waiting on it: a gate that waits for longer than that
    /// never answers.</summary>
    private async Task<HttpResponseMessage> RegisterOnceTheBudgetPasses(HttpClient client, string name)
    {
        var budget = _clock.Budget;
        Assert.True(budget < Promptly, $"The readiness budget is {budget.TotalSeconds:0.0} s.");

        var answer = client.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.RegisterDevice), await client.EnrolmentRequest(name), Cancellation);

        Assert.True(await _clock.BudgetWaits.WaitAsync(HangGuard, Cancellation), "The request never waited on the readiness budget.");
        _clock.Advance(budget);

        return await answer.WaitAsync(HangGuard, Cancellation);
    }

    /// <summary>Accepts every connection and holds it open without a byte —
    /// the proxy with nothing behind it.</summary>
    private async Task AcceptAndSayNothing()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var connection = await _silentAccount.AcceptTcpClientAsync(_stop.Token);

                lock (_held)
                {
                    _held.Add(connection);
                }
            }
        }
        catch (Exception stopped) when (stopped is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The listener was stopped with the test.
        }
    }

    /// <summary>A stopped clock that says when something starts waiting for exactly the
    /// readiness budget, so the test moves it only once the wait has its timer.</summary>
    private sealed class ReadinessClock(TimeSpan budget) : FakeTimeProvider
    {
        public TimeSpan Budget => budget;

        /// <summary>Released once per wait started.</summary>
        public SemaphoreSlim BudgetWaits { get; } = new(0);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime == budget) BudgetWaits.Release();

            return timer;
        }
    }
}
