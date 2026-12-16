namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>
/// How far this device has got in each direction of factory configuration
/// replication, as <see cref="Annotations.AnnotationSyncState"/> over the factory feed: the
/// watermark advances to what was accepted, a null cursor means "from the beginning", and the
/// recorded owner and device make a device that registers again start this feed over.
/// <para>
/// The autonomy records keep their own push watermark, <see cref="AutonomyPushWatermark"/>, so
/// they can wait without holding the configurations back; a file without it reads
/// <see cref="DateTimeOffset.MinValue"/>.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0081 §1</remarks>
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
