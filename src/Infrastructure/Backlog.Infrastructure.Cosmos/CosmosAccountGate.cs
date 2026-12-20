using System.Diagnostics;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Backlog.Infrastructure.Cosmos;

/// <summary>
/// Whether the account has answered yet, asked once for every adapter and waited on
/// for at most <see cref="CosmosOptions.ReadinessTimeoutSeconds"/>; past that a request
/// is the coded 503 while the shared probe carries on. A failed probe is never cached,
/// and once the account has answered the gate stays open for the life of the process.
/// </summary>
/// <remarks>
/// The SDK's first account read ignores the request timeout and the caller's token, so
/// against an emulator port that never answers every request would wait a minute or more.
/// </remarks>
public sealed partial class CosmosAccountGate(
    IServiceProvider services,
    IOptions<CosmosOptions> options,
    TimeProvider time,
    ILogger<CosmosAccountGate> log)
{
    private readonly Lock _sync = new();
    private Task<bool>? _probe;
    private volatile bool _reached;

    /// <summary>Returns once the account has answered, or throws the failure
    /// <paramref name="unavailable"/> makes — the adapter's own, in its own
    /// words — once the budget has passed without it. The failure is the
    /// caller's because what a missing store means is the caller's: this project
    /// knows the account, not the port the adapter answers.</summary>
    public async ValueTask WaitUntilReachable(Func<Exception?, Exception> unavailable, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unavailable);

        if (_reached)
        {
            return;
        }

        bool reached;

        try
        {
            reached = await Probe()
                .WaitAsync(TimeSpan.FromSeconds(options.Value.ReadinessTimeoutSeconds), time, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException budget)
        {
            throw unavailable(budget);
        }

        if (!reached)
        {
            throw unavailable(null);
        }
    }

    private Task<bool> Probe()
    {
        lock (_sync)
        {
            // A finished probe that did not reach the account is spent; one
            // still running is shared.
            if (_probe is null || _probe is { IsCompleted: true, Result: false })
            {
                // The probe outlives the request that started it and serves
                // every request after it, so it must not report itself as a
                // child of that one — and the client it builds starts a
                // background refresh that would inherit the same parent. See
                // CosmosContainerHandle.
                var ambient = Activity.Current;
                Activity.Current = null;

                try
                {
                    _probe = ReadAccount();
                }
                finally
                {
                    Activity.Current = ambient;
                }
            }

            return _probe;
        }
    }

    /// <summary>Answers rather than throws: a probe that failed after every
    /// waiting request gave up on it has nobody left to observe its exception,
    /// so the failure is logged here and the result says the rest.</summary>
    private async Task<bool> ReadAccount()
    {
        try
        {
            await services.GetRequiredService<CosmosClient>().ReadAccountAsync().ConfigureAwait(false);
            _reached = true;
            return true;
        }
        catch (Exception failure)
        {
            // Logged here because the request that started the probe has
            // usually been answered by now, and its 503 only knows the budget
            // ran out — not why.
            AccountUnreachable(log, failure);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Cosmos account did not answer; the next request will ask again.")]
    private static partial void AccountUnreachable(ILogger logger, Exception failure);
}
