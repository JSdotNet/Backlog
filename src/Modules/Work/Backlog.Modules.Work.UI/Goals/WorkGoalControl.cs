using Backlog.Modules.Work.Contracts.Goals;
using Backlog.SharedKernel.Handlers;
using Backlog.UI.Components.Goals;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// The goal control as Work's own screens draw it: in process, over the goal handlers, with
/// no hook between them (local ADR 0097 §1). The Roadmap item editor and the Tasks pane's
/// side panel draw <see cref="For"/> while <see cref="IsOffered"/> says the goals are
/// composed. Screens outside Work still reach the same control through the cascaded
/// <see cref="GoalControlSlot"/> <see cref="GoalControlRegistration.AddGoalControls"/>
/// builds from it.
/// </summary>
public static class WorkGoalControl
{
    /// <summary>Whether <paramref name="services"/> composes the goals — the <c>ListGoals</c>
    /// handler — so a screen draws no empty wrapper where goals are not composed. Goals are always
    /// on (local ADR 0097 §9), so the answer never changes while the host runs.</summary>
    public static bool IsOffered(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return Composes<IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>>(services);
    }

    /// <summary>Whether <paramref name="services"/> registers <typeparamref name="T"/>, asked
    /// without building it where the container can tell.</summary>
    internal static bool Composes<T>(IServiceProvider services) where T : class =>
        services.GetService<IServiceProviderIsService>() is { } registry
            ? registry.IsService(typeof(T))
            : services.GetService<T>() is not null;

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
