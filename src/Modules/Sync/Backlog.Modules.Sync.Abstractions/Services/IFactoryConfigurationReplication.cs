using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// The port the factory configuration exchange reads this device's factory records from and
/// hands other devices' records to; the Factory answers it in its adapters.
/// <para>
/// It carries the autonomy record alone: a record of the <see cref="FactoryRecordKinds.Configuration"/>
/// kind is never listed and is skipped when offered.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0081 §1, local ADR 0078</remarks>
public interface IFactoryConfigurationReplication
{
    /// <summary>Every factory record changed on this device after <paramref name="watermark"/>,
    /// as the documents the push sends, in the order the store lists them.</summary>
    IReadOnlyList<FactoryConfigurationChange> ListChangedSince(DateTimeOffset watermark);

    /// <summary>Offers a factory document that arrived from another device. Written, and
    /// answered true, when this device can file it and it is a later version than this device's
    /// copy or this device holds none; a document this device cannot file is skipped, never
    /// thrown on, and answered false.</summary>
    bool Offer(FactoryConfigurationChange change);
}
