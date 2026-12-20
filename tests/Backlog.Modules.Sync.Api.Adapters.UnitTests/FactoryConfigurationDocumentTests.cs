// What is testable about the factory configuration adapter without Cosmos: the shape of a
// document, the names the container is partitioned on, that nothing about it expires, and
// that the host composes it. Change-feed delivery and the etag compare-and-write need an
// emulator, for the reasons TaskDocumentTests gives at its head.

using System.Text.Json;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.FactoryConfigurations;
using Backlog.Modules.Sync.Api.Adapters.Extensions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Extensions;
using Backlog.Modules.Sync.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Backlog.Modules.Sync.Api.Adapters.UnitTests;

public class FactoryConfigurationDocumentTests
{
    private static readonly OwnerScope Scope = new(
        new OwnerId(Guid.Parse("2a1d1b8e-2f2c-4a4b-9c3d-5e6f70819293")),
        new DeviceId(Guid.Parse("3b2e2c9f-3a3d-4b5c-8d4e-6f708192a3b4")));

    private static readonly Guid ConfigurationId = Guid.Parse("7f6c6add-7e71-5f90-8182-a3b4c5d6e7f8");
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private const string Lanes = """{"lanes":[{"name":"build","agents":2}]}""";

    [Fact]
    public void A_change_round_trips_through_a_document()
    {
        var change = Change();

        var record = FactoryConfigurationDocumentFactory.ToRecord(FactoryConfigurationDocumentFactory.From(Scope, change));

        Assert.NotNull(record);
        Assert.Equal(change, record.Change);
        Assert.Equal(Scope.DeviceId.Value, record.DeviceId);
    }

    /// <summary>The versions are stored as they came — the configuration as its JSON text,
    /// not parsed — so a field the contract grows later reaches the other desktop untouched;
    /// and the document survives the serialiser Cosmos is given, both ways.</summary>
    [Fact]
    public void The_document_serialises_with_the_names_the_container_is_partitioned_on_and_keeps_each_version()
    {
        var text = JsonSerializer.Serialize(FactoryConfigurationDocumentFactory.From(Scope, Change()), ReplicaDocumentSerialization.Options);
        using var json = JsonDocument.Parse(text);

        var root = json.RootElement;

        Assert.Equal(ConfigurationId.ToString("D"), root.GetProperty("id").GetString());
        Assert.Equal(Scope.OwnerId.Value.ToString("D"), root.GetProperty("ownerId").GetString());
        Assert.Equal(Scope.DeviceId.Value.ToString("D"), root.GetProperty("deviceId").GetString());

        var configuration = root.GetProperty("configuration");
        Assert.Equal("JSdotNet/Backlog", configuration.GetProperty("repositoryAlias").GetString());
        Assert.Equal("configuration", configuration.GetProperty("kind").GetString());

        var versions = configuration.GetProperty("versions");
        Assert.Equal(2, versions.GetArrayLength());
        Assert.Equal(Lanes, versions[0].GetProperty("configuration").GetString());
        Assert.Equal(1, versions[1].GetProperty("revertedFrom").GetInt32());

        var back = JsonSerializer.Deserialize<FactoryConfigurationDocument>(text, ReplicaDocumentSerialization.Options)!;
        var record = FactoryConfigurationDocumentFactory.ToRecord(back);
        Assert.NotNull(record);
        Assert.Equal(Change().Configuration.Versions, record.Change.Configuration.Versions);
    }

    /// <summary>The autonomy record is one more document in the container, its kind and its one
    /// version's JSON text kept as sent (local ADR 0094 §22).</summary>
    [Fact]
    public void An_autonomy_record_round_trips_through_a_document_with_its_kind_and_text()
    {
        const string Record = """{"level":"assisted","levelSetAt":"2026-12-04T11:00:00+00:00"}""";
        var change = new FactoryConfigurationChange(
            ConfigurationId,
            Noon,
            new FactoryConfigurationPayload(
                "JSdotNet/Backlog",
                FactoryConfigurationRecordLimits.AutonomyKind,
                [new FactoryConfigurationVersionPayload(1, Record, "DEV-TOWER", Noon)]));

        var text = JsonSerializer.Serialize(FactoryConfigurationDocumentFactory.From(Scope, change), ReplicaDocumentSerialization.Options);
        var back = FactoryConfigurationDocumentFactory.ToRecord(JsonSerializer.Deserialize<FactoryConfigurationDocument>(text, ReplicaDocumentSerialization.Options)!);

        Assert.NotNull(back);
        Assert.Equal("autonomy", back.Change.Configuration.Kind);
        Assert.Equal(Record, Assert.Single(back.Change.Configuration.Versions).Configuration);
    }

