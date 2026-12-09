using System.Net;
using System.Net.Http.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Api.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// Factory configuration replication over HTTP (local ADR 0081 §1): a configuration one
/// desktop saves, another desktop of the same owner takes out — the cases
/// <see cref="DevbookSubjectSyncEndpointTests"/> pins, over the factory container, with the
/// real cursor codec.
/// </summary>
public class FactoryConfigurationSyncEndpointTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private static readonly DateTimeOffset Saved = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _service.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Two_paired_devices_share_a_repositorys_configuration_with_its_versions()
    {
        var (desktop, laptop) = await PairedDevices();
        var id = Guid.CreateVersion7();
        var saved = Record(id, Saved, versions: 2);
        var reverted = saved.Configuration.Versions[0] with { Version = 3, RevertedFrom = 1 };
        var sent = saved with { Configuration = saved.Configuration with { Versions = [.. saved.Configuration.Versions, reverted] } };

        var pushed = await desktop.PushConfigurations([sent]);

        Assert.Equal(HttpStatusCode.OK, pushed.StatusCode);
        Assert.Equal(1, (await pushed.Content.ReadFromJsonAsync<PushFactoryConfigurationsResponse>(Cancellation))!.Accepted);

        var pulled = await laptop.PullConfigurations();

        var arrived = Assert.Single(pulled.Configurations);
        Assert.Equal(id, arrived.Change.Id);
        Assert.Equal(Repository, arrived.Change.Configuration.RepositoryAlias);
        Assert.Equal(FactoryConfigurationRecordLimits.ConfigurationKind, arrived.Change.Configuration.Kind);
        Assert.Equal(sent.Configuration.Versions, arrived.Change.Configuration.Versions);
        Assert.Equal(1, arrived.Change.Configuration.Versions[2].RevertedFrom);
        Assert.False(pulled.HasMore);
        Assert.False(string.IsNullOrWhiteSpace(pulled.Since));
    }

    /// <summary>The autonomy record shares the container under its own id, as one version whose
    /// text is the record as JSON; the service stores and returns it as sent, and a later one
    /// replaces it whole (local ADR 0081 §1).</summary>
    [Fact]
    public async Task Two_paired_devices_share_a_repositorys_autonomy_record_beside_its_configuration()
    {
        var (desktop, laptop) = await PairedDevices();
        var configuration = Record(Guid.CreateVersion7(), Saved, versions: 1);
        var autonomyId = Guid.CreateVersion7();

        await desktop.PushConfigurations([configuration, Autonomy(autonomyId, Saved, "assisted")]);
        var lowered = await laptop.PushConfigurations([Autonomy(autonomyId, Saved.AddMinutes(5), "manual")]);

        Assert.Equal(1, (await lowered.Content.ReadFromJsonAsync<PushFactoryConfigurationsResponse>(Cancellation))!.Accepted);
        var pulled = (await desktop.PullConfigurations()).Configurations;
        Assert.Equal(2, pulled.Count);
        var autonomy = Assert.Single(pulled, record => record.Change.Configuration.Kind == FactoryConfigurationRecordLimits.AutonomyKind);
        Assert.Equal(autonomyId, autonomy.Change.Id);
        Assert.Equal("""{"level":"manual"}""", Assert.Single(autonomy.Change.Configuration.Versions).Configuration);
        Assert.Equal(Saved.AddMinutes(5), autonomy.Change.UpdatedAt);
    }

    [Fact]
    public async Task A_separate_owner_pulls_nothing()
    {
        var mine = await _service.CreateClient().RegisteredDevice("Mine");
        var theirs = await _service.CreateClient().RegisteredDevice("Theirs");

        await mine.PushConfigurations([Record(Guid.CreateVersion7(), Saved, versions: 1)]);

        Assert.Empty((await theirs.PullConfigurations()).Configurations);
        Assert.Single((await mine.PullConfigurations()).Configurations);
    }

    /// <summary>The laptop pulled version 1, the desktop saved version 2, and the laptop's
    /// echo of what it pulled arrives last. The replica answers the honest count and keeps
    /// version 2.</summary>
    [Fact]
    public async Task A_stale_record_pushed_after_a_later_one_is_refused_and_the_later_one_travels()
    {
        var (desktop, laptop) = await PairedDevices();
        var id = Guid.CreateVersion7();

        await desktop.PushConfigurations([Record(id, Saved, versions: 1)]);
        var laptopCursor = (await laptop.PullConfigurations()).Since;

        await desktop.PushConfigurations([Record(id, Saved.AddDays(1), versions: 2)]);

        var echoed = await laptop.PushConfigurations([Record(id, Saved, versions: 1)]);
        Assert.Equal(0, (await echoed.Content.ReadFromJsonAsync<PushFactoryConfigurationsResponse>(Cancellation))!.Accepted);

        var arrived = Assert.Single((await laptop.PullConfigurations(laptopCursor)).Configurations);
        Assert.Equal(2, arrived.Change.Configuration.Versions.Count);
    }

    /// <summary>Two desktops that saved in one tick: nothing orders them, so the second is
    /// refused rather than replacing the first.</summary>
    [Fact]
    public async Task A_tie_is_refused()
    {
        var (desktop, laptop) = await PairedDevices();
        var id = Guid.CreateVersion7();

        await desktop.PushConfigurations([Record(id, Saved, versions: 1)]);
        var tied = await laptop.PushConfigurations([Record(id, Saved, versions: 2, by: "DEV-LAPTOP")]);

        Assert.Equal(HttpStatusCode.OK, tied.StatusCode);
        Assert.Equal(0, (await tied.Content.ReadFromJsonAsync<PushFactoryConfigurationsResponse>(Cancellation))!.Accepted);
        var held = Assert.Single((await laptop.PullConfigurations()).Configurations);
        Assert.Equal("DEV-TOWER", Assert.Single(held.Change.Configuration.Versions).By);
    }

    [Fact]
    public async Task A_push_of_more_changes_than_the_cap_is_refused_whole()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");

        var response = await device.PushConfigurations(
            [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushFactoryConfigurations + 1)
                .Select(_ => Record(Guid.CreateVersion7(), Saved, versions: 1))]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.FactoryConfigurationBatchTooLarge, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullConfigurations()).Configurations);
    }

    [Fact]
    public async Task A_record_the_rule_refuses_takes_its_whole_batch_with_it()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");
        var unknownKind = Record(Guid.CreateVersion7(), Saved, versions: 1);

        var response = await device.PushConfigurations(
        [
            Record(Guid.CreateVersion7(), Saved, versions: 1),
            unknownKind with { Configuration = unknownKind.Configuration with { Kind = "lanes" } },
        ]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(SyncErrorCodes.FactoryConfigurationInvalid, (await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation))?.Code);
        Assert.Empty((await device.PullConfigurations()).Configurations);
    }

    /// <summary>A pull page is clamped small: a record may weigh more than a megabyte.</summary>
    [Fact]
    public async Task A_pull_page_is_clamped_and_the_feed_resumes_from_its_cursor()
    {
        var device = await _service.CreateClient().RegisteredDevice("Study desktop");
        for (var batch = 0; batch < 3; batch++)
        {
            await device.PushConfigurations(
                [.. Enumerable.Range(0, SyncRequestLimits.MaximumPushFactoryConfigurations).Select(_ => Record(Guid.CreateVersion7(), Saved, versions: 1))]);
        }

        var first = await device.PullConfigurations(maxItems: 1_000);
        var rest = await device.PullConfigurations(first.Since, maxItems: 1_000);

        Assert.Equal(20, first.Configurations.Count);
        Assert.True(first.HasMore);
        Assert.Equal(10, rest.Configurations.Count);
        Assert.False(rest.HasMore);
    }

    [Fact]
    public async Task An_unpaired_caller_is_refused()
    {
        var response = await _service.CreateClient().GetAsync(SyncRoutes.Absolute(SyncRoutes.FactoryConfigurations), Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// The count cap bounds what reaches the store; the body limit bounds what reaches the
    /// parser — asserted as metadata, for the reason <c>SessionSyncEndpointTests</c> gives. A
    /// full batch at the record bound must fit under it, or the service would refuse a batch
    /// the rule allows.
    /// </summary>
    [Fact]
    public void The_push_route_carries_a_body_limit_a_full_batch_fits_under()
    {
        var endpoints = _service.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        var push = Assert.Single(
            endpoints,
            endpoint => endpoint is RouteEndpoint route
                && route.RoutePattern.RawText?.EndsWith(SyncRoutes.FactoryConfigurations, StringComparison.Ordinal) == true
                && endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Post) == true);

        var limit = push.Metadata.GetMetadata<IRequestSizeLimitMetadata>();

        Assert.NotNull(limit);
        Assert.Equal(SyncRequestLimits.FactoryConfigurationPushBodyBytes, limit.MaxRequestBodySize);

        // Every character of every configuration escaped once (a quote becomes two bytes).
        long fullBatch = 2L * SyncRequestLimits.MaximumPushFactoryConfigurations
            * FactoryConfigurationRecordLimits.MaxVersions
            * FactoryConfigurationRecordLimits.ConfigurationLength;
        Assert.True(fullBatch < limit.MaxRequestBodySize, $"A full batch is {fullBatch} bytes; the limit is {limit.MaxRequestBodySize}.");
    }

    private static FactoryConfigurationChange Record(Guid id, DateTimeOffset at, int versions, string by = "DEV-TOWER") =>
        new(id, at, new FactoryConfigurationPayload(
            Repository,
            FactoryConfigurationRecordLimits.ConfigurationKind,
            [.. Enumerable.Range(1, versions).Select(number => new FactoryConfigurationVersionPayload(
                number, $$"""{"lanes":[{"name":"build","agents":{{number}}}]}""", by, at.AddMinutes(-versions + number)))]));

    private static FactoryConfigurationChange Autonomy(Guid id, DateTimeOffset at, string level) =>
        new(id, at, new FactoryConfigurationPayload(
            Repository,
            FactoryConfigurationRecordLimits.AutonomyKind,
            [new FactoryConfigurationVersionPayload(1, $$"""{"level":"{{level}}"}""", "DEV-TOWER", at)]));

    private async Task<(HttpClient Desktop, HttpClient Laptop)> PairedDevices()
    {
        var desktop = _service.CreateClient();
        var registration = await desktop.RegisterDevice("Study desktop");
        desktop.Bearing(await desktop.DeviceToken(registration));

        var code = await desktop.MintPairingCode();

        var laptop = _service.CreateClient();
        var paired = await laptop.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.RedeemPairingCode),
            new RedeemPairingCodeRequest(code.Code, "Laptop"),
            Cancellation);

        laptop.Bearing(await laptop.DeviceToken(
            (await paired.Content.ReadFromJsonAsync<DeviceRegistrationResponse>(Cancellation))!));

        return (desktop, laptop);
    }
}

internal static class FactoryConfigurationSyncClientExtensions
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    internal static Task<HttpResponseMessage> PushConfigurations(this HttpClient client, IReadOnlyList<FactoryConfigurationChange> changes) =>
        client.PostAsJsonAsync(SyncRoutes.Absolute(SyncRoutes.FactoryConfigurations), new PushFactoryConfigurationsRequest(changes), Cancellation);

    internal static async Task<PullFactoryConfigurationsResponse> PullConfigurations(this HttpClient client, string? since = null, int? maxItems = null)
    {
        var query = new List<string>();
        if (since is not null) query.Add($"since={Uri.EscapeDataString(since)}");
        if (maxItems is { } max) query.Add($"maxItems={max}");

        var route = SyncRoutes.Absolute(SyncRoutes.FactoryConfigurations);
        var response = await client.GetAsync(query.Count == 0 ? route : $"{route}?{string.Join('&', query)}", Cancellation);

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PullFactoryConfigurationsResponse>(Cancellation))!;
    }
}
