using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Calendar.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers the Calendar's <see cref="ICalendarCapacity"/> (local ADR 0055 §2)
/// from the working week the Roadmap keeps (local ADR 0019): its Hours and its Days off, read through
/// <see cref="IPlanningVelocitySettings.WorkingWeek"/> and never written.
/// <para>
/// One way only. The Calendar's planned hours are the person's own plan; nothing here,
/// and nothing in the Calendar or in Tasks, hands them to the roadmap, so a block can never move a window
/// or change a pace.
/// </para>
/// <para>
/// <see cref="Changed"/> is the settings' own signal, which a change to the working week
/// or a day off raises.
/// </para>
/// </summary>
public sealed class RoadmapCalendarCapacity : ICalendarCapacity, IDisposable
{
    private readonly IPlanningVelocitySettings _settings;

    public RoadmapCalendarCapacity(IPlanningVelocitySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _settings = settings;
        _settings.Changed += OnSettingsChanged;
    }

    public event Action? Changed;

    public decimal HoursOn(DateOnly day) =>
        Math.Round(ExactDuration.Hours(_settings.WorkingWeek.WorkedOn(day)), 2, MidpointRounding.AwayFromZero);

    private void OnSettingsChanged() => Changed?.Invoke();

    public void Dispose() => _settings.Changed -= OnSettingsChanged;
}
