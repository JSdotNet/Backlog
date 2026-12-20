using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Calendar.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarCapacity"/> (local ADR 0055 §2) from the working
/// week the Roadmap keeps (local ADR 0096), read through
/// <see cref="IPlanningVelocitySettings.WorkingWeek"/> and never written.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-planned-hours-move-no-plan</remarks>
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
