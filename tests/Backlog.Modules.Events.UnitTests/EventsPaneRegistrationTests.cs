using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Events.UI;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// <c>AddEventsSurface()</c> registers the pane's state Scoped, one per window, over the handlers
/// <c>AddEventsModule()</c> registers Scoped, because they hold the task target, which is Scoped over
/// Tasks' own scoped port. The repositories, the read port and the two targets are the host's to register.
/// </summary>
public sealed class EventsPaneRegistrationTests
{
    [Fact]
    public void The_pane_resolves_per_scope_through_a_validating_container()
    {
        var services = new ServiceCollection();
        services.AddSingleton<InMemoryKnowledgeEvents>();
        services.AddSingleton<IKnowledgeEventRepository>(sp => sp.GetRequiredService<InMemoryKnowledgeEvents>());
        services.AddSingleton<IKnowledgeEventReads>(sp => sp.GetRequiredService<InMemoryKnowledgeEvents>());
        services.AddSingleton<InMemoryEventSeries>();
        services.AddSingleton<IEventSeriesRepository>(sp => sp.GetRequiredService<InMemoryEventSeries>());
        services.AddSingleton<IEventSeriesReads>(sp => sp.GetRequiredService<InMemoryEventSeries>());
        services.AddScoped<IEventTaskTarget, FakeEventTaskTarget>();
        services.AddSingleton<IEventBrainNotes, FakeEventBrainNotes>();
        services.AddEventsModule();
        services.AddEventsSurface();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var pane = first.ServiceProvider.GetRequiredService<EventsDesktopState>();

        Assert.Same(pane, first.ServiceProvider.GetRequiredService<EventsDesktopState>());
        Assert.NotSame(pane, second.ServiceProvider.GetRequiredService<EventsDesktopState>());
    }
}
