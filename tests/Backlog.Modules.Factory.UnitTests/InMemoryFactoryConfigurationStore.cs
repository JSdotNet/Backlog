using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>The store port over a dictionary, with the file store's precedence for
/// <see cref="Apply"/>, so the use case is tested without a disk. Locked, because the Factory
/// tab saves off the render thread while a test reads what was saved.</summary>
internal sealed class InMemoryFactoryConfigurationStore : IFactoryConfigurationStore
{
    private readonly Dictionary<string, FactoryConfigurationRecord> _records = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public int Writes { get; private set; }

    public FactoryConfigurationRecord? Read(string repositoryAlias)
    {
        lock (_gate) return _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
    }

    public FactoryConfigurationRecord? Update(string repositoryAlias, Func<FactoryConfigurationRecord?, FactoryConfigurationRecord?> change)
    {
        lock (_gate)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _records[key] = next;
            Writes++;
            return next;
        }
    }

    public IReadOnlyList<FactoryConfigurationRecord> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate) return [.. _records.Values.Where(r => r.UpdatedAt > watermark).OrderBy(r => r.UpdatedAt)];
    }

    public bool Apply(FactoryConfigurationRecord arriving)
    {
        lock (_gate)
        {
            var key = FactoryConfigurationIds.AliasKey(arriving.RepositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (held is not null && arriving.UpdatedAt <= held.UpdatedAt) return false;

            _records[key] = arriving with { Draft = held?.Draft };
            return true;
        }
    }
}