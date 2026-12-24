using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A clock whose timers are due at once, recording how long each was asked to wait.</summary>
internal sealed class PauselessClock(DateTimeOffset now) : FakeTimeProvider(now)
{
    public List<TimeSpan> Pauses { get; } = [];

    /// <summary>Asked at the start of each pause, with how many there have been.</summary>
    public Action<int>? OnPause { get; set; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Pauses.Add(dueTime);
        OnPause?.Invoke(Pauses.Count);
        return base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
