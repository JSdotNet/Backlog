using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.SharedKernel.Handlers;

/// <summary>
/// The work of one command: every write it makes commits together, or none does. It is current on
/// the flow that created it, from its constructor on, until it commits or is disposed; a command
/// started inside it joins it, and disposing it without <see cref="CommitAsync"/> rolls it back.
/// </summary>
/// <remarks>
/// Ambient, as <c>ChangeContext</c> is, because the stores a command writes through are shared by
/// every flow and carry no per-command state. Start background work under <c>ChangeContext.Detach</c>,
/// so it does not inherit the unit of work.
/// Decision: local ADR 0086 §5
/// </remarks>
public abstract partial class UnitOfWork : IAsyncDisposable
{
    private const int Attempts = 3;

    private static readonly AsyncLocal<UnitOfWork?> s_current = new();

    private readonly Lock _gate = new();
    private readonly List<AfterCommitWork> _afterCommit = [];
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;
    private State _state;

    /// <summary>Makes this unit of work current on the creating flow.</summary>
    /// <param name="logger">Where an after-commit write that kept failing is reported; nowhere when null.</param>
    /// <param name="clock">Times the pause between an after-commit write's tries; the system's when null.</param>
    protected UnitOfWork(ILogger? logger = null, TimeProvider? clock = null)
    {
        _logger = logger ?? NullLogger.Instance;
        _clock = clock ?? TimeProvider.System;
        s_current.Value = this;
    }

    /// <summary>The unit of work open on this flow, or null when none is: none was begun, or the one
    /// begun has committed or rolled back.</summary>
    public static UnitOfWork? Current => s_current.Value is { IsOpen: true } work ? work : null;

    /// <summary>Whether this unit of work still takes writes: neither committed nor rolled back.</summary>
    public bool IsOpen => _state == State.Open;

    /// <summary>The aggregates the command wrote through a store that tracks them, in the order it
    /// first wrote each.</summary>
    public TrackedAggregates Tracked { get; } = new();

    /// <summary>Records that the command wrote <paramref name="kind"/> <paramref name="id"/>; nothing
    /// when no unit of work is current.</summary>
    /// <param name="kind">The aggregate's kind, as its store names it, such as <c>task</c>.</param>
    /// <param name="id">The aggregate's id.</param>
    public static void Track(string kind, string id) => Current?.Tracked.Add(kind, id);

    /// <summary>
    /// Runs <paramref name="announce"/> once the current unit of work commits, after the writes queued
    /// before it, once and never when it rolls back; at once when none is current. For a change
    /// signal: a listener that reads on hearing it must find the write committed.
    /// </summary>
    /// <param name="announce">What to run. Queued, an exception it throws is logged and does not undo
    /// the commit; run at once, it reaches the caller.</param>
    public static void AfterCommit(Action announce)
    {
        ArgumentNullException.ThrowIfNull(announce);

        if (Current is { } work)
        {
            work.Queue(new AfterCommitWork(_ =>
            {
                announce();
                return Task.CompletedTask;
            }, Retried: false));
            return;
        }

        announce();
    }

    /// <summary>
    /// Writes <paramref name="write"/> once the current unit of work commits, in the order asked, each
    /// tried up to three times; at once, with the same tries, when none is current. For a store that
    /// cannot join the transaction, such as a Brain note or <c>devbook.db</c>: so the write is
    /// idempotent.
    /// </summary>
    /// <param name="write">The write, given the token it may honour.</param>
    /// <param name="cancellationToken">Cancels a write made at once; a queued write runs to its end, as the commit does.</param>
    /// <returns>Completes when the write is queued, or when the write made at once is done.</returns>
    public static Task AfterCommitAsync(Func<CancellationToken, Task> write, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);

        if (Current is { } work)
        {
            work.Queue(new AfterCommitWork(write, Retried: true));
            return Task.CompletedTask;
        }

