using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.UI.Components.Goals;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// The goal control as Work's own screens draw it: in process, over the goal port, with
/// no hook between them (local ADR 0075 §3). The Roadmap item editor and the Tasks pane's
/// side panel draw <see cref="For"/> while <see cref="IsOffered"/> says a goal port is
/// composed. Screens outside Work still reach the same control through the cascaded
/// <see cref="GoalControlSlot"/> <see cref="GoalControlRegistration.AddGoalControls"/>
/// builds from it.
/// </summary>
public static class WorkGoalControl
{
    /// <summary>Whether <paramref name="services"/> composes a goal port, so a screen draws
    /// no empty wrapper where goals are not composed. Goals are always on (local ADR 0035
    /// §10), so the answer never changes while the host runs.</summary>
    public static bool IsOffered(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetService<IGoals>() is not null;
    }

    /// <summary>The control for <paramref name="subject"/>.</summary>
    public static RenderFragment For(GoalSubject subject) => builder =>
    {
        builder.OpenComponent<GoalAttach>(0);
        builder.AddComponentParameter(1, nameof(GoalAttach.Subject), subject);
        // Keyed by the work, so a list that reorders keeps each control on its own item
        // rather than handing one item's read to another.
        builder.SetKey(subject);
        builder.CloseComponent();
    };
}
