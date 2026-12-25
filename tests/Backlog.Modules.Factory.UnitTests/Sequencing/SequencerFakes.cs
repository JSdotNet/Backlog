using System.Text.Json;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>The configuration port answering one committed file per alias, read from a clone;
/// an alias it holds nothing for commits no file.</summary>
internal sealed class FakeConfigurations : IFactoryConfigurations
{
    public Dictionary<string, FactoryConfigurationRead> Reads { get; } = new(StringComparer.Ordinal);

    /// <summary>The repository commits <paramref name="configuration"/> at
    /// <paramref name="commit"/>.</summary>
    public void Hold(string alias, string configuration, string commit = "c1") =>
        Reads[alias] = new FactoryConfigurationRead(
            alias, FactoryConfigurationSource.Clone, configuration, commit, "main",
            Backlog.Modules.Factory.Checking.FactoryChecker.Check(configuration), null, null, null);

    public Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult(Reads.GetValueOrDefault(repositoryAlias)
            ?? new FactoryConfigurationRead(repositoryAlias, FactoryConfigurationSource.None, Backlog.Modules.Factory.Checking.FactoryContractResources.DefaultLanes, "c0", "main", [], null, null, null));

    public Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>The autonomy port answering one record, read-only as the sequencer uses it.</summary>
internal sealed class FakeAutonomy : IFactoryAutonomy
{
    public AutonomyRecord Record { get; set; } = AutonomyRecord.Default("example");

    public AutonomyRecord Get(string repositoryAlias) => Record;

    public Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public AutonomyRecord GetEdited(string repositoryAlias) => Get(repositoryAlias);

    public Task<AutonomySettingsResult> SavePolicyAsync(string repositoryAlias, AutonomyLimits limits, AutonomySwitches switches, AutonomyReviewer reviewer, bool autoMerge, string by, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public AutonomySettingsResult SaveProtectedPaths(string repositoryAlias, IReadOnlyList<string> protectedPaths, string by) =>
        throw new NotSupportedException();
}

/// <summary>The run store over a dictionary, round-tripping through JSON as the file store
/// does, so nothing passes that only survives in memory.</summary>
internal sealed class InMemoryRunStore : ISequencerRunStore
{
    private readonly Dictionary<string, string> _runs = new(StringComparer.Ordinal);

    public int Saves { get; private set; }

    public SequencerRun? Find(string runId) =>
        _runs.TryGetValue(runId, out var json) ? JsonSerializer.Deserialize<SequencerRun>(json) : null;

    public void Save(SequencerRun run)
    {
        _runs[run.RunId] = JsonSerializer.Serialize(run);
        Saves++;
    }

    public IReadOnlyList<SequencerRun> List() => [.. _runs.Values.Select(json => JsonSerializer.Deserialize<SequencerRun>(json)!)];

    public IReadOnlyList<SequencerRun> ListOpen() =>
        [.. _runs.Values.Select(json => JsonSerializer.Deserialize<SequencerRun>(json)!).Where(run => !run.Done)];
}

/// <summary>A worktree whose branches, change set and stack config the test sets.</summary>
internal sealed class FakeWorkspace : IRunWorkspace
{
    public RunBranches Branches { get; set; } = new("plan/factory", "main");

    public IReadOnlyList<string>? Changed { get; set; } = ["src/App.cs"];

    public string? StackConfig { get; set; }

    public ChangeSize? Size { get; set; }

    public Task<ChangeSize?> ReadChangeSizeAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default) => Task.FromResult(Size);

    public Task<RunBranches> ReadBranchesAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult(Branches);

    /// <summary><see cref="Changed"/>, or null with no target branch to diff against, as git's reads.</summary>
    public Task<IReadOnlyList<string>?> ReadChangedPathsAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default) =>
        Task.FromResult(targetBranch is null ? null : Changed);

    public Task<string?> ReadStackConfigAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult(StackConfig);

    /// <summary>The files the worktree's repository holds, by commit then path; any other reads
    /// null, as an absent file or a commit git does not know does.</summary>
    public Dictionary<(string Commit, string Path), string> Files { get; } = [];

    public Task<string?> ReadFileAtCommitAsync(string worktree, string commit, string path, CancellationToken cancellationToken = default) =>
        Task.FromResult(Files.GetValueOrDefault((commit, path)));
}

/// <summary>The run's record as the delivery surface keeps it.</summary>
internal sealed class FakeRunRecords : IRunRecords
{
    public RunRecord? Record { get; set; } = new(["Update Base", "Scope", "Implement", "Review", "Build & Test", "Verify", "Spec Check", "Ready", "Personal Validation", "Create Pull Request", "Report Back", "Summary"], "feature", null);

    public List<(string Approval, string Note)> Recorded { get; } = [];

    /// <summary>What a read outside a watch answers where it differs from <see cref="Record"/>,
    /// as when a watch missed one of the run's files; null when it does not differ.</summary>
    public RunRecord? FullRecord { get; set; }

    /// <summary>How many times the record was read outside a watch.</summary>
    public int Reads { get; private set; }

    /// <summary>How many watches were opened.</summary>
    public int Watches { get; private set; }

    /// <summary>How many times any watch was read.</summary>
    public int WatchReads { get; private set; }

