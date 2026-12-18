using Backlog.UI.Components.Goals;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// Cascades the goal control to the screens outside Work: the pull requests pane, and the
/// shared library's plan shelf and work links.
/// </summary>
/// <remarks>
/// Feature: .devbook/domain/work/features.goals.md#attaching-work-to-a-goal
/// A root-level cascading value because those screens cannot reference Work and ask only for a
/// <see cref="GoalControlSlot"/>; Work's own screens draw <see cref="WorkGoalControl"/> (local ADR 0075 §3).
/// Offered only while a goal port is composed, so a host without goals draws no empty wrapper.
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
