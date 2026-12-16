using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// The port the factory configuration exchange reads this device's factory records from and
/// hands other devices' records to (local ADR 0081 §1), as <see cref="IDevbookSubjectReplication"/>
/// is for a devbook subject's state. The Factory answers it in its adapters: the wire shape is
/// mapped there, and whether an arriving record can be filed, and whether it replaces the one
/// this device holds, is the Factory's rule.
/// <para>
/// It carries the autonomy record alone. A repository's lanes live in its own
/// <c>.devbook/factory.json</c> and change only through a pull request (local ADR 0081 as
/// amended), so a record of the retired <see cref="FactoryRecordKinds.Configuration"/> kind is
/// never listed and is skipped when offered. The name stays the exchange's.
/// </para>
/// </summary>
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
