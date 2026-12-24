using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// <c>AddEventsModule()</c>, the module's one registration point (guideline ADR 0004), resolved
/// through a real container. The repositories are the host's to register, so the module adds
/// only what it would otherwise lack — the clock — and what it publishes: the use case the
/// Inbox's To Event route reaches Events through, and the events read use case.
/// </summary>
public sealed class EventsModuleRegistrationTests
{
    [Fact]
    public void The_module_resolves_through_a_real_container()
    {
        using var provider = new ServiceCollection().AddEventsModule().BuildServiceProvider();

        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void Adding_the_module_twice_registers_nothing_twice()
    {
        var services = new ServiceCollection().AddEventsModule();
        var once = services.Count;

        services.AddEventsModule();

        Assert.Equal(once, services.Count);
    }

    [Fact]
    public void A_clock_the_host_registered_first_is_kept()
    {
        var pinned = new PinnedClock();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(pinned);

        using var provider = services.AddEventsModule().BuildServiceProvider();

        Assert.Same(pinned, provider.GetRequiredService<TimeProvider>());
    }

    /// <summary>A host with no map provider (local ADR 0101 §9): an address gets no answer back,
    /// so it stays Not looked up yet, and the map has no tile source, so it shows the
    /// missing-key note.</summary>
    [Fact]
    public async Task With_no_map_provider_an_address_gets_no_answer_and_the_map_no_tiles()
    {
        using var provider = new ServiceCollection().AddEventsModule().BuildServiceProvider();
        var nieuwegein = Assert.IsType<JSdotNet.Results.Ok<Address>>(Address.Create(null, null, "Nieuwegein", null).Value).Value;

        var answer = await provider.GetRequiredService<IAddressGeocoder>().GeocodeAsync(nieuwegein, TestContext.Current.CancellationToken);

        Assert.Same(GeocodeAnswer.Failed, answer);
        Assert.Null(await provider.GetRequiredService<IEventMapTiles>().GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_geocoder_the_host_registered_first_is_kept()
    {
        var hosts = new FakeAddressGeocoder();
        var services = new ServiceCollection();
        services.AddSingleton<IAddressGeocoder>(hosts);

        using var provider = services.AddEventsModule().BuildServiceProvider();

        Assert.Same(hosts, provider.GetRequiredService<IAddressGeocoder>());
    }

    /// <summary>The published use cases — the one the Inbox's To Event route reaches Events
    /// through, and the pane's — resolve once the host has registered the repositories, the read
    /// port and the pane's two outbound adapters.</summary>
    [Fact]
    public void The_published_contract_resolves_over_the_hosts_repositories()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventRepository>(new NoEvents());
        services.AddSingleton<IKnowledgeEventReads>(new NoEvents());
        services.AddSingleton<IEventSeriesRepository>(new NoSeries());
        services.AddSingleton<IEventSeriesReads>(new NoSeries());
        services.AddScoped<Backlog.Modules.Events.Contracts.IEventTaskTarget, FakeEventTaskTarget>();
        services.AddSingleton<Backlog.Modules.Events.Contracts.IEventBrainNotes, FakeEventBrainNotes>();

        using var provider = services.AddEventsModule().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.NotNull(provider.GetRequiredService<ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICommandHandler<AddKnowledgeEvent.Command, Result<KnowledgeEventDto>>>());
    }

    /// <summary>The Harvest Task Policy, one per scope for the task target it holds, and the
    /// worker the heads resolve at start, which needs no feature settings to be built.</summary>
    [Fact]
    public void The_harvest_policy_and_its_worker_resolve_over_the_hosts_ports()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventRepository>(new NoEvents());
        services.AddScoped<Backlog.Modules.Events.Contracts.IEventTaskTarget, FakeEventTaskTarget>();

        using var provider = services.AddEventsModule().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<HarvestTaskPolicy>());
        Assert.Same(provider.GetRequiredService<HarvestTaskWorker>(), provider.GetRequiredService<HarvestTaskWorker>());
    }

    /// <summary>
    /// The events read contract (local ADR 0101 §7) is the module's to publish: it resolves
    /// over the read port the host registered.
    /// </summary>
    [Fact]
    public async Task The_events_read_contract_resolves_over_the_hosts_repository()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventReads>(new NoEvents());

        using var provider = services.AddEventsModule().BuildServiceProvider();

        var reader = provider.GetRequiredService<IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response>>();
        Assert.Empty((await reader.Handle(new ListDecidedEvents.Query(), TestContext.Current.CancellationToken)).Events);
    }

    [Fact]
    public void Adding_the_module_twice_registers_one_events_read_contract()
    {
        var services = new ServiceCollection().AddEventsModule().AddEventsModule();

        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response>));
    }

    [Fact]
    public void A_null_service_collection_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => EventsModuleRegistration.AddEventsModule(null!));
    }

    private sealed class PinnedClock : TimeProvider;

    private sealed class NoEvents : IKnowledgeEventRepository, IKnowledgeEventReads
    {
        public Task<IReadOnlyList<DecidedEventDto>> ListDecidedAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DecidedEventDto>>([]);

        public Task<IReadOnlyList<ListedKnowledgeEvent>> ListListedAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ListedKnowledgeEvent>>([]);

        public Task<KnowledgeEvent?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KnowledgeEvent?>(null);

        public Task<IReadOnlyList<KnowledgeEvent>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KnowledgeEvent>>([]);

        public Task SaveAsync(KnowledgeEvent knowledgeEvent, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class NoSeries : IEventSeriesRepository, IEventSeriesReads
    {
        public Task<IReadOnlyList<Contracts.EventSeriesDto>> ListSeriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Contracts.EventSeriesDto>>([]);

        public Task<EventSeries?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<EventSeries?>(null);

        public Task<IReadOnlyList<EventSeries>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EventSeries>>([]);

        public Task SaveAsync(EventSeries series, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
