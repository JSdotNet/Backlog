using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;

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

    /// <summary>The repository commits <paramref name="text"/>, and <paramref name="config"/> as
    /// its <c>.devbook/config.json</c>, at <paramref name="commit"/>.</summary>
    public void Commit(string alias, string text, string commit = "c1", FactoryConfigurationSource source = FactoryConfigurationSource.Clone, string branch = "main", string? config = null)
    {
        lock (_gate) _files[alias] = new FactoryFileRead(source, text, commit, branch, config);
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

/// <summary>The proposals port as Repository Management would answer it: each pull request
/// opened gets the next number, each commit the next head, a test sets the state a pending pull
/// request reads and can make GitHub refuse. Every call is kept, in order.</summary>
internal sealed class FakeProposals : IFactoryProposals
{
    private readonly Lock _gate = new();
    private int _next;
    private int _heads;

    /// <param name="firstNumber">The number the first pull request opened gets.</param>
    public FakeProposals(int firstNumber = 41) => _next = firstNumber;

    /// <summary>When set, every open and commit is refused with this sentence.</summary>
    public string? Refuses { get; set; }

    /// <summary>The state every pending pull request reads.</summary>
    public FactoryPendingState State { get; set; } = FactoryPendingState.Open;

    public List<(string Alias, string Branch, string Configuration, string CommitMessage, string Title, string Body)> Opened { get; } = [];

    public List<(FactoryPendingPullRequest Pending, string Configuration, string CommitMessage)> Commits { get; } = [];

    public int StateReads { get; private set; }

    public Task<Result<FactoryProposal>> OpenAsync(string repositoryAlias, string branch, string configuration, string commitMessage, string title, string body, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Refuses is { } refusal) return Task.FromResult(Result.Failure<FactoryProposal>(new Error("test.refused", refusal)));

            Opened.Add((repositoryAlias, branch, configuration, commitMessage, title, body));
            var number = _next++;
            return Task.FromResult(Result.Success(new FactoryProposal("JSdotNet/Backlog", number, $"https://github.com/JSdotNet/Backlog/pull/{number}")));
        }
    }

    public Task<Result<string>> CommitAsync(FactoryPendingPullRequest pending, string configuration, string commitMessage, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Refuses is { } refusal) return Task.FromResult(Result.Failure<string>(new Error("test.refused", refusal)));

            Commits.Add((pending, configuration, commitMessage));
            return Task.FromResult(Result.Success($"head{++_heads}"));
        }
    }

    public Task<FactoryPendingState> ReadStateAsync(FactoryPendingPullRequest pending, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            StateReads++;
            return Task.FromResult(State);
        }
    }
}

/// <summary>The autonomy record store over a dictionary, for the use cases that read the record
/// beside the configuration — the export takes its policy.</summary>
internal sealed class InMemoryFactoryAutonomyStore : IFactoryAutonomyStore
{
    private readonly Dictionary<string, AutonomyRecord> _records = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public AutonomyRecord? Read(string repositoryAlias)
    {
        lock (_gate) return _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
    }

    public AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change)
    {
        lock (_gate)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _records[key] = next;
            return next;
        }
    }

    public IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate) return [.. _records.Values.Where(record => record.UpdatedAt > watermark).OrderBy(record => record.UpdatedAt)];
    }
}
