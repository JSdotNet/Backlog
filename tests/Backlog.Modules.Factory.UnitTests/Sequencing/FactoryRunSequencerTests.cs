using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sessions;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// <c>start_run</c>'s sequencing half (local ADR 0094 §23 and §25): nothing while the
/// <c>factory</c> flag is off, so the run follows the built-in order; with it on, a repository
/// the registry does not know or a refused start comes back as the refusal, with its code.
/// </summary>
public sealed class FactoryRunSequencerTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly Features _features = new();

    private readonly Runs _runs = new();

    /// <summary>The worktree's origin as owner/name, or null for none.</summary>
    private string? _origin;

    private FactoryRunSequencer Sequencer() => new(
        new FactorySequencing(
            new NoConfigurations(), new DefaultAutonomy(), _runs, new NoWorkspace(), new NoRecords(), new NoEntries(), new UnavailableStandInReviewer()),
        repository => repository == "JSdotNet/Example" ? ("example", "JSdotNet/Example") : null,
        _features,
        (_, _) => Task.FromResult(_origin));

    [Fact]
    public async Task With_the_flag_off_start_run_is_not_sequenced()
    {
        Assert.Null(await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Example", "flow-code", FactoryConfigurationFile.Path, "c1", null, null, Cancellation));
    }

    [Fact]
    public async Task With_the_flag_on_an_unknown_repository_or_a_refused_start_is_the_refusal()
    {
        _features.On = true;

        var unknown = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Unknown", "flow-code", FactoryConfigurationFile.Path, "c1", null, null, Cancellation);
        var unnamed = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", null, "flow-code", FactoryConfigurationFile.Path, "c1", null, null, Cancellation);
        var none = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Example", "flow-code", FactoryConfigurationFile.Path, "c1", null, null, Cancellation);
        var alias = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Example", "flow-code", "example", "c1", null, null, Cancellation);

        Assert.Null(unknown!.Answer);
        Assert.Contains("JSdotNet/Unknown", unknown.Refusal, StringComparison.Ordinal);
        Assert.StartsWith("sequencer.no_repository: ", unnamed!.Refusal, StringComparison.Ordinal);
        Assert.Contains("origin", unnamed.Refusal, StringComparison.Ordinal);
        Assert.Null(none!.Answer);
        Assert.StartsWith("sequencer.no_configuration: ", none.Refusal, StringComparison.Ordinal);
        Assert.StartsWith("sequencer.configuration_mismatch: ", alias!.Refusal, StringComparison.Ordinal);
    }

    /// <summary>An attended run may leave out <c>repo</c>: the worktree's origin names the
    /// repository then, so the start reaches the sequencer — here refused for the file it does
    /// not find, not for a missing repository.</summary>
    [Fact]
    public async Task Without_repo_the_worktrees_origin_names_the_repository()
    {
        _features.On = true;
        _origin = "JSdotNet/Example";

        var answer = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", null, "flow-code", FactoryConfigurationFile.Path, "c1", null, null, Cancellation);

        Assert.StartsWith("sequencer.no_configuration: JSdotNet/Example ", answer!.Refusal, StringComparison.Ordinal);
    }

    /// <summary>A resumed session that leaves out <c>repo</c> reattaches to the run pinned under
    /// its id, on the repository that run recorded, whatever the worktree's origin says.</summary>
    [Fact]
    public async Task Without_repo_a_reattach_finds_the_repository_the_run_pinned()
    {
        _features.On = true;
        _origin = null;
        _runs.Pinned = new SequencerRun
        {
            RunId = "run-1",
            Worktree = @"D:\Repos\Example",
            Repository = "JSdotNet/Example",
            RepositoryAlias = "example",
            Version = "0123456789abcdef0123456789abcdef01234567",
            Configuration = """{"start":["update-base","scope"],"lanes":{}}""",
            Level = "assisted",
            Ceiling = "assisted",
        };

        var answer = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", null, "flow-code", FactoryConfigurationFile.Path, null, null, null, Cancellation);

        Assert.Null(answer!.Refusal);
        Assert.True(answer.Answer!["resumed"]!.GetValue<bool>());
        Assert.Equal("update-base", answer.Answer["step"]!.GetValue<string>());
    }

    /// <summary>With the flag off no stage report is held back for a project manager.</summary>
    [Fact]
    public async Task With_the_flag_off_no_personal_validation_is_held()
    {
        Assert.Null(await Sequencer().ProjectManagerHoldAsync(@"D:\Repos\Example", "run-1", Cancellation));
    }

    [Fact]
    public async Task With_the_flag_on_a_run_the_factory_does_not_sequence_is_not_held()
    {
        _features.On = true;

        Assert.Null(await Sequencer().ProjectManagerHoldAsync(@"D:\Repos\Example", "run-unknown", Cancellation));
    }

    /// <summary>The flow a run follows comes from start_run's skill id, with or without its
    /// plugin's prefix; any other skill names none, and the kind alone picks the lane.</summary>
    [Theory]
    [InlineData("flow-code", "flow-code")]
    [InlineData("delivery:flow-spec", "flow-spec")]
    [InlineData(" flow-spec ", "flow-spec")]
    [InlineData("schedule-run", null)]
    [InlineData("", null)]
    public void The_flow_is_the_skill_ids(string skillId, string? flow)
    {
        Assert.Equal(flow, FactoryRunSequencer.FlowOf(skillId));
    }

    private sealed class Features : IAppFeatureSettings
    {
        public bool On { get; set; }

        public event Action? Changed { add { } remove { } }

        public AppFeatureSettings Current => throw new NotSupportedException();

        public string SettingsPath => string.Empty;

        public bool IsEnabled(string key) => On && key == FactoryFeatures.Factory;

        public string? SetEnabled(string key, bool enabled) => throw new NotSupportedException();
    }

    private sealed class NoConfigurations : IFactoryConfigurations
    {
        public Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FactoryConfigurationRead(repositoryAlias, FactoryConfigurationSource.None, null, null, null, [], null, null, null));

        public Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class DefaultAutonomy : IFactoryAutonomy
    {
        public AutonomyRecord Get(string repositoryAlias) => AutonomyRecord.Default(repositoryAlias);

        public Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public AutonomyRecord GetEdited(string repositoryAlias) => Get(repositoryAlias);

        public Task<AutonomySettingsResult> SavePolicyAsync(string repositoryAlias, AutonomyLimits limits, AutonomySwitches switches, AutonomyReviewer reviewer, bool autoMerge, string by, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public AutonomySettingsResult SaveProtectedPaths(string repositoryAlias, IReadOnlyList<string> protectedPaths, string by) =>
            throw new NotSupportedException();
    }

    /// <summary>No run, or the one run a test pinned.</summary>
    private sealed class Runs : ISequencerRunStore
    {
        public SequencerRun? Pinned { get; set; }

        public SequencerRun? Find(string runId) => Pinned?.RunId == runId ? Pinned : null;

        public void Save(SequencerRun run) { }

        public IReadOnlyList<SequencerRun> List() => [];

        public IReadOnlyList<SequencerRun> ListOpen() => [];
    }

    private sealed class NoWorkspace : IRunWorkspace
    {
        public Task<RunBranches> ReadBranchesAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult(RunBranches.Unknown);

        public Task<IReadOnlyList<string>?> ReadChangedPathsAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>?>(null);

        public Task<string?> ReadStackConfigAsync(string worktree, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

        public Task<string?> ReadFileAtCommitAsync(string worktree, string commit, string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }

    private sealed class NoRecords : IRunRecords
    {
        public Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult<RunRecord?>(null);

        public IRunRecordWatch Watch(string worktree, string runId) => throw new NotSupportedException();

        public Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class NoEntries : IEntryStatusMover
    {
        public Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    }
}
