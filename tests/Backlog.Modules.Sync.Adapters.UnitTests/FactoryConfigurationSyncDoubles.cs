using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Sync.Adapters.FactoryConfigurations;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>The factory-sync state port with no file behind it, recording every state it
/// was handed.</summary>
internal sealed class InMemoryFactoryConfigurationSyncStateStore : IFactoryConfigurationSyncStateStore
{
    public InMemoryFactoryConfigurationSyncStateStore(FactoryConfigurationSyncState? initial = null) =>
        Current = initial ?? new FactoryConfigurationSyncState(DateTimeOffset.MinValue, null);

    public event Action? Changed;

    public FactoryConfigurationSyncState Current { get; private set; }

    public List<FactoryConfigurationSyncState> Saved { get; } = [];

    public string StorePath => "in memory";

    public void Save(FactoryConfigurationSyncState state)
    {
        Current = state;
        Saved.Add(state);
        Changed?.Invoke();
    }
}

/// <summary>
/// The Factory's side of the exchange with nothing on disk: what this machine holds, seeded
/// as if a person had saved it, and <see cref="Offered"/> and <see cref="Applied"/> recording
/// what replication handed it. Its rule is the one local ADR 0094 §22 gives the Factory — a
/// strictly later <c>UpdatedAt</c> replaces the copy held, whole — and a record of a kind it
/// does not know is skipped, never thrown on.
/// </summary>
internal sealed class InMemoryFactoryConfigurationReplication : IFactoryConfigurationReplication
{
    private readonly Dictionary<Guid, FactoryConfigurationChange> _records = [];

    public List<FactoryConfigurationChange> Offered { get; } = [];

    public List<FactoryConfigurationChange> Applied { get; } = [];

    public FactoryConfigurationChange? Find(Guid id) => _records.GetValueOrDefault(id);

    public IReadOnlyList<FactoryConfigurationChange> ListChangedSince(DateTimeOffset watermark) =>
    [
        .. _records.Values
            .Where(record => record.UpdatedAt > watermark)
            .OrderBy(record => record.UpdatedAt)
            .ThenBy(record => record.Id),
    ];

    public bool Offer(FactoryConfigurationChange change)
    {
        Offered.Add(change);

        if (!FactoryConfigurationRecordLimits.Kinds.Contains(change.Configuration.Kind, StringComparer.Ordinal)) return false;

        if (_records.TryGetValue(change.Id, out var held) && change.UpdatedAt <= held.UpdatedAt) return false;

        _records[change.Id] = change;
        Applied.Add(change);

        return true;
    }

    /// <summary>What this machine holds, as if a person had saved it.</summary>
    public FactoryConfigurationChange Seed(FactoryConfigurationChange change)
    {
        _records[change.Id] = change;
        return change;
    }
}

/// <summary>Builders for the factory records the tests exchange: one repository's lanes, as
/// this machine holds them and as the wire carries them.</summary>
internal static class FactoryRecords
{
    public const string Repository = "JSdotNet/Backlog";

    /// <summary>A stand-in for the id the Factory derives from the alias and the kind.</summary>
    public static Guid IdFor(string repository) =>
        new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(repository + "/configuration")).AsSpan(0, 16));

    public static Guid BacklogId => IdFor(Repository);

    public static FactoryConfigurationChange Change(
        DateTimeOffset updatedAt,
        int versions = 1,
        string by = "DEV-LAPTOP",
        string repository = Repository,
        string kind = FactoryConfigurationRecordLimits.ConfigurationKind) =>
        new(IdFor(repository), updatedAt, new FactoryConfigurationPayload(
            repository,
            kind,
            [.. Enumerable.Range(1, versions).Select(number => new FactoryConfigurationVersionPayload(
                number, $$"""{"lanes":[{"name":"build","agents":{{number}}}]}""", by, updatedAt))]));

    public static FactoryConfigurationChangeRecord Record(FactoryConfigurationChange change, Guid deviceId, long serverTimestamp) =>
        new(change, deviceId, serverTimestamp);
}
