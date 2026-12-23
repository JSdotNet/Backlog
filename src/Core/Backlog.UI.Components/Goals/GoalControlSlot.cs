using Microsoft.AspNetCore.Components;

namespace Backlog.UI.Components.Goals;

/// <summary>
/// The hook a host cascades to draw the goal control for one <see cref="GoalSubject"/>
/// outside Work's own screens (local ADR 0097 §1); with none cascaded, no control.
/// </summary>
/// <remarks>A place that wraps the control asks <see cref="IsOffered"/> first and
/// <see cref="Watch"/>es the slot, so it never draws an empty wrapper.</remarks>
/// <param name="render">The control for one subject.</param>
/// <param name="isOffered">Whether the control is offered now. Unset, it always is.</param>
/// <param name="watch">Subscribes a callback raised when <paramref name="isOffered"/> may
/// have changed, and returns the subscription. Unset, nothing is ever raised.</param>
public sealed class GoalControlSlot(
    RenderFragment<GoalSubject> render,
    Func<bool>? isOffered = null,
    Func<Action, IDisposable>? watch = null)
{
    /// <summary>The control for one subject.</summary>
    public RenderFragment<GoalSubject> Render { get; } = render ?? throw new ArgumentNullException(nameof(render));

    /// <summary>Whether the host offers goals at all right now.</summary>
    public bool IsOffered => isOffered?.Invoke() ?? true;

    /// <summary>Raises <paramref name="changed"/> whenever <see cref="IsOffered"/> may have
    /// changed, until the returned subscription is disposed. It may be raised on any thread.</summary>
    public IDisposable Watch(Action changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        return watch?.Invoke(changed) ?? NoWatch.Instance;
    }

    private sealed class NoWatch : IDisposable
    {
        public static readonly NoWatch Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// One component's watch on the <see cref="GoalControlSlot"/> cascaded to it: follows the
/// slot it is handed, raises the component's re-render when the slot's offer changes, and
/// lets go when the component is disposed.
/// </summary>
public sealed class GoalSlotWatch(Action changed) : IDisposable
{
    private GoalControlSlot? _slot;
    private IDisposable? _subscription;

    /// <summary>Watches <paramref name="slot"/>; a different slot than last time replaces
    /// the subscription, the same one keeps it.</summary>
    public void Follow(GoalControlSlot? slot)
    {
        if (ReferenceEquals(slot, _slot)) return;

        _subscription?.Dispose();
        _slot = slot;
        _subscription = slot?.Watch(changed);
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
        _slot = null;
    }
}
