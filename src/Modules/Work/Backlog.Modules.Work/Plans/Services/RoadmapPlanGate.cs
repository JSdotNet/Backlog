namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// One writer of the plan at a time, from its load to its save: every command that loads and
/// saves the plan enters here first, and so does a plan pulled from another device.
/// <para>
/// The plan is saved whole, so two overlapping writers lose the first one's edit. A singleton,
/// because the writers resolve in different scopes; it guards this process only.
/// </para>
/// </summary>
public sealed class RoadmapPlanGate
{
    // Never disposed: it lives as long as the host, and no wait handle is ever asked of it.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Waits until no other writer holds the plan, then holds it until the
    /// returned handle is disposed. Not re-entrant: a writer never calls another.</summary>
    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Held(_gate);
    }

    private sealed class Held(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) gate.Release();
        }
    }
}
