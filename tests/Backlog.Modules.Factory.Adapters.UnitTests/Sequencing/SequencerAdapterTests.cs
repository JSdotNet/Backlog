using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Git;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sequencing;

/// <summary>
/// The sequencer's adapters (local ADR 0081 §4): a run survives a new store over the same
/// folder, and the worktree's target branch and change set are read off git — the branch's
/// upstream, never itself, and both names of a rename, committed or not.
/// </summary>
public sealed class SequencerAdapterTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("factory-sequencer-adapter-tests");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_run_survives_a_new_store_over_the_same_folder()
    {
        var run = new SequencerRun
        {
            RunId = "run-mx8g3ryr-k2uvtq",
            Worktree = @"D:\Repos\Example",
            Repository = "JSdotNet/Example",
            RepositoryAlias = "example",
            EntryId = Guid.NewGuid(),
            Version = 2,
            Configuration = """{"start":["update-base","scope"]}""",
            Level = "factory",
            Ceiling = "dark",
            TargetBranch = "plan/factory",
            DefaultBranch = "main",
            Kind = "feature",
            Lane = "feature",
            Current = "personal-validation",
            GateReachedAt = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
        };
        run.Passes["review"] = 2;
        run.PhaseOutcomes["phase-review"] = "clean";
        run.Skipped.Add(new SkippedGate("spec-approval", "approval", "target: default-branch", "Not the default branch."));
        run.Informed.Add("pr-ready");
        run.Decisions["personal-validation"] = new GateDecision("approve", "Ok", "approve", null, "stand-in", "openai", "gpt-6", run.GateReachedAt.Value);

        new SequencerRunStore(() => _temp.Path).Save(run);
        var read = new SequencerRunStore(() => _temp.Path).Find(run.RunId)!;

        Assert.Equal(run.EntryId, read.EntryId);
        Assert.Equal("personal-validation", read.Current);
        Assert.Equal(2, read.Passes["review"]);
        Assert.Equal("clean", read.PhaseOutcomes["phase-review"]);
        Assert.Equal(run.Skipped, read.Skipped);
        Assert.Equal(["pr-ready"], read.Informed);
        Assert.Equal(run.Decisions["personal-validation"], read.Decisions["personal-validation"]);
        Assert.Equal(run.GateReachedAt, read.GateReachedAt);
        Assert.Single(Directory.GetFiles(Path.Combine(_temp.Path, SequencerRunStore.FolderName), "*.json"));
        Assert.Null(new SequencerRunStore(() => _temp.Path).Find("run-other"));
    }

    [Fact]
    public async Task The_target_is_the_upstream_with_its_remote_stripped_and_the_default_origins_head()
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["symbolic-ref --quiet --short HEAD"] = new(0, "factory-configuration/03fa\n"),
            ["rev-parse --abbrev-ref --symbolic-full-name @{upstream}"] = new(0, "origin/plan/factory-configuration\n"),
            ["symbolic-ref --quiet --short refs/remotes/origin/HEAD"] = new(0, "origin/main\n"),
        }));

        var branches = await workspace.ReadBranchesAsync(_temp.Path, Cancellation);

        Assert.Equal(new RunBranches("plan/factory-configuration", "main"), branches);
    }

    [Fact]
    public async Task A_branch_tracking_itself_or_nothing_has_no_known_target()
    {
        var itself = new GitRunWorkspace(Git(new()
        {
            ["symbolic-ref --quiet --short HEAD"] = new(0, "feature/x"),
            ["rev-parse --abbrev-ref --symbolic-full-name @{upstream}"] = new(0, "origin/feature/x"),
            ["symbolic-ref --quiet --short refs/remotes/origin/HEAD"] = new(0, "origin/main"),
        }));
        var none = new GitRunWorkspace(Git(new()));

        Assert.Equal(new RunBranches(null, "main"), await itself.ReadBranchesAsync(_temp.Path, Cancellation));
        Assert.Equal(RunBranches.Unknown, await none.ReadBranchesAsync(_temp.Path, Cancellation));
        Assert.Equal(RunBranches.Unknown, await itself.ReadBranchesAsync(_temp.Combine("missing"), Cancellation));
    }

    [Fact]
    public async Task The_change_set_is_the_branchs_diff_and_the_working_tree_with_both_names_of_a_rename()
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["diff --name-status -z -M origin/main...HEAD"] = new(0, "M\0src/App.cs\0R100\0src/Old.cs\0src/New.cs\0"),
            ["status --porcelain=v1 -z --untracked-files=all"] = new(0, " M infra/main.bicep\0?? docs/a b.md\0?? docs/caf\u00e9.md\0R  y.txt\0x.txt\0"),
        }));

        var changed = await workspace.ReadChangedPathsAsync(_temp.Path, "main", Cancellation);

        Assert.Equal(["docs/a b.md", "docs/caf\u00e9.md", "infra/main.bicep", "src/App.cs", "src/New.cs", "src/Old.cs", "x.txt", "y.txt"], changed);
    }

    [Fact]
    public async Task A_target_without_a_remote_branch_is_diffed_locally_and_an_unreadable_change_set_is_null()
    {
        var local = new GitRunWorkspace(Git(new()
        {
            ["diff --name-status -z -M main...HEAD"] = new(0, "A\0README.md\0"),
            ["status --porcelain=v1 -z --untracked-files=all"] = new(0, string.Empty),
        }));
        var broken = new GitRunWorkspace(Git(new()));

        Assert.Equal(["README.md"], await local.ReadChangedPathsAsync(_temp.Path, "main", Cancellation));
        Assert.Null(await broken.ReadChangedPathsAsync(_temp.Path, "main", Cancellation));
        Assert.Null(await local.ReadChangedPathsAsync(_temp.Path, null, Cancellation));
    }

    [Fact]
    public async Task The_stack_config_is_read_from_the_worktree_or_null_without_one()
    {
        var workspace = new GitRunWorkspace(Git(new()));

        Assert.Null(await workspace.ReadStackConfigAsync(_temp.Path, Cancellation));

        Directory.CreateDirectory(_temp.Combine(".devbook"));
        await File.WriteAllTextAsync(_temp.Combine(".devbook", "config.json"), """{"policy":{}}""", Cancellation);

        Assert.Equal("""{"policy":{}}""", await workspace.ReadStackConfigAsync(_temp.Path, Cancellation));
    }

    /// <summary>A git that answers the given commands, keyed by their arguments after
    /// <c>-C &lt;worktree&gt;</c>, and fails every other.</summary>
    private static Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>> Git(Dictionary<string, GitOutput> answers) =>
        (arguments, _) => Task.FromResult(
            answers.TryGetValue(string.Join(' ', arguments.Skip(2)), out var output) ? output : new GitOutput(128, string.Empty));
}
