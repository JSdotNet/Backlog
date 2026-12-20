using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// Answers Work's <see cref="IRoadmapViewPreferences"/> from the device's
/// <see cref="ShellNavigationStore"/>; per device and never synced (local ADR 0096 §11).
/// Without such a store the choice is held for this instance's life, starting with the
/// switch on and no band folded.
/// </summary>
public sealed class RoadmapViewPreferences : IRoadmapViewPreferences
{
    private readonly ShellNavigationStore? _store;
    private bool _hoursShown = true;
    private bool _completedShown = true;
    private IReadOnlyCollection<string> _collapsedGroups = [];

    public RoadmapViewPreferences(ShellNavigationStore? store)
    {
        _store = store;
    }

    public bool HoursShown => _store?.RoadmapHoursShown ?? _hoursShown;

    public void SetHoursShown(bool shown)
    {
        if (_store is null)
        {
            _hoursShown = shown;
            return;
        }

        _store.SetRoadmapHoursShown(shown);
    }

    public bool CompletedShown => _store?.RoadmapCompletedShown ?? _completedShown;

    public void SetCompletedShown(bool shown)
    {
        if (_store is null)
        {
            _completedShown = shown;
            return;
        }

        _store.SetRoadmapCompletedShown(shown);
    }

    public IReadOnlyCollection<string> CollapsedGroups => _store?.RoadmapCollapsedGroups ?? _collapsedGroups;

    public void SetCollapsedGroups(IReadOnlyCollection<string> collapsed)
    {
        if (_store is null)
        {
            _collapsedGroups = [.. collapsed];
            return;
        }

        _store.SetRoadmapCollapsedGroups(collapsed);
    }
}