    /// <summary>How many reads have reached the hold.</summary>
    public int HeldReads { get; private set; }

    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _heldRun;

    /// <summary>The next read of <paramref name="runId"/>'s record, watched or not, waits until
    /// <see cref="Release"/>; the reads after it do not.</summary>
    public void Hold(string runId) => _heldRun = runId;

    public void Release() => _released.SetResult();

    public Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default)
    {
        Reads++;
        return AnswerAsync(runId, FullRecord ?? Record, cancellationToken);
    }

    public IRunRecordWatch Watch(string worktree, string runId)
    {
        Watches++;
        return new RecordWatch(this, runId);
    }

    /// <summary>The record as it stood when the read began, as a slow disk would answer it.</summary>
    private async Task<RunRecord?> AnswerAsync(string runId, RunRecord? record, CancellationToken cancellationToken)
    {
        if (runId == _heldRun)
        {
            _heldRun = null;
            HeldReads++;
            await _released.Task.WaitAsync(cancellationToken);
        }

        return record;
    }

    private sealed class RecordWatch(FakeRunRecords records, string runId) : IRunRecordWatch
    {
        public Task<RunRecord?> ReadAsync(CancellationToken cancellationToken = default)
        {
            records.WatchReads++;
            return records.AnswerAsync(runId, records.Record, cancellationToken);
        }
    }

    public Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default)
    {
        Recorded.Add((approval, note));
        return Task.CompletedTask;
    }

    /// <summary>Every held Personal Validation question the sequencer asked to be put to the person.</summary>
    public List<(string Worktree, string RunId)> AskedHeld { get; } = [];

    /// <summary>How many asks to answer unsettled, as a publish that fails leaves the question held.</summary>
    public int UnsettledAsks { get; set; }

    public Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default)
    {
        AskedHeld.Add((worktree, runId));
        if (UnsettledAsks <= 0) return Task.FromResult(true);

        UnsettledAsks--;
        return Task.FromResult(false);
    }
}

/// <summary>Records every entry move.</summary>
internal sealed class FakeEntries : IEntryStatusMover
{
    public List<(Guid Entry, string Status)> Moves { get; } = [];

    public Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default)
    {
        Moves.Add((entryId, status));
        return Task.FromResult<string?>(null);
    }
}

/// <summary>A stand-in reviewer answering what the test sets, counting the asks.</summary>
internal sealed class FakeReviewer : IStandInReviewer
{
    public StandInReview? Answer { get; set; }

    public int Asked { get; private set; }

    public Task<StandInReview?> ReviewAsync(StandInRequest request, CancellationToken cancellationToken = default)
    {
        Asked++;
        return Task.FromResult(Answer);
    }
}

/// <summary>The pauses over a dictionary keyed by repository, with each resume's time.</summary>
internal sealed class InMemoryPauses : IRepositoryPauses
{
    private readonly Dictionary<string, RepositoryPause> _pauses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _resumes = new(StringComparer.OrdinalIgnoreCase);

    public RepositoryPause? Find(string repository) => _pauses.GetValueOrDefault(repository);

    public IReadOnlyList<RepositoryPause> Pauses() => [.. _pauses.Values];

    public void Pause(RepositoryPause pause) => _pauses[pause.Repository] = RepositoryPause.Over(_pauses.GetValueOrDefault(pause.Repository), pause);

    public RepositoryPause? Resume(string repository, PauseCause cause, DateTimeOffset at)
    {
        if (_pauses.GetValueOrDefault(repository) is not { } pause || !RepositoryPauseRules.APauseLiftsOnlyForItsOwnCause.Check((pause.Cause, cause))) return null;

        if (pause.Beneath is { } beneath) _pauses[repository] = beneath;
        else _pauses.Remove(repository);

        if (cause == PauseCause.FailuresInARow) _resumes[repository] = at;
        return pause;
    }

    public DateTimeOffset? LastResumedAt(string repository) => _resumes.TryGetValue(repository, out var at) ? at : null;
}

/// <summary>The open pull requests the test sets — null for a count that could not be read —
/// counting the reads.</summary>
internal sealed class FakeOpenPullRequests : IOpenPullRequestCount
{
    public int? Count { get; set; }

    public int Asked { get; private set; }

    public Task<int?> CountAsync(string repository, CancellationToken cancellationToken = default)
    {
        Asked++;
        return Task.FromResult(Count);
    }
}

/// <summary>The pause notices a run or a resume sent.</summary>
internal sealed class FakePauseNotices : IMergeQueueNotices
{
    public List<RepositoryPause> FailuresPaused { get; } = [];

    public List<RepositoryPause> Resumed { get; } = [];

    public Task<string?> SpotCheckAsync(MergeNotice merge, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    public Task<SpotCheckAnswer?> ReadSpotCheckAsync(string handle, CancellationToken cancellationToken = default) => Task.FromResult<SpotCheckAnswer?>(null);

    public Task CloseSpotCheckAsync(string handle, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PausedAsync(MergeNotice merge, string reason, PauseCause held, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task FailuresPausedAsync(RepositoryPause pause, CancellationToken cancellationToken = default)
    {
        FailuresPaused.Add(pause);
        return Task.CompletedTask;
    }

    public Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default)
    {
        Resumed.Add(pause);
        return Task.CompletedTask;
    }
}
