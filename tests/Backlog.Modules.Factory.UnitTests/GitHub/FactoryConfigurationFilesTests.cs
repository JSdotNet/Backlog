using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Git;
using Backlog.Modules.Factory.GitHub;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.UnitTests.GitHub;

/// <summary>
/// Where the Factory map reads a repository's <c>.devbook/factory.json</c> (local ADR 0094 §22): the <c>HEAD</c> commit of its clone first, then the tip of its default branch on
/// GitHub, in the read that already fetches <c>.devbook/config.json</c>. A source that answers
/// that the file is not there is <c>None</c>; one that cannot answer passes on, and the last
/// one's failure is <c>Unreadable</c>, never thrown.
/// </summary>
public sealed class FactoryConfigurationFilesTests : IDisposable
{
    private const string Alias = "backlog";
    private const string Head = "0123456789abcdef0123456789abcdef01234567";

    private static readonly GitHubRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _clone = new("factory-configuration-files-clone");

    public void Dispose() => _clone.Dispose();

    /// <summary>A git that answers each argument line after <c>-C &lt;dir&gt;</c> from
    /// <paramref name="answers"/>, and fails anything else.</summary>
    private static Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>> Git(Dictionary<string, GitOutput> answers) =>
        (arguments, _) => Task.FromResult(
            answers.TryGetValue(string.Join(' ', arguments.Skip(2)), out var output) ? output : new GitOutput(128, string.Empty));

    private static Dictionary<string, GitOutput> CloneWith(string? file, string? branch = "main", string? config = null) =>
        new(StringComparer.Ordinal)
        {
            [$"ls-tree --name-only {Head} -- .devbook/config.json"] = new(0, config is null ? string.Empty : ".devbook/config.json\n"),
            [$"show {Head}:.devbook/config.json"] = new(0, config ?? string.Empty),
            ["rev-parse --verify --quiet HEAD^{commit}"] = new(0, Head + "\n"),
            ["symbolic-ref --quiet --short HEAD"] = branch is null ? new(1, string.Empty) : new(0, branch + "\n"),
            [$"ls-tree --name-only {Head} -- .devbook/factory.json"] = new(0, file is null ? string.Empty : ".devbook/factory.json\n"),
            [$"show {Head}:.devbook/factory.json"] = new(0, file ?? string.Empty),
        };

    private ClonedFactoryConfigurationFiles Clone(Dictionary<string, GitOutput> answers) =>
        new(_ => _clone.Path, Git(answers));

    private static GitHubDefaultBranchSafeguards Tip(string? factory, bool read = true, string? config = null, bool configRead = true) =>
        new("main", "fedcba", true, true, new Dictionary<string, GitHubFileRead>(StringComparer.Ordinal)
        {
            [AutonomyLevels.ConfigPath] = new(configRead, config),
            [FactoryConfigurationFile.Path] = new(read, factory),
        });

