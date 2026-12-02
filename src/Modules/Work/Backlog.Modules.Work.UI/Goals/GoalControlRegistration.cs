using Backlog.UI.Components.Goals;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// Cascades the goal control to the screens outside Work
/// (<c>.devbook/domain/work/features.goals.md#attaching-work-to-a-goal</c>): the pull
/// requests pane, and the shared library's plan shelf and work links.
/// </summary>
/// <remarks>
/// A root-level cascading value rather than a parameter threaded through each screen:
/// those places are in the shared library and in screens that do not reference Work, and
/// each of them asks only for a <see cref="GoalControlSlot"/>. Work's own screens draw
/// <see cref="WorkGoalControl"/> in process instead (local ADR 0075 §3). The slot is
/// offered while a goal port is composed, so a host without goals draws no empty wrapper.
/// Goals are always on (local ADR 0035 §10), so nothing changes whether it is offered
/// while the host runs.
/// </remarks>
public static class GoalControlRegistration
{
    public static IServiceCollection AddGoalControls(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCascadingValue(provider =>
        {
            var composed = WorkGoalControl.IsOffered(provider);
            return new GoalControlSlot(WorkGoalControl.For, isOffered: () => composed);
        });

        return services;
    }
}