        return RetriedAsync(write, TimeProvider.System, cancellationToken);
    }

    /// <summary>
    /// Commits every write of the command, then runs what <see cref="AfterCommit"/> and
    /// <see cref="AfterCommitAsync"/> queued, in order. A commit that throws leaves the unit of work
    /// open, so disposing it rolls back.
    /// </summary>
    /// <param name="cancellationToken">Unused once the commit starts: the command's writes are done,
    /// and neither the commit nor what follows it may stop half way.</param>
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_state != State.Open) throw new InvalidOperationException("The unit of work has already committed or rolled back.");

        // Not cancellable: cancelling now would discard writes after the handler answered that
        // they were made, or skip the signals that announce them.
        await CommitCoreAsync(CancellationToken.None).ConfigureAwait(false);
        _state = State.Committed;

        List<AfterCommitWork> queued;
        lock (_gate)
        {
            queued = [.. _afterCommit];
            _afterCommit.Clear();
        }

        foreach (var work in queued)
        {
            try
            {
                if (work.Retried) await RetriedAsync(work.Run, _clock, CancellationToken.None).ConfigureAwait(false);
                else await work.Run(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                AfterCommitFailed(_logger, exception);
            }
        }
    }

    /// <summary>Rolls back a unit of work that did not commit, and lets go of what it holds.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_state == State.Open)
        {
            _state = State.RolledBack;
            lock (_gate) _afterCommit.Clear();
            await RollbackCoreAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Makes the command's writes durable and lets go of the connection; called once.</summary>
    /// <param name="cancellationToken">Always <see cref="CancellationToken.None"/>.</param>
    protected abstract Task CommitCoreAsync(CancellationToken cancellationToken);

    /// <summary>Takes back every write of the command and lets go of the connection; called once.</summary>
    protected abstract ValueTask RollbackCoreAsync();

    private void Queue(AfterCommitWork work)
    {
        lock (_gate) _afterCommit.Add(work);
    }

    private static async Task RetriedAsync(Func<CancellationToken, Task> write, TimeProvider clock, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await write(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception) when (attempt < Attempts && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), clock, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A write or a signal after the commit failed")]
    private static partial void AfterCommitFailed(ILogger logger, Exception exception);

    /// <summary>What runs after the commit; a write is tried again, a signal runs once.</summary>
    private sealed record AfterCommitWork(Func<CancellationToken, Task> Run, bool Retried);

    private enum State
    {
        Open,
        Committed,
        RolledBack,
    }
}

/// <summary>Begins the unit of work of one command, for the pipeline's unit-of-work step. A host
/// without one registered runs each write on its own.</summary>
public interface IUnitOfWorkFactory
{
    /// <summary>A new unit of work, current on the calling flow from now on.</summary>
    UnitOfWork Begin();
}

/// <summary>An aggregate a command wrote: its kind, as its store names it, and its id.</summary>
/// <param name="Kind">Such as <c>task</c> or <c>inbox-item</c>.</param>
/// <param name="Id">The aggregate's id.</param>
public sealed record TrackedAggregate(string Kind, string Id);

/// <summary>What a command touched: each aggregate once, in the order it was first written. The seam
/// the events step reads the raised events through (local ADR 0086 §6).</summary>
public sealed class TrackedAggregates : IReadOnlyCollection<TrackedAggregate>
{
    private readonly Lock _gate = new();
    private readonly List<TrackedAggregate> _order = [];
    private readonly HashSet<TrackedAggregate> _seen = [];

    public int Count
    {
        get
        {
            lock (_gate) return _order.Count;
        }
    }

    /// <summary>Records <paramref name="kind"/> <paramref name="id"/>, once however often it is written.</summary>
    public void Add(string kind, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        var aggregate = new TrackedAggregate(kind, id);
        lock (_gate)
        {
            if (_seen.Add(aggregate)) _order.Add(aggregate);
        }
    }

    public IEnumerator<TrackedAggregate> GetEnumerator()
    {
        lock (_gate) return _order.ToList().GetEnumerator();
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Keeps a command out of the pipeline's unit of work: each write its handler makes commits on its
/// own, because the handler calls a model or another system, or writes a file, between its writes,
/// and none of that may run inside the transaction (local ADR 0086 §5). Sent from inside another
/// command's unit of work, it still joins that one.
/// </summary>
/// <param name="reason">Why the handler cannot run in one transaction.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class OutsideUnitOfWorkAttribute(string reason) : Attribute
{
    /// <summary>Why the handler cannot run in one transaction.</summary>
    public string Reason { get; } = reason;
}
