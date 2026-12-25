using System.Text.Json.Nodes;
using Backlog.Modules.Factory.FileSystem;
using Backlog.Modules.Factory.Git;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The sequencer's adapters (local ADR 0094 §25): a run survives a new store over the same
/// folder, and the worktree's target branch and change set are read off git — the branch's
/// upstream, never itself, and both names of a rename, committed or not.
/// </summary>
public sealed class SequencerAdapterTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("factory-sequencer-adapter-tests");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_run_kept_before_pairs_and_spent_budgets_still_loads()
    {
        // A run file written before delivery 1.45.0: a skipped gate's condition as a sentence,
        // no spent, no at, no flow.
        var store = new SequencerRunStore(() => _temp.Path);
        store.Save(new SequencerRun
        {
            RunId = "run-legacy",
            Worktree = @"D:\Repos\Example",
            Repository = "JSdotNet/Example",
            RepositoryAlias = "example",
            Version = "v1",
            Configuration = "{}",
            Level = "assisted",
            Ceiling = "assisted",
            Lane = "feature",
            Kind = "feature",
            Current = "implement",
        });
        var path = Directory.GetFiles(Path.Combine(_temp.Path, SequencerRunStore.FolderName), "*.json").Single();
        var file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        file.Remove("spent");
        file.Remove("at");
        file.Remove("flow");
        file.Remove("reason");
        file["skipped"] = JsonNode.Parse("""[{"step":"spec-approval","gate":"approval","condition":"target: default-branch","reason":"Not the default branch."}]""");
        File.WriteAllText(path, file.ToJsonString());

        var read = new SequencerRunStore(() => _temp.Path).Find("run-legacy")!;

        Assert.Equal("implement", read.Current);
        Assert.Null(read.At);
        Assert.Null(read.Flow);
        Assert.Empty(read.Spent);
        var skipped = Assert.Single(read.Skipped);
        Assert.Equal("approval", skipped.Gate);
        Assert.Equal("target: default-branch", skipped.Condition!.GetValue<string>());
    }

    /// <summary>A run pinned while Backlog numbered the configuration itself kept its version as
    /// a number: it still loads, as <c>v&lt;n&gt;</c>, and keeps the record's policy — its text
    /// commits none — and its old <c>withReview</c> text still walks in turns.</summary>
    [Fact]
    public void A_run_pinned_on_a_numbered_version_still_loads_as_legacy()
    {
        var store = new SequencerRunStore(() => _temp.Path);
        store.Save(new SequencerRun
        {
            RunId = "run-numbered",
            Worktree = @"D:\Repos\Example",
            Repository = "JSdotNet/Example",
            RepositoryAlias = "example",
            Version = "placeholder",
            Configuration = """{"start":["update-base","scope"],"lanes":{}}""",
            Level = "factory",
            Ceiling = "dark",
        });
        var path = Directory.GetFiles(Path.Combine(_temp.Path, SequencerRunStore.FolderName), "*.json").Single();
        var file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        file["version"] = 7;
        file.Remove("configurationPath");
        File.WriteAllText(path, file.ToJsonString());

        var read = new SequencerRunStore(() => _temp.Path).Find("run-numbered")!;
        var record = Backlog.Modules.Factory.Contracts.AutonomyRecord.Default("example") with
        {
            AutoMerge = true,
            Limits = new Backlog.Modules.Factory.Contracts.AutonomyLimits(MergesPerDay: 9),
        };

        Assert.Equal("v7", read.Version);
        Assert.True(read.IsLegacy);
        Assert.Equal(".devbook/factory.json", read.ConfigurationPath);
        Assert.Equal(record, read.WithPinnedPolicy(record));

        store.Save(read);
        Assert.Equal("v7", JsonNode.Parse(File.ReadAllText(path))!["version"]!.GetValue<string>());
    }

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
            Version = "0123456789abcdef0123456789abcdef01234567",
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
        run.Skipped.Add(new SkippedStep("spec-approval", null, "approval", new JsonObject { ["target"] = "default-branch" }, "Not the default branch."));
        run.Skipped.Add(new SkippedStep("plan", new JsonObject { ["kinds"] = new JsonArray("create") }, null, null, "Its when does not hold."));
        run.Spent["review"] = 1;
        run.At = new SequencerPair("implement", "review", "sliced");
        run.Flow = "flow-code";
        run.Informed.Add("pr-ready");
        run.Decisions["personal-validation"] = new GateDecision("approve", "Ok", "approve", null, "stand-in", "openai", "gpt-6", run.GateReachedAt.Value);
        run.Decisions["earlier-validation"] = new GateDecision(
            "approve", "Ok", null, null, "project-manager", "anthropic", "claude-opus-5-5", run.GateReachedAt.Value,
            new RunQueueApproval("plan +factory", new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(2))));

        new SequencerRunStore(() => _temp.Path).Save(run);
        var read = new SequencerRunStore(() => _temp.Path).Find(run.RunId)!;

        Assert.Equal(run.EntryId, read.EntryId);
        Assert.Equal(run.Version, read.Version);
        Assert.False(read.IsLegacy);
        Assert.Equal("personal-validation", read.Current);
        Assert.Equal(2, read.Passes["review"]);
        Assert.Equal("clean", read.PhaseOutcomes["phase-review"]);
        Assert.Equal(
            run.Skipped.Select(passed => (passed.ToAnswer().ToJsonString(), passed.Reason)),
            read.Skipped.Select(passed => (passed.ToAnswer().ToJsonString(), passed.Reason)));
        Assert.Equal(1, read.Spent["review"]);
        Assert.Equal(run.At, read.At);
        Assert.Equal("flow-code", read.Flow);
        Assert.Equal(["pr-ready"], read.Informed);
        Assert.Equal(run.Decisions["personal-validation"], read.Decisions["personal-validation"]);
        Assert.Equal(run.Decisions["earlier-validation"], read.Decisions["earlier-validation"]);
        Assert.Equal(TimeSpan.FromHours(2), read.Decisions["earlier-validation"].Queued!.ApprovedAt.Offset);
        Assert.Equal(run.GateReachedAt, read.GateReachedAt);

        var path = Directory.GetFiles(Path.Combine(_temp.Path, SequencerRunStore.FolderName), "*.json").Single();
        var file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(file["decisions"]!["earlier-validation"]!.AsObject().Remove("queued"));
        File.WriteAllText(path, file.ToJsonString());
        Assert.Equal(
            run.Decisions["earlier-validation"] with { Queued = null },
            new SequencerRunStore(() => _temp.Path).Find(run.RunId)!.Decisions["earlier-validation"]);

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
    public async Task The_branchs_gh_merge_base_is_the_target_before_its_upstream()
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["symbolic-ref --quiet --short HEAD"] = new(0, "plan-orchestrator/entry-3\n"),
            ["config --get branch.plan-orchestrator/entry-3.gh-merge-base"] = new(0, "plan/orchestrator\n"),
            ["rev-parse --abbrev-ref --symbolic-full-name @{upstream}"] = new(0, "origin/main\n"),
            ["symbolic-ref --quiet --short refs/remotes/origin/HEAD"] = new(0, "origin/main\n"),
        }));

        Assert.Equal(new RunBranches("plan/orchestrator", "main"), await workspace.ReadBranchesAsync(_temp.Path, Cancellation));
    }

    [Fact]
    public async Task A_branch_with_no_upstream_reads_its_gh_merge_base_as_the_target()
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["symbolic-ref --quiet --short HEAD"] = new(0, "orchestrator/fix-12\n"),
            ["config --get branch.orchestrator/fix-12.gh-merge-base"] = new(0, "main\n"),
            ["symbolic-ref --quiet --short refs/remotes/origin/HEAD"] = new(0, "origin/main\n"),
        }));

        Assert.Equal(new RunBranches("main", "main"), await workspace.ReadBranchesAsync(_temp.Path, Cancellation));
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
    public async Task The_change_size_counts_both_names_of_a_rename_and_every_line()
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["status --porcelain=v1 -z --untracked-files=all --ignore-submodules=none"] = new(0, string.Empty),
            ["rev-parse HEAD"] = new(0, "abc123\n"),
            ["diff --raw -z --no-renames --no-textconv --no-relative --ignore-submodules=none origin/main...HEAD"] = new(0, ":100644 000000 1 0 D\0a.md\0:000000 100644 0 1 A\0docs/b c.md\0"),
            ["diff --numstat -z --no-renames --no-textconv --no-relative --ignore-submodules=none origin/main...HEAD"] = new(0, "0\t2\ta.md\02\t0\tdocs/b c.md\0"),
        }));

        var size = await workspace.ReadChangeSizeAsync(_temp.Path, "main", Cancellation);

        Assert.Equal(["a.md", "docs/b c.md"], size!.Paths);
        Assert.Equal(4, size.Lines);
        Assert.Equal("abc123", size.Head);
    }

    [Theory]
    [InlineData(" M a.md\0", ":100644 100644 1 2 M\0b.md\0", "1\t1\tb.md\0", "main")]
    [InlineData("", ":100644 100644 1 2 M\0b.md\0", "-\t-\tb.png\0", "main")]
    [InlineData("", ":100644 100644 1 2 M\0b.md\0", null, "main")]
    [InlineData("", ":100644 100644 1 2 M\0b.md\0", "1\t1\tb.md\0", null)]
    [InlineData("", ":160000 160000 1 2 M\0vendor\0", "1\t1\tvendor\0", "main")]
    [InlineData("", ":000000 120000 0 2 A\0link\0", "1\t0\tlink\0", "main")]
    [InlineData("", ":100644 100755 1 1 M\0b.sh\0", "0\t0\tb.sh\0", "main")]
    public async Task A_change_that_cannot_be_measured_has_no_size(string status, string raw, string? numstat, string? target)
    {
        var workspace = new GitRunWorkspace(Git(new()
        {
            ["status --porcelain=v1 -z --untracked-files=all --ignore-submodules=none"] = new(0, status),
            ["rev-parse HEAD"] = new(0, "abc123\n"),
            ["diff --raw -z --no-renames --no-textconv --no-relative --ignore-submodules=none origin/main...HEAD"] = new(0, raw),
            ["diff --numstat -z --no-renames --no-textconv --no-relative --ignore-submodules=none origin/main...HEAD"] = new(numstat is null ? 128 : 0, numstat ?? string.Empty),
        }));

        Assert.Null(await workspace.ReadChangeSizeAsync(_temp.Path, target, Cancellation));
    }

    [Fact]
    public async Task A_file_at_a_commit_is_gits_show_and_null_when_absent_or_unreadable()
    {
        const string Sha = "0123456789abcdef0123456789abcdef01234567";
        var workspace = new GitRunWorkspace(Git(new()
        {
            [$"show {Sha}:.devbook/factory.json"] = new(0, "{ \"start\": [] }"),
        }));

        Assert.Equal("{ \"start\": [] }", await workspace.ReadFileAtCommitAsync(_temp.Path, Sha, ".devbook/factory.json", Cancellation));
        Assert.Null(await workspace.ReadFileAtCommitAsync(_temp.Path, "fedcba9876543210fedcba9876543210fedcba98", ".devbook/factory.json", Cancellation));
        Assert.Null(await workspace.ReadFileAtCommitAsync(_temp.Combine("missing"), Sha, ".devbook/factory.json", Cancellation));
    }

    /// <summary>Only an object id reaches git: a ref, an option or a range is never asked.</summary>
    [Theory]
    [InlineData("HEAD")]
    [InlineData("--output=x")]
    [InlineData("main..HEAD")]
    [InlineData("abc")]
    public async Task A_commit_that_is_no_object_id_is_never_passed_to_git(string commit)
    {
        var asked = 0;
        var workspace = new GitRunWorkspace((_, _) =>
        {
            asked++;
            return Task.FromResult(new GitOutput(0, "{}"));
        });

        Assert.Null(await workspace.ReadFileAtCommitAsync(_temp.Path, commit, ".devbook/factory.json", Cancellation));
        Assert.Equal(0, asked);
    }

    [Theory]
    [InlineData("https://github.com/JSdotNet/Backlog.git\n", "JSdotNet/Backlog")]
    [InlineData("https://github.com/JSdotNet/Backlog", "JSdotNet/Backlog")]
    [InlineData("git@github.com:JSdotNet/Backlog.git", "JSdotNet/Backlog")]
    [InlineData("ssh://git@github.com/JSdotNet/Backlog.git", "JSdotNet/Backlog")]
    [InlineData("git@github.com:Backlog.git", null)]
    public async Task The_origin_remote_reads_as_owner_and_name(string url, string? expected)
    {
        var workspace = new GitRunWorkspace(Git(new() { ["remote get-url origin"] = new(0, url) }));

        Assert.Equal(expected, await workspace.ReadOriginRepositoryAsync(_temp.Path, Cancellation));
    }

    [Fact]
    public async Task No_origin_or_no_worktree_reads_null()
    {
        var workspace = new GitRunWorkspace(Git(new()));

        Assert.Null(await workspace.ReadOriginRepositoryAsync(_temp.Path, Cancellation));
        Assert.Null(await new GitRunWorkspace(Git(new() { ["remote get-url origin"] = new(0, "https://github.com/a/b") })).ReadOriginRepositoryAsync(_temp.Combine("missing"), Cancellation));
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
