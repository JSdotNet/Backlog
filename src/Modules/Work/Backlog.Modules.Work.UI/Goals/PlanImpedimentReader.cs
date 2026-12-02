using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// The open impediments as last read, which the Tasks pane names a Blocked plan's
/// impediment by (local ADR 0035 §5; local ADR 0072 §2–§3), read in process: an impediment
/// is Work's own (local ADR 0075 §3). Kept for the pane's renders to ask without waiting:
/// read once at the start and again each time an impediment is stored, and the watchers
/// raised after each reading lands. Registered per window by <c>AddTasksSurfaces</c>; with
/// no impediment port composed, a Blocked plan reads plain Blocked.
/// </summary>
internal sealed class PlanImpedimentReader : IDisposable
{
    private readonly IImpediments? _impediments;
    private readonly Func<string, IReadOnlyCollection<Guid>, string?> _titleOf;
    private readonly Func<Action, IDisposable> _watch;
    private readonly Lock _gate = new();
    private IReadOnlyList<ImpedimentDto> _open = [];
    private int _readings;
    private event Action? Read;

    public PlanImpedimentReader(IImpediments? impediments)
    {
        _impediments = impediments;
        _titleOf = OpenTitleOf;
        _watch = WatchReadings;

        if (_impediments is null) return;

        _impediments.Changed += OnImpedimentsChanged;
        _ = RefreshAsync();
    }

    /// <summary>A reader answering from <paramref name="titleOf"/>, raising what
    /// <paramref name="watch"/> subscribes — for the pane's tests to set the answer.</summary>
    internal PlanImpedimentReader(
        Func<string, IReadOnlyCollection<Guid>, string?> titleOf,
        Func<Action, IDisposable>? watch = null)
    {
        _titleOf = titleOf ?? throw new ArgumentNullException(nameof(titleOf));
        _watch = watch ?? (_ => NoWatch.Instance);
    }

    /// <summary>The title of the first-raised open impediment holding back the plan
    /// <paramref name="planTag"/> — with or without its <c>+</c> — or one of
    /// <paramref name="entryIds"/>; null when none does.</summary>
    public string? TitleOf(string planTag, IReadOnlyCollection<Guid> entryIds)
    {
        ArgumentNullException.ThrowIfNull(planTag);
        ArgumentNullException.ThrowIfNull(entryIds);

        var title = _titleOf(planTag.TrimStart('+'), entryIds);
        return string.IsNullOrWhiteSpace(title) ? null : title.Trim();
    }

    /// <summary>Raises <paramref name="changed"/> whenever an answer may have changed, until
    /// the returned subscription is disposed. It may be raised on any thread.</summary>
    public IDisposable Watch(Action changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        return _watch(changed);
    }

    /// <summary>Reads the open impediments again; a reading that lands after a later one
    /// started is dropped, so the newest answer wins.</summary>
    internal async Task RefreshAsync()
    {
        if (_impediments is null) return;

        int reading;
        lock (_gate) reading = ++_readings;

        Result<IReadOnlyList<ImpedimentDto>> listed;
        try
        {
            listed = await _impediments.ListAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A failed reading keeps the last answer: a plan reads plain Blocked at worst.
            return;
        }

        if (listed is not Ok<IReadOnlyList<ImpedimentDto>>(var open)) return;

        lock (_gate)
        {
            if (reading != _readings) return;
            _open = open;
        }

        Read?.Invoke();
    }

    public void Dispose()
    {
        if (_impediments is not null) _impediments.Changed -= OnImpedimentsChanged;
        Read = null;
    }

    /// <summary>The first-raised open impediment holding back the plan <paramref name="plan"/>
    /// (bare tag) or one of <paramref name="entryIds"/>, by title; null when none does.</summary>
    private string? OpenTitleOf(string plan, IReadOnlyCollection<Guid> entryIds)
    {
        IReadOnlyList<ImpedimentDto> open;
        lock (_gate) open = _open;

        return open.FirstOrDefault(impediment => impediment.IsOpen && impediment.HoldsBack.Any(item => Holds(item, plan, entryIds)))?.Title;
    }

    private static bool Holds(HeldBackItemDto item, string plan, IReadOnlyCollection<Guid> entryIds) => item.Kind switch
    {
        HeldBackKind.Plan => item.PlanTag is { } tag && string.Equals(tag.TrimStart('+'), plan, StringComparison.OrdinalIgnoreCase),
        HeldBackKind.Task => item.TaskId is { } id && entryIds.Contains(id),
        _ => false,
    };

    private void OnImpedimentsChanged() => _ = RefreshAsync();

    private IDisposable WatchReadings(Action changed)
    {
        Read += changed;
        return new Subscription(() => Read -= changed);
    }

    private sealed class Subscription(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    private sealed class NoWatch : IDisposable
    {
        public static readonly NoWatch Instance = new();

        public void Dispose()
        {
        }
    }
}
