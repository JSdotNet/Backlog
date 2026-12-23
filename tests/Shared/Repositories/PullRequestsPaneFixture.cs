using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Extensions;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Modules.Repositories.UI.PullRequests;
using Backlog.Modules.Sessions.Contracts;
using Backlog.UI.Components.Feedback;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Tests;

/// <summary>
/// The pull requests pane over the real Repositories module and a GitHub client double:
/// what the pane's own tests and the shell's tests over every screen that draws a verdict
/// both compose. Linked by the projects that render the pane, because it needs bUnit.
/// </summary>
public abstract class PullRequestsPaneFixture : IDisposable
{
    protected static readonly DateTimeOffset Noon = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-pull-requests-pane-tests");

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    protected static AngleSharp.Dom.IElement Row(IRenderedComponent<PullRequestsPane> pane, string key) =>
        pane.Find($"[data-testid='pull-request-row'][data-pull-request='{key}']");

    /// <summary>Presses a row, which picks it for the detail.</summary>
    protected static void Select(IRenderedComponent<PullRequestsPane> pane, string key) => Row(pane, key).Click();

    protected BunitContext Context(
        StubClient client,
        string repositories = "JSdotNet/Backlog\nJSdotNet/Almanac\nocto/broken",
        IReadOnlyList<AgentSession>? sessions = null,
        bool toasts = true,
        PullRequestPinsStore? pins = null)
    {
        var settings = new GitHubSettingsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "github.json"));
        var (parsed, errors) = GitHubSettings.ParseText(repositories);
        Assert.Empty(errors);
        Assert.IsType<Ok>(settings.SetRepositories(parsed).Value);

        // A repository the stub was told nothing about lists nothing, so the default
        // three-repository workspace reads as Backlog and Almanac plus an empty one.
        foreach (var repository in parsed.Where(repository => !client.Knows(repository.FullName)))
        {
            client.Lists(repository.FullName);
        }

        var context = new BunitContext();
        // One clock for the adapter's window and the pane's "2h ago", stopped at noon.
        var clock = new FakeTimeProvider(Noon);
        context.Services.AddSingleton<TimeProvider>(clock);
        context.Services.AddSingleton(new GitHubIntegration(settings, client, new Backlog.Tests.StubProbe(new GitHubConnection(true, "Connected.")), time: clock));
        // The pane reads and acts through Repositories' contract, composed the
        // way the hosts compose it: the real module, with GitHub — the stub client here —
        // behind it, so what each test says GitHub holds is still what the pane draws.
        context.Services.AddSingleton(settings);
        context.Services.AddRepositoriesModule();
        context.Services.AddRepositoriesAdapters();
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource(sessions ?? []));
        if (toasts)
        {
            context.Services.AddSingleton<ToastChannel>();
            context.Services.AddSingleton<IToastChannel>(sp => sp.GetRequiredService<ToastChannel>());
        }

        if (pins is not null) context.Services.AddSingleton<IPullRequestPins>(new GitHubPullRequestPins(pins));

        return context;
    }

    /// <summary>A pins store of the test's own, in its temp folder.</summary>
    protected PullRequestPinsStore Pins(params (string Repository, int Number)[] pinned)
    {
        var store = new PullRequestPinsStore(_temp.Combine(Guid.NewGuid().ToString("n"), "pull-request-pins.json"));
        foreach (var (repository, number) in pinned) store.Pin(repository, number);
        return store;
    }

    protected static GitHubOpenPullRequest Pull(
        string repository,
        int number,
        bool mine = true,
        bool draft = false,
        bool mergeReady = false,
        bool autoMerge = false,
        bool behind = false,
        bool conflicts = false,
        DateTimeOffset? updated = null,
        string baseRef = "main") =>
        new(
            number,
            $"https://github.com/{repository}/pull/{number}",
            $"Pull request {number}",
            repository,
            $"PR_{number}",
            IsDraft: draft,
            HeadRefName: $"feature-{number}",
            HeadSha: $"sha-{number}",
            BaseRefName: baseRef,
            AuthorLogin: mine ? "JSdotNet" : "someone-else",
            ViewerDidAuthor: mine,
            Checks: GitHubCheckState.Passing,
            AutoMergeEnabled: autoMerge,
            MergeReady: mergeReady,
            IsBehind: behind,
            HasConflicts: conflicts,
            MergeStateStatus: behind ? "BEHIND" : mergeReady ? "CLEAN" : "BLOCKED",
            PreferredMergeMethod: GitHubMergeMethod.Squash,
            UpdatedAt: updated ?? Noon.AddMinutes(-number))
        {
            // The open list and the read by number both name it (local ADR 0102).
            DefaultBranch = "main"
        };

    /// <summary>
    /// Answers each repository's list from what the test said, records every act, and
    /// can be told to refuse the acts. Lists are replaceable between reads, which is
    /// how a test says what the re-read after an act finds.
    /// </summary>
    // Differs from StubGitHubClient: answers each repository's pull request lists and records every act.
    protected sealed class StubClient : IGitHubClient
    {
        private readonly Dictionary<string, Func<IReadOnlyList<GitHubOpenPullRequest>>> _lists = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Func<IReadOnlyList<GitHubMergedPullRequest>>> _merged = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _truncated = new(StringComparer.OrdinalIgnoreCase);
        private string? _refusal;
        private int _firstReadSize;

        private readonly List<string> _acts = [];

        /// <summary>Every act, in order — a snapshot, because the pane starts its acts
        /// on the pool while a test's wait reads them on its own thread.</summary>
        public IReadOnlyList<string> Acts
        {
            get
            {
                lock (_acts) return [.. _acts];
            }
        }

        public List<string> Listed { get; } = [];

        public int ListCalls => Listed.Count;

        /// <summary>Every merged read, by repository. A repository the test said
        /// nothing merged about has merged nothing.</summary>
        public List<string> MergedListed { get; } = [];

        /// <summary>The repositories read after the opening read of every repository —
        /// what an act's re-read asked for.</summary>
        public IReadOnlyList<string> ListedAfterFirstRead => [.. Listed.Skip(_firstReadSize)];

        public bool Knows(string fullName) => _lists.ContainsKey(fullName);

        public StubClient Lists(string fullName, params GitHubOpenPullRequest[] pulls)
        {
            _lists[fullName] = () => pulls;
            return this;
        }

        private readonly Dictionary<string, int?> _required = new(StringComparer.Ordinal);

        /// <summary>The approvals a base branch's rules require, as the rules read answers
        /// them: a null value is a branch read with no rule. A branch not named is unread.</summary>
        public StubClient Requires(string branch, int? approvals)
        {
            _required[branch] = approvals;
            return this;
        }

        public Task<IReadOnlyDictionary<string, int?>> ReadRequiredApprovalsAsync(
            GitHubRepositoryRef repository,
            IReadOnlyCollection<string> branches,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, int?>>(
                branches.Where(_required.ContainsKey).ToDictionary(branch => branch, branch => _required[branch], StringComparer.Ordinal));

        private readonly Dictionary<string, List<GitHubOpenPullRequest>> _byNumber = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every pinned read, by repository and the numbers it asked for.</summary>
        public List<string> PinnedListed { get; } = [];

        /// <summary>What a read by number finds — merged and closed ones included, as
        /// the pinned read asks for any state.</summary>
        public StubClient Finds(params GitHubOpenPullRequest[] pulls)
        {
            foreach (var pull in pulls)
            {
                if (!_byNumber.TryGetValue(pull.RepositoryFullName, out var list)) _byNumber[pull.RepositoryFullName] = list = [];
                list.RemoveAll(known => known.Number == pull.Number);
                list.Add(pull);
            }

            return this;
        }

        /// <summary>When set, each pinned read waits on what it returns for the numbers
        /// asked — how a test lands two reads out of order.</summary>
        public Func<IReadOnlyCollection<int>, Task>? PinnedGate { get; set; }

        public async Task<IReadOnlyList<GitHubOpenPullRequest>> ListPullRequestsAsync(GitHubRepositoryRef repository, IReadOnlyCollection<int> numbers, CancellationToken cancellationToken = default)
        {
            lock (PinnedListed) PinnedListed.Add($"{repository.FullName} {string.Join(",", numbers.Order())}");

            var found = _byNumber.TryGetValue(repository.FullName, out var list) ? list : [];
            IReadOnlyList<GitHubOpenPullRequest> answer = [.. found.Where(pull => numbers.Contains(pull.Number))];

            if (PinnedGate is { } gate) await gate(numbers);

            return answer;
        }

        public StubClient Refuses(string fullName, string message)
        {
            _lists[fullName] = () => throw new GitHubException(message);
            return this;
        }

        public StubClient Merged(string fullName, params GitHubMergedPullRequest[] pulls)
        {
            _merged[fullName] = () => pulls;
            return this;
        }

        public StubClient RefusesMerged(string fullName, string message)
        {
            _merged[fullName] = () => throw new GitHubException(message);
            return this;
        }

        public StubClient Truncates(string fullName)
        {
            _truncated.Add(fullName);
            return this;
        }

        /// <summary>When set, every merged read waits on it — how a test sees the
        /// pane while the read is still out.</summary>
        public TaskCompletionSource? MergedGate { get; set; }

        public async Task<GitHubMergedPullRequestRead> ListMergedPullRequestsAsync(GitHubRepositoryRef repository, DateTimeOffset mergedSince, CancellationToken cancellationToken = default)
        {
            lock (MergedListed) MergedListed.Add(repository.FullName);

            // The answer is what GitHub held when the read was sent, so a read held at
            // the gate comes back with what was true before anything that happened
            // while it waited.
            var answer = new GitHubMergedPullRequestRead(
                _merged.TryGetValue(repository.FullName, out var list) ? list() : [],
                _truncated.Contains(repository.FullName));

            if (MergedGate is { } gate) await gate.Task;

            return answer;
        }

        /// <summary>When set, every act waits on it — how a test switches views while
        /// an act is still out.</summary>
        public TaskCompletionSource? ActGate { get; set; }

        public StubClient RefusesActs(string message)
        {
            _refusal = message;
            return this;
        }

        /// <summary>When set, every open-list read waits on it — how a test sees the pane
        /// before its first list has landed.</summary>
        public TaskCompletionSource? OpenListGate { get; set; }

        public async Task<IReadOnlyList<GitHubOpenPullRequest>> ListOpenPullRequestsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken = default)
        {
            lock (Listed)
            {
                Listed.Add(repository.FullName);
                if (_firstReadSize == 0 && Listed.Count == _lists.Count) _firstReadSize = Listed.Count;
            }

            if (OpenListGate is { } gate) await gate.Task;

            return _lists[repository.FullName]();
        }

        public Task UpdateBranchAsync(GitHubRepositoryRef repository, int number, string? expectedHeadSha, CancellationToken cancellationToken = default) =>
            Act($"update {repository.FullName}#{number} {expectedHeadSha}");

        public Task MarkReadyForReviewAsync(GitHubRepositoryRef repository, string pullRequestId, CancellationToken cancellationToken = default) =>
            Act($"ready {pullRequestId}");

        private readonly Dictionary<long, string> _refusedRuns = [];

        /// <summary>GitHub refuses to re-run this one workflow run and takes the rest.</summary>
        public StubClient RefusesRun(long workflowRunId, string message)
        {
            _refusedRuns[workflowRunId] = message;
            return this;
        }

        public async Task RerunFailedJobsAsync(GitHubRepositoryRef repository, long workflowRunId, CancellationToken cancellationToken = default)
        {
            await Act($"rerun {repository.FullName} run {workflowRunId}");
            if (_refusedRuns.TryGetValue(workflowRunId, out var message)) throw new GitHubException(message);
        }

        public Task MergePullRequestAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act($"merge {pullRequestId} {method}");

        public Task EnableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act($"auto-merge {pullRequestId} {method}");

        public Task DisableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, CancellationToken cancellationToken = default) =>
            Act($"cancel auto-merge {pullRequestId}");

        private async Task Act(string what)
        {
            lock (_acts) _acts.Add(what);

            if (ActGate is { } gate) await gate.Task;

            if (_refusal is not null) throw new GitHubException(_refusal);
        }

        public Task<GitHubIssue> CreateIssueAsync(GitHubRepositoryRef repository, string title, string? body, IEnumerable<string>? labels = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubIssueSnapshot> GetIssueAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubUploadedFile> UploadFileAsync(GitHubRepositoryRef repository, string path, string branch, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubCommittedFile> CommitFileAsync(GitHubRepositoryRef repository, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