    /// <summary>A configuration document stored before a repository's lanes moved to its
    /// <c>.devbook/factory.json</c> stays in the container, and the write path still reads it,
    /// but a pull never hands it out; the autonomy record still travels.</summary>
    [Fact]
    public void A_pull_hands_out_the_autonomy_record_and_never_a_configuration()
    {
        var configuration = FactoryConfigurationDocumentFactory.From(Scope, Change());
        var autonomy = FactoryConfigurationDocumentFactory.From(Scope, Change() with
        {
            Configuration = new FactoryConfigurationPayload(
                "JSdotNet/Backlog",
                FactoryRecordKinds.Autonomy,
                [new FactoryConfigurationVersionPayload(1, """{"level":"assisted"}""", "DEV-TOWER", Noon)]),
        });

        Assert.Null(FactoryConfigurationDocumentFactory.ToPulled(configuration));
        Assert.NotNull(FactoryConfigurationDocumentFactory.ToRecord(configuration));
        Assert.Equal(FactoryRecordKinds.Autonomy, FactoryConfigurationDocumentFactory.ToPulled(autonomy)?.Change.Configuration.Kind);
    }

    /// <summary>No tombstones and no TTL (local ADR 0094 §22): a factory record is never
    /// deleted, so nothing here may expire.</summary>
    [Fact]
    public void A_document_carries_no_ttl()
    {
        using var json = JsonDocument.Parse(
            JsonSerializer.Serialize(FactoryConfigurationDocumentFactory.From(Scope, Change()), ReplicaDocumentSerialization.Options));

        Assert.False(json.RootElement.TryGetProperty("ttl", out _));
        Assert.False(json.RootElement.TryGetProperty("deletedAt", out _));
    }

    [Fact]
    public void The_default_names_what_the_app_model_creates()
    {
        Assert.Equal("factoryConfigurations", new CosmosOptions().FactoryConfigurationsContainerName);
    }

    [Fact]
    public void A_document_that_is_not_one_of_ours_maps_to_nothing()
    {
        Assert.Null(FactoryConfigurationDocumentFactory.ToRecord(new FactoryConfigurationDocument { Id = "not-a-guid" }));

        Assert.Null(FactoryConfigurationDocumentFactory.ToRecord(new FactoryConfigurationDocument
        {
            Id = ConfigurationId.ToString("D"),
            DeviceId = Scope.DeviceId.Value.ToString("D"),
            Configuration = null,
        }));
    }

    /// <summary>The module's <c>TryAdd</c> yields to the Cosmos adapter, as it does for every
    /// other replica; resolving it reaches no account, because the container is resolved
    /// lazily.</summary>
    [Fact]
    public void With_cosmos_configured_the_module_yields_its_factory_configuration_replica()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration["Sync:Cosmos:AccountEndpoint"] = "https://localhost:8081/";

        builder.AddCosmosReplicas();
        builder.Services.AddSyncModule();

        using var provider = builder.Services.BuildServiceProvider();

        Assert.IsType<CosmosFactoryConfigurationReplica>(provider.GetRequiredService<IFactoryConfigurationReplica>());
    }

    private static FactoryConfigurationChange Change() => new(
        ConfigurationId,
        Noon,
        new FactoryConfigurationPayload(
            "JSdotNet/Backlog",
            FactoryConfigurationRecordLimits.ConfigurationKind,
            [
                new FactoryConfigurationVersionPayload(1, Lanes, "DEV-TOWER", Noon.AddHours(-1)),
                new FactoryConfigurationVersionPayload(2, Lanes, "DEV-LAPTOP", Noon, RevertedFrom: 1),
            ]));
}
