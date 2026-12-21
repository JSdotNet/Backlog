using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The one <see cref="ITaskChangeSignal"/>: an event and an asynchronous-local
/// depth counter.
/// <para>
/// A counter so suppressions nest, the merge's inside a page-wide one. <see cref="AsyncLocal{T}"/>
/// so the scope follows the awaiting flow: a UI save on its own thread meanwhile is not suppressed.
/// </para>
/// </summary>
public sealed class TaskChangeSignal : ITaskChangeSignal
{
    private readonly AsyncLocal<int> _suppressed = new();

    public event Action? Changed;

    public void Raise()
    {
        if (_suppressed.Value > 0) return;

        UnitOfWork.AfterCommit(() => Changed?.Invoke());
    }

    public IDisposable Suppress()
    {
        _suppressed.Value++;

        return new Scope(this);
    }

    private sealed class Scope(TaskChangeSignal signal) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            signal._suppressed.Value--;
        }
    }
}
