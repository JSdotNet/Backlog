namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// The date the roadmap's components treat as today when their host passes none: the
/// host's <see cref="TimeProvider"/> (.devbook/architecture/adr/guidelines/0007-application-layer.md), so a test pins it with a
/// <c>FakeTimeProvider</c>, or the system clock where none is registered, as in Storybook.
/// </summary>
internal static class RoadmapToday
{
    public static DateOnly From(IServiceProvider services) =>
        DateOnly.FromDateTime((services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System).GetLocalNow().DateTime);
}
