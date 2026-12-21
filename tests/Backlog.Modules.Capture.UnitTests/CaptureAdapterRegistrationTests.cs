using System.Reflection;

using Backlog.Infrastructure.Web;
using Backlog.Modules.Capture.Contracts;
using Backlog.Modules.Capture.Contracts.DataTransferObjects;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.EventPages;
using Backlog.Modules.Capture.Events;
using Backlog.Modules.Capture.Extensions;
using Backlog.Modules.Capture.Import;
using Backlog.Modules.Capture.Inbox;
using Backlog.Modules.Capture.Website;
using Backlog.Modules.Capture.YouTube;
using Backlog.Modules.Capture.Ports;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Capture.UnitTests;

/// <summary>
/// What a host gets for calling <c>AddCaptureAdapters()</c> beside the module,
/// asserted the way a host finds out: by building the provider with the
/// validation the generic host turns on in Development, and resolving the run
/// inside a scope the way the shell does.
/// </summary>
public sealed class CaptureAdapterRegistrationTests
{
    [Fact]
    public void The_run_composes_with_every_adapter_and_the_inbox_delivery()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICaptureSourceSettings>(new NoSettings());
        services.AddSingleton<ICaptureRunLog>(new NoLog());
        services.AddSingleton<ICaptureTargetLedger>(new NoLedger());
        services.AddSingleton<IInboxIntake>(new NoIntake());
        services.AddSingleton(DispatchProxy.Create<IQueryHandler<GetInbox.Query, InboxSnapshotDto>, NeverCalled>());
        services.AddCaptureModule();
        services.AddCaptureAdapters();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICommandHandler<RunCapture.Command, Result<RunCapture.Response>>>());
        Assert.IsType<InboxCaptureDelivery>(scope.ServiceProvider.GetRequiredService<ICaptureDelivery>());

        var adapters = scope.ServiceProvider.GetServices<ICaptureSourceAdapter>().ToList();
        Assert.Contains(adapters, adapter => adapter is YouTubeChannelAdapter);
        Assert.Contains(adapters, adapter => adapter is WebsiteFeedAdapter);
        Assert.Contains(adapters, adapter => adapter is EventPageAdapter);
        Assert.Contains(adapters, adapter => adapter is ImportFileAdapter);

        // The module's fail-closed default is replaced by the one that reads
        // the Events area's flag, and only that one is left.
        Assert.IsType<EventsAreaSourceAvailability>(scope.ServiceProvider.GetRequiredService<ICaptureSourceAvailability>());
        Assert.Single(services, service => service.ServiceType == typeof(ICaptureSourceAvailability));
    }

    /// <summary><c>.devbook/domain/capture/requirements.md</c>, "The monitor
    /// reads pages only when asked", as a host composes it: the event page
    /// source on with a watched page, the Events area on, and a day passing on
    /// a clock that fires every timer set on it. The registration starts no
    /// hosted service and nothing reads the page; the run asked for is what
    /// does.</summary>
    [Fact]
    public async Task With_the_event_page_source_on_a_day_passes_without_a_read_until_a_run()
    {
        const string watched = "https://dotnetfriday.nl/";
        var wire = new StubHttpMessageHandler();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IAppFeatureSettings>(new SwitchedFeatures { On = true });
        services.AddSingleton<ICaptureSourceSettings>(new WatchedEventPage(watched));
        services.AddSingleton<ICaptureRunLog>(new NoLog());
        services.AddSingleton<ICaptureTargetLedger>(new NoLedger());
        services.AddSingleton<IInboxIntake>(new NoIntake());
        services.AddSingleton(DispatchProxy.Create<IQueryHandler<GetInbox.Query, InboxSnapshotDto>, NeverCalled>());
        services.AddCaptureModule();
        services.AddCaptureAdapters();
        services.AddSingleton<IHttpClientFactory>(new StubHttpClientFactory(wire));

        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IHostedService));

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        await using var scope = provider.CreateAsyncScope();
        var runCapture = scope.ServiceProvider.GetRequiredService<ICommandHandler<RunCapture.Command, Result<RunCapture.Response>>>();

        clock.Advance(TimeSpan.FromDays(1));

        Assert.Empty(wire.Requested);

        await runCapture.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);

        Assert.Equal([watched], wire.Requested);
    }

    /// <summary>The settings with only the event page source on, watching one
    /// page.</summary>
    private sealed class WatchedEventPage(string target) : ICaptureSourceSettings
    {
        public event Action? Changed { add { } remove { } }

        public CaptureSourceSettings Current { get; } = new()
        {
            Sources = [.. CaptureSourceKinds.Monitorable.Select(kind => kind == CaptureSourceKind.EventPage
                ? new MonitoredSource(kind, Enabled: true, [target])
                : new MonitoredSource(kind, Enabled: false, []))]
        };

        public string SettingsPath => "memory";

        public string? SetEnabled(CaptureSourceKind kind, bool enabled) => null;

        public string? SetTargets(CaptureSourceKind kind, IReadOnlyList<string> targets) => null;
    }

    /// <summary>The host's feature settings are what the availability reads,
    /// so the event page follows the flag the settings screen switches.</summary>
    [Fact]
    public void The_offered_sources_follow_the_hosts_events_flag()
    {
        var features = new SwitchedFeatures();
        var services = new ServiceCollection();
        services.AddSingleton<IAppFeatureSettings>(features);
        services.AddCaptureModule();
        services.AddCaptureAdapters();

        // Not validated on build: the run's other ports are the first test's
        // business, and this one resolves only the availability.
        using var provider = services.BuildServiceProvider();
        var availability = provider.GetRequiredService<ICaptureSourceAvailability>();

        Assert.False(availability.IsOffered(CaptureSourceKind.EventPage));
        features.On = true;
        Assert.True(availability.IsOffered(CaptureSourceKind.EventPage));
    }

    private sealed class SwitchedFeatures : IAppFeatureSettings
    {
        public event Action? Changed { add { } remove { } }

        public bool On { get; set; }

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "memory";

        public bool IsEnabled(string key) => key == EventsFeatures.Events && On;

        public string? SetEnabled(string key, bool enabled) => null;
    }

    /// <summary>A run happens on the reader's machine when they press the
    /// button, so a feed that never answers must not be a pane that never
    /// answers (inherited ADR 0004).</summary>
    [Fact]
    public void The_feed_client_has_a_timeout_and_says_who_is_asking()
    {
        var services = new ServiceCollection();
        services.AddCaptureAdapters();

        using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(WebHttpClients.Feeds);

        Assert.Equal(TimeSpan.FromSeconds(15), client.Timeout);
        Assert.NotEmpty(client.DefaultRequestHeaders.UserAgent);
    }

    /// <summary>The standard pipeline's defaults are three retries with
    /// backoff inside a thirty-second budget — right for a service, wrong for
    /// a button press. The options are read back by the name the handler
    /// registers them under, which is the client's name and <c>-standard</c>.</summary>
    [Fact]
    public void The_feed_client_retries_once_and_gives_up_within_fifteen_seconds()
    {
        var services = new ServiceCollection();
        services.AddCaptureAdapters();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
            .Get($"{WebHttpClients.Feeds}-standard");

        Assert.Equal(1, options.Retry.MaxRetryAttempts);
        Assert.Equal(TimeSpan.FromSeconds(10), options.AttemptTimeout.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(15), options.TotalRequestTimeout.Timeout);
    }

    /// <summary>Both hosts call <c>AddServiceDefaults()</c>, which puts the
    /// standard pipeline on every client. This project's own must replace
    /// that one rather than sit inside it — two pipelines would be the outer
    /// one's three retries over the inner one's one.</summary>
    [Fact]
    public void The_feed_client_carries_one_resilience_handler_even_under_the_hosts_defaults()
    {
        var services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        services.AddCaptureAdapters();

        using var provider = services.BuildServiceProvider();
        var chain = HandlerChain(provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WebHttpClients.Feeds));

        Assert.Single(chain.OfType<ResilienceHandler>());
    }

    /// <summary>A consent cookie YouTube sets on the page fetch must not ride
    /// along on the next request to anyone, and a redirect loop must not be
    /// a fifty-hop loop.</summary>
    [Fact]
    public void The_feed_client_keeps_no_cookies_and_follows_a_bounded_number_of_redirects()
    {
        var services = new ServiceCollection();
        services.AddCaptureAdapters();

        using var provider = services.BuildServiceProvider();
        var chain = HandlerChain(provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WebHttpClients.Feeds));

        var primary = Assert.IsType<SocketsHttpHandler>(chain[^1]);
        Assert.False(primary.UseCookies);
        Assert.True(primary.AllowAutoRedirect);
        Assert.Equal(5, primary.MaxAutomaticRedirections);
    }

    /// <summary>The factory's handler, the additional handlers in order, and
    /// the primary handler last — walked the way a request travels.</summary>
    private static List<HttpMessageHandler> HandlerChain(HttpMessageHandler handler)
    {
        var chain = new List<HttpMessageHandler>();

        for (var current = handler; current is not null; current = (current as DelegatingHandler)?.InnerHandler)
        {
            chain.Add(current);
        }

        return chain;
    }

    private sealed class NoSettings : ICaptureSourceSettings
    {
        public event Action? Changed { add { } remove { } }

        public CaptureSourceSettings Current { get; } = new();

        public string SettingsPath => "memory";

        public string? SetEnabled(CaptureSourceKind kind, bool enabled) => null;

        public string? SetTargets(CaptureSourceKind kind, IReadOnlyList<string> targets) => null;
    }

    /// <summary>The run log, the host's fourth port: a run is written to it,
    /// and nothing is ever read back here.</summary>
    private sealed class NoLog : ICaptureRunLog
    {
        public event Action? Changed { add { } remove { } }

        public CaptureRunLogEntry? LastRunFor(CaptureSourceKind kind) => null;

        public IReadOnlyList<CaptureRunLogEntry> EntriesFor(CaptureSourceKind kind) => [];

        public void Record(RunCapture.Response run)
        {
        }
    }

    /// <summary>The target ledger, the run's one memory: nothing looked at.</summary>
    private sealed class NoLedger : ICaptureTargetLedger
    {
        public IReadOnlySet<Guid>? PassedOverAt(CaptureSourceKind kind, string target) => null;

        public void Record(CaptureSourceKind kind, string target, IReadOnlyCollection<Guid> passedOver)
        {
        }
    }

    private sealed class NoIntake : IInboxIntake
    {
        public Task<InboxIntakeOutcome> ReceiveAsync(InboxCaptureDto capture, CancellationToken cancellationToken = default) =>
            Task.FromResult(InboxIntakeOutcome.Ignored);
    }

    /// <summary>Stands in for the Inbox's pane port, which composing the run
    /// needs present but never calls.</summary>
    public class NeverCalled : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException($"{targetMethod?.Name} is not called while composing.");
    }
}
