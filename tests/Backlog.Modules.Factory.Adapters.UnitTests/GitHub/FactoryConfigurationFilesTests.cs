using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.Git;
using Backlog.Modules.Factory.Adapters.GitHub;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Adapters.UnitTests.GitHub;

/// <summary>
/// Where the Factory map reads a repository's <c>.devbook/factory.json</c> (local ADR 0081 as
/// amended): the <c>HEAD</c> commit of its clone first, then the tip of its default branch on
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

    private static Dictionary<string, GitOutput> CloneWith(string? file, string? branch = "main") =>
        new(StringComparer.Ordinal)
        {
            ["rev-parse --verify --quiet HEAD^{commit}"] = new(0, Head + "\n"),
            ["symbolic-ref --quiet --short HEAD"] = branch is null ? new(1, string.Empty) : new(0, branch + "\n"),
            ["ls-tree --name-only HEAD -- .devbook/factory.json"] = new(0, file is null ? string.Empty : ".devbook/factory.json\n"),
            [$"show {Head}:.devbook/factory.json"] = new(0, file ?? string.Empty),
        };

    private ClonedFactoryConfigurationFiles Clone(Dictionary<string, GitOutput> answers) =>
        new(_ => _clone.Path, Git(answers));

    private static GitHubDefaultBranchSafeguards Tip(string? factory, bool read = true) =>
        new("main", "fedcba", true, true, new Dictionary<string, GitHubFileRead>(StringComparer.Ordinal)
        {
            [AutonomyLevels.ConfigPath] = new(true, null),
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
