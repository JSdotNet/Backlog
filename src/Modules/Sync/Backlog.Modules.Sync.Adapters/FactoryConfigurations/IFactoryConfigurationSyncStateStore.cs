namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>
/// How far this device has got in each direction of factory configuration
/// replication — <see cref="Annotations.AnnotationSyncState"/>'s values over
/// the factory feed, under the same rules: the watermark advances to what was
/// accepted and never to "now", a null cursor means "from the beginning", and
/// the owner and device the progress was recorded under make a device that
/// registers again start this feed over.
/// <para>
/// The autonomy records keep their own push watermark,
/// <see cref="AutonomyPushWatermark"/>: they go after the configurations, in batches
/// of their own, and a service older than kind <c>autonomy</c> refuses them, so they
/// wait without holding the configurations back (local ADR 0081 §1). A file
/// written before it reads <see cref="DateTimeOffset.MinValue"/>, and every autonomy
/// record is offered once.
/// </para>
/// </summary>
public sealed record FactoryConfigurationSyncState(
    DateTimeOffset PushWatermark,
    string? PullCursor,
    Guid? OwnerId = null,
    Guid? DeviceId = null,
    DateTimeOffset AutonomyPushWatermark = default);

/// <summary>
/// Where this device keeps its factory configuration replication progress between
/// runs. Its own store rather than fields on another feed's, for the reason
/// <see cref="Annotations.IAnnotationSyncStateStore"/> keeps its own: one file
/// carrying two feeds would make them fail together.
/// </summary>
public interface IFactoryConfigurationSyncStateStore
{
    /// <summary>Where this device has got to, or a state that has got nowhere.</summary>
    FactoryConfigurationSyncState Current { get; }

    /// <summary>Records the state, replacing what was there, and raises
    /// <see cref="Changed"/>. Throws and leaves <see cref="Current"/> alone when
    /// it cannot record it.</summary>
    void Save(FactoryConfigurationSyncState state);

    /// <summary>Where the progress is kept, for a settings screen to show.</summary>
    string StorePath { get; }

    /// <summary>Raised after <see cref="Save"/>.</summary>
    event Action? Changed;
}
