using System.Text.Json;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// Runs each <see cref="DurableAttribute"/> handler on its outbox rows after their commands commit:
/// woken through <see cref="OutboxWake"/> when one does, and by its own timer when a retried row
/// falls due. Each run gets a scope of its own and no unit of work. A host with no durable handler
/// starts nothing and never touches the table.
/// </summary>
/// <remarks>
/// A plain object, not an <c>IHostedService</c>: the MAUI head has no generic host, so each head
/// starts it with <see cref="Start"/>, as it starts its other workers.
/// Decision: local ADR 0086 §6
/// </remarks>
public sealed partial class OutboxDispatcher : IAsyncDisposable, IDisposable
{
    /// <summary>How long a handler may run before it is cancelled.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>How long no other dispatcher may claim a row; longer than <see cref="Timeout"/>.</summary>
    internal static readonly TimeSpan Lease = 2 * Timeout;

    private readonly DurableHandler[] _handlers;
    private readonly OutboxWriter _outbox;
    private readonly OutboxWake _wake;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger? _logger;
    private readonly CancellationTokenSource _stop = new();
    private int _started;

    /// <param name="handlers">The durable handlers the host registered.</param>
    /// <param name="outbox">Where their rows are kept.</param>
    /// <param name="wake">What a commit with a row signals.</param>
    /// <param name="scopes">A scope per run, so a handler resolves as it does in a command.</param>
    /// <param name="clock">When a retried row falls due; the system's when null.</param>
    /// <param name="logger">Where a failed run is reported.</param>
    public OutboxDispatcher(
        IEnumerable<DurableHandler> handlers,
        OutboxWriter outbox,
        OutboxWake wake,
        IServiceScopeFactory scopes,
        TimeProvider? clock = null,
        ILogger<OutboxDispatcher>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(outbox);
        ArgumentNullException.ThrowIfNull(wake);
        ArgumentNullException.ThrowIfNull(scopes);

        _handlers = [.. handlers];
        _outbox = outbox;
        _wake = wake;
        _scopes = scopes;
        _clock = clock ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>Told when the run begins to wait, with when the next row falls due, or null for none:
    /// a test's signal that its clock may now be moved.</summary>
    internal Action<DateTimeOffset?>? Waiting { get; set; }

    /// <summary>The background run, for a test to wait on; complete when none was started. It never faults.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Starts the run, once; nothing when no durable handler is registered.</summary>
    public void Start()
    {
        if (_handlers.Length == 0 || Interlocked.Exchange(ref _started, 1) == 1) return;

        var stopping = _stop.Token;
        Completion = Task.Run(() => RunAsync(stopping), CancellationToken.None);
    }

    /// <summary>Stops the run and waits for it to let go of the file.</summary>
    public async ValueTask DisposeAsync()
    {
        Stop();
        await Completion.ConfigureAwait(false);
    }

    /// <summary>Stops the run without waiting for it: a container disposed synchronously cannot wait,
    /// and the run ends at its next statement.</summary>
    public void Dispose() => Stop();

    // Never disposed: a source with no timer holds nothing, and a second stop is a no-op.
    private void Stop() => _stop.Cancel();

    private async Task RunAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            DateTimeOffset? next = null;
            try
            {
                foreach (var handler in _handlers)
                {
                    // Drain every due row of this handler before the next one's.
                    while (await DispatchNextAsync(handler, stopping).ConfigureAwait(false))
                    {
                    }
                }

                next = await _outbox.NextDueAsync(_handlers.Select(handler => handler.Implementation), stopping).ConfigureAwait(false);
            }
            catch (Exception exception) when (!stopping.IsCancellationRequested)
            {
                // The file is away or locked; the next wake or a short timer tries again.
                if (_logger is not null) LogRunFailed(_logger, exception);
                next = _clock.GetUtcNow() + TimeSpan.FromSeconds(5);
            }
            catch (Exception) when (stopping.IsCancellationRequested)
            {
                return; // The host stops.
            }

            await WaitAsync(next, stopping).ConfigureAwait(false);
        }
    }

    // Until a commit wakes the dispatcher, or the next row falls due.
    private async Task WaitAsync(DateTimeOffset? next, CancellationToken stopping)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var woken = _wake.WaitAsync(waiting.Token);
        var due = next is { } at
            ? Task.Delay(Max(at - _clock.GetUtcNow(), TimeSpan.Zero), _clock, waiting.Token)
            : Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, _clock, waiting.Token);
        Waiting?.Invoke(next);

        try
        {
            await Task.WhenAny(woken, due).ConfigureAwait(false);
        }
        finally
        {
            await waiting.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(woken, due).ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).ConfigureAwait(false);
        }
    }

    /// <summary>Claims and runs the handler's next due row.</summary>
    /// <returns>True when a row completed, so the next may be due at once.</returns>
    internal async Task<bool> DispatchNextAsync(DurableHandler handler, CancellationToken cancellationToken)
    {
        if (await _outbox.ClaimAsync(handler.Implementation, Lease, cancellationToken).ConfigureAwait(false) is not { } message)
        {
            return false;
        }

        if (await HandleAsync(handler, message, cancellationToken).ConfigureAwait(false) is not { } error)
        {
            await _outbox.CompleteAsync(message, cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (!await _outbox.RetryAsync(message, error, cancellationToken).ConfigureAwait(false) && _logger is not null)
        {
            LogGaveUp(_logger, handler.Implementation.Name, message.Id, error);
        }

        return false;
    }

    // The error's code, or null when the handler succeeded.
    private async Task<string?> HandleAsync(DurableHandler handler, OutboxMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var domainEvent = (IDomainEvent)JsonSerializer.Deserialize(message.Payload, handler.Event)!;
            var instance = scope.ServiceProvider.GetServices(handler.Service)
                .Cast<IDomainEventHandler>()
                .Single(service => service.GetType() == handler.Implementation);
            return await instance.Handle(domainEvent, timeout.Token).ConfigureAwait(false) is Failure refused
                ? refused.Error.Code
                : null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (_logger is not null) LogRunFailed(_logger, exception);
            return exception.GetType().Name;
        }
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;

    [LoggerMessage(Level = LogLevel.Warning, Message = "A durable event handler's run failed; its row is tried again")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Handler} gave up outbox row {Row} after its last attempt: {Error}")]
    private static partial void LogGaveUp(ILogger logger, string handler, long row, string error);
}
