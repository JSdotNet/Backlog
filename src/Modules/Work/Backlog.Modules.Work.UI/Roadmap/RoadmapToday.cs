namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// The date the roadmap's components treat as today when their host passes none: the
/// host's <see cref="TimeProvider"/> (.devbook/architecture/adr/guidelines/0007-application-layer.md), so a test pins it with a
/// <c>FakeTimeProvider</c>, or the system clock where none is registered, as in Storybook.
/// </summary>
internal static class RoadmapToday
{
    public static DateOnly From(IServiceProvider services) => From(ClockOf(services));

    public static DateOnly From(TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>The clock itself, for a component that reads today again on a redraw.</summary>
    public static TimeProvider ClockOf(IServiceProvider services) =>
        services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
}
