using Backlog.Modules.Devbook.Adapters.Sync;
using Backlog.Modules.Devbook.Remarks;
using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// What a host gets for opting into annotation replication, asserted the way
/// <see cref="SyncClientRegistrationTests"/> asserts the other two: by building
/// the provider with the validation the generic host turns on in Development.
/// </summary>
public class AnnotationSyncRegistrationTests : IDisposable
{
    private static readonly Uri SyncAddress = new("https://sync.example");

    private readonly TemporaryDirectory _temp = new("backlog-annotation-sync-registration-tests");
    private string _root => _temp.Path;

    private static ServiceProvider Build(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

    [Fact]
    public void The_pairing_surface_alone_brings_no_annotation_sync()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceCredentialStore>(new InMemoryDeviceCredentialStore());
        services.AddSyncClient(SyncAddress);

        using var provider = Build(services);

        Assert.Null(provider.GetService<AnnotationSyncSession>());
        Assert.Null(provider.GetService<AnnotationSyncClient>());
        Assert.Null(provider.GetService<AnnotationSyncWorker>());
    }

    [Fact]
    public void A_host_that_opts_in_composes_the_exchange_and_the_loop()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceCredentialStore>(new InMemoryDeviceCredentialStore());
        services.AddSingleton<IAppFeatureSettings>(new StubFeatureSettings(enabled: true));
        services.AddSingleton<IDevbookAnnotationStore>(new InMemoryDevbookAnnotationStore());
        services.AddSingleton<IDevbookAnnotationReplication>(sp => new DevbookAnnotationReplication(sp.GetRequiredService<IDevbookAnnotationStore>()));
        // AddDevbookSync answers the subject exchange too, over the subject state store.
        services.AddSingleton<IDevbookSubjectStateStore>(new InMemoryDevbookSubjectStateStore());
        services.AddSyncClient(SyncAddress);
        services.AddAnnotationSyncStore(_root);
        services.AddAnnotationSyncClient(SyncAddress);
        services.AddDevbookSync();

        using var provider = Build(services);

        Assert.NotNull(provider.GetRequiredService<AnnotationSyncSession>());
        Assert.Equal(Path.Combine(_root, "annotation-sync-state.json"), provider.GetRequiredService<IAnnotationSyncStateStore>().StorePath);

        using var worker = provider.GetRequiredService<AnnotationSyncWorker>();
        Assert.NotNull(worker);
    }

    /// <summary>Opting in without the store or the annotation store leaves the
    /// exchange and the loop registered and unconstructable — the shape the
    /// other two exchanges have, and the shape the loop's resolve guards.</summary>
    [Fact]
    public void Opting_in_without_the_stores_leaves_the_exchange_unconstructable()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceCredentialStore>(new InMemoryDeviceCredentialStore());
        services.AddSingleton<IAppFeatureSettings>(new StubFeatureSettings(enabled: true));
        services.AddSyncClient(SyncAddress);
        services.AddAnnotationSyncClient(SyncAddress);
        services.AddDevbookSync();

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => provider.GetService<AnnotationSyncSession>());
        Assert.Throws<InvalidOperationException>(() => provider.GetService<AnnotationSyncWorker>());
    }

    public void Dispose() => _temp.Dispose();
}
