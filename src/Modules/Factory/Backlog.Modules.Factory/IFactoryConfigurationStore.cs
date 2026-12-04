using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory;

/// <summary>
/// Where the Factory keeps its records (local ADR 0079 §1): a store of its own, outside git and
/// outside every other context's store. The rules are <see cref="Services.FactoryConfigurations"/>';
/// the store keeps their answer and applies replication's precedence.
/// </summary>
public interface IFactoryConfigurationStore
{
    /// <summary>The repository's record, or null when it holds none.</summary>
    FactoryConfigurationRecord? Read(string repositoryAlias);

    /// <summary>
    /// Reads the repository's record and writes what <paramref name="change"/> makes of it, in
    /// one step under the store's lock, so two saves never interleave. A null answer writes
    /// nothing. Answers the record as it then stands.
    /// </summary>
    FactoryConfigurationRecord? Update(string repositoryAlias, Func<FactoryConfigurationRecord?, FactoryConfigurationRecord?> change);

    /// <summary>Every record whose versions changed after <paramref name="watermark"/>, oldest
    /// first — what the push sends.</summary>
    IReadOnlyList<FactoryConfigurationRecord> ListChangedSince(DateTimeOffset watermark);

    /// <summary>
    /// Takes a record another device sent when its <see cref="FactoryConfigurationRecord.UpdatedAt"/>
    /// is strictly later than the one held, or none is held; a tie or an older one is refused.
    /// The versions are taken whole; this device's draft is kept. Answers whether it was taken.
    /// </summary>
    bool Apply(FactoryConfigurationRecord arriving);
}
