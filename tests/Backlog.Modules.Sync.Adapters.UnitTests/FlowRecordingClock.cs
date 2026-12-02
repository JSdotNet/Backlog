using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// A fake clock that records, for each timer created on it, whether the execution
/// context's flow was suppressed at the time.
/// <para>
/// What a worker's timer must not take is its creator's execution context: one created
/// on a writer's call would run every cycle after in that writer's change set (local
/// ADR 0071 §2) and self-write mark. <see cref="FakeTimeProvider"/> fires its callbacks
/// on the thread that advances it, so a cycle's own context cannot show the leak; the
/// flow at creation can.
/// </para>
/// </summary>
internal sealed class FlowRecordingClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly List<bool> _created = [];

    /// <summary>One entry per timer created, in order: true where the flow was
    /// suppressed.</summary>
    public IReadOnlyList<bool> Created
    {
        get
        {
            lock (_created) return [.. _created];
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_created) _created.Add(ExecutionContext.IsFlowSuppressed());
        return base.CreateTimer(callback, state, dueTime, period);
    }
}