    [Fact]
    public async Task The_clone_answers_its_head_commit_and_branch()
    {
        var read = await Clone(CloneWith("{ \"start\": [] }", "feature/x")).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.Clone, "{ \"start\": [] }", Head, "feature/x"), read);
    }

    [Fact]
    public async Task A_clone_without_the_file_answers_none_at_its_commit()
    {
        var read = await Clone(CloneWith(null)).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.None, null, Head, "main"), read);
    }

    [Theory]
    [InlineData("{ \"start\": [] }")]
    [InlineData(null)]
    public async Task The_clone_answers_config_json_at_the_same_commit_with_or_without_the_file(string? file)
    {
        var read = await Clone(CloneWith(file, config: "{ \"phases\": {} }")).ReadAsync(Alias, Cancellation);

        Assert.Equal(Head, read.Commit);
        Assert.Equal("{ \"phases\": {} }", read.StackConfig);
        Assert.False(read.StackConfigUnreadable);
    }

    [Fact]
    public async Task An_absent_config_json_in_the_clone_is_no_error()
    {
        var read = await Clone(CloneWith("{ }")).ReadAsync(Alias, Cancellation);

        Assert.Null(read.StackConfig);
        Assert.False(read.StackConfigUnreadable);
    }

    [Theory]
    [InlineData($"ls-tree --name-only {Head} -- .devbook/config.json")]
    [InlineData($"show {Head}:.devbook/config.json")]
    public async Task A_config_json_git_cannot_read_is_said_and_leaves_the_factory_file_read(string failing)
    {
        var answers = CloneWith("{ \"start\": [] }", config: "{ }");
        answers[failing] = new(128, string.Empty);

        var read = await Clone(answers).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.Clone, "{ \"start\": [] }", Head, "main", StackConfigUnreadable: true), read);
    }

    private static Dictionary<string, GitOutput> CloneBehind(GitOutput count, string? file = "{ }")
    {
        var answers = CloneWith(file, "feature/x");
        answers["symbolic-ref --quiet --short refs/remotes/origin/HEAD"] = new(0, "origin/main\n");
        answers[$"rev-list --count {Head}..origin/main"] = count;
        return answers;
    }

    [Theory]
    [InlineData("3\n", 3)]
    [InlineData("0\n", 0)]
    public async Task The_clone_counts_the_commits_its_default_branch_is_ahead(string printed, int commits)
    {
        Assert.Equal(new FactoryCloneDistance(commits, "main"), (await Clone(CloneBehind(new(0, printed))).ReadAsync(Alias, Cancellation)).Behind);
        Assert.Equal(new FactoryCloneDistance(commits, "main"), (await Clone(CloneBehind(new(0, printed), file: null)).ReadAsync(Alias, Cancellation)).Behind);
    }

    [Theory]
    [InlineData(128, "")]
    [InlineData(0, "many")]
    public async Task A_count_git_does_not_answer_is_not_known(int exitCode, string printed)
    {
        var read = await Clone(CloneBehind(new(exitCode, printed))).ReadAsync(Alias, Cancellation);

        Assert.Equal(FactoryConfigurationSource.Clone, read.Source);
        Assert.Null(read.Behind);
    }

    [Fact]
    public async Task A_clone_that_names_no_default_branch_has_no_known_distance()
    {
        Assert.Null((await Clone(CloneWith("{ }")).ReadAsync(Alias, Cancellation)).Behind);
    }

    [Fact]
    public async Task Reading_the_clone_never_fetches()
    {
        var calls = new List<IReadOnlyList<string>>();
        var git = Git(CloneBehind(new(0, "3\n")));

        await new ClonedFactoryConfigurationFiles(_ => _clone.Path, (arguments, cancellation) =>
        {
            calls.Add(arguments);
            return git(arguments, cancellation);
        }).ReadAsync(Alias, Cancellation);

        Assert.DoesNotContain(calls, call => call.Contains("fetch") || call.Contains("pull") || call.Contains("ls-remote"));
    }

    [Fact]
    public async Task A_detached_clone_answers_no_branch()
    {
        var read = await Clone(CloneWith("{ }", branch: null)).ReadAsync(Alias, Cancellation);

        Assert.Equal(FactoryConfigurationSource.Clone, read.Source);
        Assert.Null(read.Branch);
    }

    private const string Older = "89abcdef0123456789abcdef0123456789abcdef";

    private static Dictionary<string, GitOutput> CloneAt(string? file, bool known = true) =>
        new(StringComparer.Ordinal)
        {
            [$"rev-parse --verify --quiet {Older}^{{commit}}"] = known ? new(0, Older + "\n") : new(1, string.Empty),
            [$"ls-tree --name-only {Older} -- .devbook/factory.json"] = new(0, file is null ? string.Empty : ".devbook/factory.json\n"),
            [$"show {Older}:.devbook/factory.json"] = new(0, file ?? string.Empty),
        };

    /// <summary>The clone's object store, which every worktree of it shares, answers the file at
    /// any commit it holds — never the working tree — and names no branch.</summary>
    [Fact]
    public async Task The_clone_answers_the_file_at_a_commit_it_holds()
    {
        var read = await Clone(CloneAt("{ \"start\": [] }")).ReadAtCommitAsync(Alias, Older, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.Clone, "{ \"start\": [] }", Older, null), read);
    }

    [Fact]
    public async Task A_commit_without_the_file_is_none_and_one_the_clone_does_not_hold_is_unreadable()
    {
        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.None, null, Older, null), await Clone(CloneAt(null)).ReadAtCommitAsync(Alias, Older, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await Clone(CloneAt("{ }", known: false)).ReadAtCommitAsync(Alias, Older, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await Clone(CloneAt("{ }")).ReadAtCommitAsync(Alias, "HEAD", Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await new ClonedFactoryConfigurationFiles(_ => null, Git(CloneAt("{ }"))).ReadAtCommitAsync(Alias, Older, Cancellation));
    }

    /// <summary>The GitHub read reads a commit through the clone alone: GitHub is asked for the
    /// tip only, which the sequencer matches itself.</summary>
    [Fact]
    public async Task The_github_read_reads_a_commit_through_the_clone_alone()
    {
        var client = new FakeClient(Tip("{ }"));
        var withClone = new GitHubFactoryConfigurationFiles(_ => Backlog, client, Clone(CloneAt("{ \"start\": [] }")));
        var withoutClone = new GitHubFactoryConfigurationFiles(_ => Backlog, client, clone: null);

        Assert.Equal(FactoryConfigurationSource.Clone, (await withClone.ReadAtCommitAsync(Alias, Older, Cancellation)).Source);
        Assert.Equal(FactoryFileRead.Unreadable, await withoutClone.ReadAtCommitAsync(Alias, Older, Cancellation));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task No_clone_or_a_clone_git_cannot_read_is_unreadable()
    {
        Assert.Equal(FactoryFileRead.Unreadable, await new ClonedFactoryConfigurationFiles(_ => null, Git([])).ReadAsync(Alias, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await new ClonedFactoryConfigurationFiles(_ => Path.Combine(_clone.Path, "gone"), Git(CloneWith("{ }"))).ReadAsync(Alias, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await Clone([]).ReadAsync(Alias, Cancellation));
    }

    [Fact]
    public async Task The_clone_wins_over_the_default_branch()
    {
        var client = new FakeClient(Tip("{ \"from\": \"github\" }"));

        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, client, Clone(CloneWith(null))).ReadAsync(Alias, Cancellation);

        Assert.Equal(FactoryConfigurationSource.None, read.Source);
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task Without_a_clone_the_default_branch_answers_in_the_config_read()
    {
        var client = new FakeClient(Tip("{ \"from\": \"github\" }"));

        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, client, new ClonedFactoryConfigurationFiles(_ => null)).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.DefaultBranch, "{ \"from\": \"github\" }", "fedcba", "main"), read);
        Assert.Equal([AutonomyLevels.ConfigPath, FactoryConfigurationFile.Path], client.Asked);
    }

    [Fact]
    public async Task A_default_branch_without_the_file_answers_none()
    {
        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, new FakeClient(Tip(null)), clone: null).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.None, null, "fedcba", "main"), read);
    }

    [Theory]
    [InlineData("{ }")]
    [InlineData(null)]
    public async Task The_default_branch_answers_config_json_from_the_same_call_with_or_without_the_file(string? file)
    {
        var client = new FakeClient(Tip(file, config: "{ \"phases\": {} }"));

        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, client, clone: null).ReadAsync(Alias, Cancellation);

        Assert.Equal("{ \"phases\": {} }", read.StackConfig);
        Assert.False(read.StackConfigUnreadable);
        Assert.Null(read.Behind);
        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public async Task A_config_json_GitHub_refuses_is_said_and_leaves_the_factory_file_read()
    {
        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, new FakeClient(Tip("{ }", configRead: false)), clone: null).ReadAsync(Alias, Cancellation);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.DefaultBranch, "{ }", "fedcba", "main", StackConfigUnreadable: true), read);
    }

    [Fact]
    public async Task An_unregistered_repository_a_refused_call_or_a_refused_file_is_unreadable()
    {
        Assert.Equal(FactoryFileRead.Unreadable, await new GitHubFactoryConfigurationFiles(_ => null, new FakeClient(Tip("{ }")), null).ReadAsync(Alias, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await new GitHubFactoryConfigurationFiles(_ => Backlog, new FakeClient(null), null).ReadAsync(Alias, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await new GitHubFactoryConfigurationFiles(_ => Backlog, new FakeClient(Tip(null, read: false)), null).ReadAsync(Alias, Cancellation));
        Assert.Equal(FactoryFileRead.Unreadable, await new GitHubFactoryConfigurationFiles(_ => Backlog, null, null).ReadAsync(Alias, Cancellation));
    }

    [Fact]
    public async Task A_host_with_no_github_account_signed_in_is_unreadable()
    {
        var client = new FakeClient(null) { Throws = new GitHubNotConfiguredException("No GitHub account is signed in.") };

        var read = await new GitHubFactoryConfigurationFiles(_ => Backlog, client, new ClonedFactoryConfigurationFiles(_ => null)).ReadAsync(Alias, Cancellation);

        Assert.Equal(FactoryFileRead.Unreadable, read);
        Assert.Equal(1, client.Calls);
    }

    private sealed class FakeClient(GitHubDefaultBranchSafeguards? answer) : IGitHubDefaultBranchSafeguardsClient
    {
        public Exception? Throws { get; init; }

        public int Calls { get; private set; }

        public IReadOnlyList<string> Asked { get; private set; } = [];

        public Task<GitHubDefaultBranchSafeguards> ReadAsync(GitHubRepositoryRef repository, IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default)
        {
            Calls++;
            Asked = filePaths;
            if (Throws is not null) throw Throws;
            return answer is null ? throw new GitHubException("refused") : Task.FromResult(answer);
        }
    }
}
