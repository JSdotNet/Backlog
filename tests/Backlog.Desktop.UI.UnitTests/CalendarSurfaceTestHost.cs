using Backlog.Modules.Calendar;
using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Calendar.UI;
using Backlog.SharedKernel.Handlers;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Calendar surface over a <see cref="TasksPaneHost"/>, the way the shell composes it
/// (local ADR 0099): the Calendar module's layers, the Tasks read port they read — a
/// <see cref="FakeCalendarTasks"/> with no tasks unless the test registered its own — the
/// writes, each sent to the fake read port registered for its layer, which answers them too —
/// window's scope — a <see cref="FakeCalendarWindowScope"/> taking every task unless the
/// test registered its own — the window's navigator a chip opens Tasks through, and the
/// Calendar's view choices. Register before the first render, because bUnit freezes the
/// container then.
/// </summary>
internal static class CalendarSurfaceTestHost
{
    public static TasksPaneHost WithCalendarSurface(this TasksPaneHost host, ICalendarViewPreferences? preferences = null)
    {
        host.Context.Services.AddCalendarModule();
        host.Context.Services.TryAddSingleton<ICalendarTaskReads>(new FakeCalendarTasks());
        host.Context.Services.AddFakeCalendarWrites();
        host.Context.Services.TryAddSingleton<ICalendarWindowScope>(new FakeCalendarWindowScope());
        host.Context.Services.TryAddScoped<ISurfaceNavigator, SurfaceNavigator>();
        host.Context.Services.AddSingleton<ICalendarViewPreferences>(preferences ?? new FakeCalendarViewPreferences());
        return host;
    }

    /// <summary>
    /// Sends each Calendar write to the fake read port registered for its layer, which answers it,
    /// in place of the module's handlers, which send Work's commands. Resolved when the layer is,
    /// so a fake registered after this call is still the one written to; with no fake there, the
    /// module's own handler answers, refusing as a host without Tasks or a roadmap does.
    /// </summary>
    public static IServiceCollection AddFakeCalendarWrites(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<StartShelfPlan.Command, Result>>(sp =>
            sp.GetService<ICalendarPlanReads>() as ICommandHandler<StartShelfPlan.Command, Result> ?? new StartShelfPlanHandler());
        services.AddScoped<ICommandHandler<MoveTaskDue.Command, Result>>(sp =>
            sp.GetService<ICalendarTaskReads>() as ICommandHandler<MoveTaskDue.Command, Result> ?? new MoveTaskDueHandler());
        services.AddScoped<ICommandHandler<SetDayHours.Command, Result>>(sp =>
            sp.GetService<ICalendarTaskReads>() as ICommandHandler<SetDayHours.Command, Result> ?? new SetDayHoursHandler());
        return services;
    }

    public static IRenderedComponent<CalendarSurface> RenderCalendarSurface(this TasksPaneHost host) =>
        host.Context.Render<CalendarSurface>();
}
