using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.Sessions;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sequencing;

/// <summary>
/// <c>start_run</c>'s sequencing half (local ADR 0081 §2 and §4): nothing while the
/// <c>factory</c> flag is off, so the run follows the built-in order; with it on, a repository
/// the registry does not know or a refused start comes back as the refusal, with its code.
/// </summary>
public sealed class FactoryRunSequencerTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly Features _features = new();

    private FactoryRunSequencer Sequencer() => new(
        new FactorySequencing(
            new NoConfigurations(), new DefaultAutonomy(), new NoRuns(), new NoWorkspace(), new NoRecords(), new NoEntries(), new UnavailableStandInReviewer()),
        repository => repository == "JSdotNet/Example" ? ("example", "JSdotNet/Example") : null,
        _features);

    [Fact]
    public async Task With_the_flag_off_start_run_is_not_sequenced()
    {
        Assert.Null(await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Example", "example", null, Cancellation));
    }

    [Fact]
    public async Task With_the_flag_on_an_unknown_repository_or_a_refused_start_is_the_refusal()
    {
        _features.On = true;

        var unknown = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Unknown", "unknown", null, Cancellation);
        var none = await Sequencer().StartAsync(@"D:\Repos\Example", "run-1", "JSdotNet/Example", "example", null, Cancellation);

        Assert.Null(unknown!.Answer);
        Assert.Contains("JSdotNet/Unknown", unknown.Refusal, StringComparison.Ordinal);
        Assert.Null(none!.Answer);
        Assert.StartsWith("sequencer.no_configuration: ", none.Refusal, StringComparison.Ordinal);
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
    }

    private sealed class DefaultAutonomy : IFactoryAutonomy
    {
        public AutonomyRecord Get(string repositoryAlias) => AutonomyRecord.Default(repositoryAlias);

        public Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public AutonomySettingsResult SaveSettings(string repositoryAlias, AutonomyLimits limits, AutonomySwitches switches, AutonomyReviewer reviewer, bool autoMerge, IReadOnlyList<string> protectedPaths, string by) =>
            throw new NotSupportedException();
    }

    private sealed class NoRuns : ISequencerRunStore
    {
        public SequencerRun? Find(string runId) => null;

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
    }

    private sealed class NoRecords : IRunRecords
    {
        public Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult<RunRecord?>(null);

        public Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoEntries : IEntryStatusMover
    {
        public Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    }
}
