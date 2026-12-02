using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// Answers Roadmap's <see cref="IPlanningVelocitySettings"/> from the per-device
/// settings file.
/// <para>
/// A pass-through, and it exists for the boundary rather than for the logic: the
/// module may not reference infrastructure, so it asks its own port and this —
/// which may see both — reads <see cref="PlanningVelocitySettingsStore"/>. The same
/// arrangement <see cref="RoadmapPlanTagSource"/> uses for the tag picker.
/// </para>
/// <para>
/// Read per call rather than pinned at construction, so a pace changed on the
/// roadmap is what the next placement divides by — including the redraw the roadmap
/// runs straight after the change, which reads every window still sized by effort at
/// it (ADR 0013, ruling 5 as amended; local ADR 0018).
/// </para>
/// </summary>
public sealed class PlanningVelocitySource : IPlanningVelocitySettings
{
    private readonly PlanningVelocitySettingsStore _settings;

    public PlanningVelocitySource(PlanningVelocitySettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    public event Action? Changed
    {
        add => _settings.Changed += value;
        remove => _settings.Changed -= value;
    }

    public decimal Manual(string? repository = null) => _settings.StoryPointsPerWeekFor(repository);

    public PaceSource Source(string? repository = null) => _settings.SourceFor(repository);

    public string? SetManual(string? typed, string? repository = null) => _settings.Set(typed, repository);

    public string? Choose(PaceSource source, string? repository = null) => _settings.Choose(source, repository);

    public string? SetOwn(string? typed, string? repository = null) => _settings.SetOwn(typed, repository);

    /// <summary>The week the pace document carries, kept equal to the device's copy
    /// (local ADR 0019).</summary>
    public WorkingHours WorkingWeek => _settings.WorkingWeek;

    /// <summary>Through the device's <see cref="IWorkingHoursSettings.ToggleDate"/>,
    /// which the store holds; <see cref="Changed"/> follows from the store.</summary>
    public string? ToggleWorkedDay(DateOnly date) => _settings.ToggleWorkedDay(date);

    /// <summary>Through the device's <see cref="IWorkingHoursSettings.BlockDays"/>: one
    /// write and one <see cref="Changed"/> for the whole range.</summary>
    public string? BlockDays(DateOnly from, DateOnly through) => _settings.BlockDays(from, through);

    /// <summary>Through the device's <see cref="IWorkingHoursSettings.AddWorkedDay"/>.</summary>
    public string? AddWorkedDay(DateOnly date) => _settings.AddWorkedDay(date);

    /// <summary>Through the device's <see cref="IWorkingHoursSettings.RemoveDayOverride"/>.</summary>
    public string? RemoveDayOverride(DateOnly date) => _settings.RemoveDayOverride(date);
}
