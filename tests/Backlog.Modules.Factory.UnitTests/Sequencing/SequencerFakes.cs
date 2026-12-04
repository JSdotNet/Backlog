using System.Text.Json;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>The configuration port holding one live version per alias.</summary>
internal sealed class FakeConfigurations : IFactoryConfigurations
{
    public Dictionary<string, FactoryConfigurationRecord> Records { get; } = new(StringComparer.Ordinal);

    public void Hold(string alias, string configuration, int version = 1)
    {
        var versions = Enumerable.Range(1, version)
            .Select(number => new FactoryConfigurationVersion(number, configuration, "Job", DateTimeOffset.UnixEpoch))
            .ToList();
        Records[alias] = new FactoryConfigurationRecord(Guid.NewGuid(), alias, versions, null, DateTimeOffset.UnixEpoch);
    }

    public FactoryConfigurationRecord? Get(string repositoryAlias) => Records.GetValueOrDefault(repositoryAlias);

    public FactoryConfigurationRecord Open(string repositoryAlias, string by) => throw new NotSupportedException();

    public FactorySaveResult Save(string repositoryAlias, string configuration, string by) => throw new NotSupportedException();

    public FactorySaveResult Revert(string repositoryAlias, int version, string by) => throw new NotSupportedException();
}

/// <summary>The autonomy port answering one record, read-only as the sequencer uses it.</summary>
internal sealed class FakeAutonomy : IFactoryAutonomy
{
    public AutonomyRecord Record { get; set; } = AutonomyRecord.Default("example");

    public AutonomyRecord Get(string repositoryAlias) => Record;

    public Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public AutonomySettingsResult SaveSettings(string repositoryAlias, AutonomyLimits limits, AutonomySwitches switches, AutonomyReviewer reviewer, bool autoMerge, IReadOnlyList<string> protectedPaths, string by) =>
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

    public Task<RunBranches> ReadBranchesAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult(Branches);

    public Task<IReadOnlyList<string>?> ReadChangedPathsAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default) =>
        Task.FromResult(Changed);

    public Task<string?> ReadStackConfigAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult(StackConfig);
}

/// <summary>The run's record as the delivery surface keeps it.</summary>
internal sealed class FakeRunRecords : IRunRecords
{
    public RunRecord? Record { get; set; } = new(["Update Base", "Scope", "Implement", "Review", "Build & Test", "Verify", "Spec Check", "Ready", "Personal Validation", "Create Pull Request", "Report Back", "Summary"], "feature", null);

    public List<(string Approval, string Note)> Recorded { get; } = [];

    public Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult(Record);

    public Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default)
    {
        Recorded.Add((approval, note));
        return Task.CompletedTask;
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
