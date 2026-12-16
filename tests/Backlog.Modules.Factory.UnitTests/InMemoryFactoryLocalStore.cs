using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>The local store port over a dictionary, so the use case is tested without a disk.
/// Locked, because the Factory tab saves off the render thread while a test reads what was
/// saved. <see cref="StoredLive"/> stands in for the earlier versioned store.</summary>
internal sealed class InMemoryFactoryLocalStore : IFactoryLocalStore
{
    private readonly Dictionary<string, FactoryLocalState> _states = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public int Writes { get; private set; }

    public Dictionary<string, FactoryConfigurationVersion> StoredLive { get; } = new(StringComparer.Ordinal);

    public FactoryLocalState? Read(string repositoryAlias)
    {
        lock (_gate) return _states.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
    }

    public FactoryLocalState? Update(string repositoryAlias, Func<FactoryLocalState?, FactoryLocalState?> change)
    {
        lock (_gate)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _states.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _states[key] = next;
            Writes++;
            return next;
        }
    }

    public FactoryConfigurationVersion? ReadStoredLive(string repositoryAlias)
    {
        lock (_gate) return StoredLive.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
    }
}

/// <summary>The files port answering what the test sets per alias, counting the reads; an alias
/// it holds nothing for reads as a repository that commits no file.</summary>
internal sealed class FakeConfigurationFiles : IFactoryConfigurationFiles
{
    private readonly Dictionary<string, FactoryFileRead> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    public int Reads { get; private set; }

    /// <summary>The repository commits <paramref name="text"/> at <paramref name="commit"/>.</summary>
    public void Commit(string alias, string text, string commit = "c1", FactoryConfigurationSource source = FactoryConfigurationSource.Clone, string branch = "main")
    {
        lock (_gate) _files[alias] = new FactoryFileRead(source, text, commit, branch);
    }

    public void Answer(string alias, FactoryFileRead read)
    {
        lock (_gate) _files[alias] = read;
    }

    public Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Reads++;
            return Task.FromResult(_files.GetValueOrDefault(repositoryAlias) ?? new FactoryFileRead(FactoryConfigurationSource.None, null, "c0", "main"));
        }
    }

    private readonly Dictionary<(string Alias, string Commit), FactoryFileRead> _atCommit = [];

    /// <summary>The clone holds <paramref name="read"/> at <paramref name="commit"/>; any other
    /// commit is one it does not know.</summary>
    public void AnswerAt(string alias, string commit, FactoryFileRead read)
    {
        lock (_gate) _atCommit[(alias, commit)] = read;
    }

    public Task<FactoryFileRead> ReadAtCommitAsync(string repositoryAlias, string commit, CancellationToken cancellationToken = default)
    {
        lock (_gate) return Task.FromResult(_atCommit.GetValueOrDefault((repositoryAlias, commit)) ?? FactoryFileRead.Unreadable);
    }
}
