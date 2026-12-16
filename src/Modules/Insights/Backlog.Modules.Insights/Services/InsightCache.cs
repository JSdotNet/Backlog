using System.Collections.Concurrent;

namespace Backlog.Modules.Insights.Services;

/// <summary>
/// What the Insights view has already asked a provider, for as long as it stays open.
/// </summary>
/// <remarks>
/// Stores the <see cref="Task{TResult}"/> so parts asking at once join one call, run under
/// a token the entry owns and cancelled only when its last caller left. No expiry; a
/// refresh drops it, and a failed task is evicted rather than kept.
/// </remarks>
internal sealed class InsightCache
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    internal async Task<T> GetOrAddAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var entry = _entries.GetOrAdd(key, _ => new Entry(async token => await factory(token).ConfigureAwait(false)));

            // An entry whose last waiter left between our lookup and our join is
            // already cancelled and on its way out; it is nobody's answer, so take
            // it out ourselves and start over on a fresh one.
            if (!entry.TryJoin(out var call))
            {
                Evict(key, entry);
                continue;
            }

            try
            {
                return (T)(await call.WaitAsync(cancellationToken).ConfigureAwait(false))!;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // This caller gave up; the call itself is still good for whoever else
                // is waiting on it, so it stays. Leaving, below, is what stops it if
                // nobody is.
                throw;
            }
            catch
            {
                Evict(key, entry);
                throw;
            }
            finally
            {
                if (entry.Leave())
                {
                    Evict(key, entry);
                }
            }
        }
    }

    /// <summary>Forgets every entry whose key starts with this prefix, which is
    /// how one part refreshes without discarding the others' work.</summary>
    internal void Invalidate(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);

        foreach (var key in _entries.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
        {
            _ = _entries.TryRemove(key, out _);
        }
    }

    internal void Clear() => _entries.Clear();

    /// <summary>Forgets the one entry under exactly this key.</summary>
    internal void Forget(string key) => _entries.TryRemove(key, out _);

    /// <summary>Evicts by identity, so a retry that has already replaced this entry
    /// is not thrown away by a slower failure arriving after it.</summary>
    private void Evict(string key, Entry entry) =>
        _ = ((ICollection<KeyValuePair<string, Entry>>)_entries).Remove(new KeyValuePair<string, Entry>(key, entry));

    /// <summary>
    /// One shared call and the count of callers waiting on it. The call starts on the
    /// first join, under a token this entry owns, and is cancelled when the last
    /// waiter leaves before it has finished — after which the entry admits nobody, so
    /// a joiner arriving in that window is turned away to a fresh one rather than
    /// handed the cancelled task.
    /// </summary>
    private sealed class Entry
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _source = new();
        private readonly Lazy<Task<object?>> _task;
        private int _waiters;
        private bool _closed;

        public Entry(Func<CancellationToken, Task<object?>> call)
        {
            // Started lazily rather than in the constructor, because GetOrAdd may build
            // an entry that loses the race to another thread's and is never joined.
            // A Lazy rather than a null check under the gate, so the call's own
            // synchronous prefix runs outside the lock.
            _task = new Lazy<Task<object?>>(() => call(_source.Token));
        }

        public bool TryJoin(out Task<object?> task)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    task = null!;
                    return false;
                }

                _waiters++;
            }

            task = _task.Value;
            return true;
        }

        /// <summary>Leaves the call; true when this was the last waiter on a call still
        /// in flight, which the leaver must then evict — the cancellation has already
        /// been requested by the time this returns.</summary>
        public bool Leave()
        {
            lock (_gate)
            {
                _waiters--;

                if (_waiters > 0 || (_task.IsValueCreated && _task.Value.IsCompleted))
                {
                    return false;
                }

                _closed = true;
            }

            _source.Cancel();
            return true;
        }
    }
}
