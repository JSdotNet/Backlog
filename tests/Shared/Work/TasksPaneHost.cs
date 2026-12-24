using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.FileSystem;

namespace Backlog.Tests;

/// <summary>
/// Renders <c>TasksPane</c> on its own, with the four services it injects and
/// nothing else.
/// <para>
/// The pane rather than the shell, deliberately. <c>HomeInitialLoadTests</c>
/// renders Home because what it is about is the shell announcing a finished load;
/// a test about what the pane puts on screen gains nothing from the twenty other
/// services Home wants, and would fail for any of twenty reasons that have
/// nothing to do with the markup under test.
/// </para>
/// </summary>
internal sealed partial class TasksPaneHost : IDisposable
{
    /// <summary>The feature catalog the host's feature store is built over. Each test
    /// project that links this file supplies it: the desktop tests the app's whole
    /// catalog, because their shell surfaces ask for features the pane never does;
    /// the Work tests an empty one, because the Tasks pane reads no feature.</summary>
    private static partial IReadOnlyList<AppFeatureDefinition> FeatureCatalog { get; }

    private readonly TemporaryDirectory _temp;

    private TasksPaneHost(
        BunitContext context,
        TasksDesktopState state,
        ToastChannel toasts,
        AppFeatureSettingsStore features,
        GitHubIntegration gitHub,
        FakeGitHubClient client,
        MyDayPreferencesStore myDay,
        TemporaryDirectory temp,
        string storageRoot)
    {
        Context = context;
        State = state;
        MyDay = myDay;
        Toasts = toasts;
        Features = features;
        GitHub = gitHub;
        Client = client;
        StorageRoot = storageRoot;
        _temp = temp;
    }

    public BunitContext Context { get; }

    public TasksDesktopState State { get; }

    /// <summary>Where the pane's transient results land now that they are toasts
    /// rather than alerts pinned under the list. The tray that draws them is
    /// MainLayout's, so a pane-scoped render has nothing to find in its own markup
    /// — a test asks the channel what was published instead.</summary>
    public ToastChannel Toasts { get; }

    public AppFeatureSettingsStore Features { get; }

    public GitHubIntegration GitHub { get; }

    public FakeGitHubClient Client { get; }

    /// <summary>The person's My Day preferences — Clear My Day overnight — as the
    /// desktop keeps them, in a file of this host's own. Untouched, it reads on, the
    /// rule every pane test before the switch was written under; a test about a
    /// carried task turns it off here, and the state behind the pane hears it.</summary>
    public MyDayPreferencesStore MyDay { get; }

    /// <summary>The folder the store this host composed actually reads and writes.
    /// Handed out so a test can stand a second list over the same backlog, which is
    /// what a write arriving from the other machine's copy of the app is — see
    /// <see cref="FromElsewhereAsync"/>.</summary>
    public string StorageRoot { get; }

    /// <summary>Composes the pane's world. <paramref name="repositories"/> is the
    /// settings text a person would have typed into Settings, so a test that wants
    /// GitHub configured says so in the same words the app does.</summary>
    public static Task<TasksPaneHost> CreateAsync(params string[] repositories) =>
        CreateAsync(roadmapTags: null, repositories);

    /// <summary>As <see cref="CreateAsync(string[])"/>, with the Devbook a task's
    /// references are read against — the port the application hosts answer with the
    /// real devbook adapter.</summary>
    public static Task<TasksPaneHost> CreateAsync(IDevbookReferenceResolver devbookReferences, string[] repositories) =>
        CreateAsync(roadmapTags: null, repositories, devbookReferences: devbookReferences);

    /// <summary>As <see cref="CreateAsync(string[])"/>, and with the roadmap tag
    /// source the backlog picker offers planned tags from. A host with a roadmap
    /// registers one; a test that cares about planned tags hands one in here.
    /// <paramref name="clock"/> is what the state's debounce, flash and dwell wait
    /// on, for a test that wants to move time rather than sleep through it;
    /// <paramref name="storeCalls"/> counts the state's calls into the use cases;
    /// <paramref name="myDayClock"/> stamps a change to the My Day preferences.</summary>
    public static async Task<TasksPaneHost> CreateAsync(
        IRoadmapTagSource? roadmapTags,
        string[] repositories,
        TimeProvider? clock = null,
        TaskStoreCalls? storeCalls = null,
        IDevbookReferenceResolver? devbookReferences = null,
        LinkedTaskSources? linkedSources = null,
        ILinkedSessionStates? sessionStates = null,
        TaskChangeNotice? taskWrites = null,
        TimeProvider? myDayClock = null)
    {
        var temp = new TemporaryDirectory("backlog-pane-host");
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(root, Path.Combine(root, "settings.json"));
        Assert.Null(store.TryUseRoot(Path.Combine(root, "local")));
        var storageRoot = store.RootDirectory;

        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github.json"));
        if (repositories.Length > 0)
        {
            var (parsed, _) = GitHubSettings.ParseText(string.Join('\n', repositories));
            gitHubSettings.SetRepositories(parsed);
        }

        var client = new FakeGitHubClient();
        var gitHub = new GitHubIntegration(gitHubSettings, client, new StubProbe(new GitHubConnection(true, "Connected.")));
        var features = new AppFeatureSettingsStore(FeatureCatalog, Path.Combine(root, "features.json"));
        var toasts = new ToastChannel();
        var myDay = new MyDayPreferencesStore(Path.Combine(root, MyDayPreferencesStore.FileName), myDayClock);
        var state = TasksTestHost.StateFor(store, gitHub, copilot: null, roadmapTags: roadmapTags, toasts: toasts, clock: clock, storeCalls: storeCalls, devbookReferences: devbookReferences, linkedSources: linkedSources, sessionStates: sessionStates, myDayPreferences: myDay, taskWrites: taskWrites);

        await state.InitializeAsync();

        var context = new BunitContext();

        // The pane reaches for JS to put the caret back on a card that was just
        // moved with the keyboard. Nothing under test here is about that, and a
        // strict runtime would fail the render rather than the assertion.
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddSingleton(state);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);

        // The same instance the state publishes on, so a failure raised deep in a
        // GitHub call and a result raised by the pane land in one queue — which is
        // what the app does.
        context.Services.AddSingleton(toasts);
        context.Services.AddSingleton<IToastChannel>(toasts);
        context.Services.AddSingleton<IMyDayPreferences>(myDay);

        // The editor's forms validate as the desktop composes them (local ADR 0079).
        context.Services.AddWorkValidation();

        return new TasksPaneHost(context, state, toasts, features, gitHub, client, myDay, temp, storageRoot);
    }

    public IRenderedComponent<TasksPane> Render() => Context.Render<TasksPane>();

    /// <summary>Writes an entry the way the screen does — a new row, text typed
    /// into it, and the editor left — so the row that comes back is persisted and
    /// carries the id everything else keys off.</summary>
    public async Task<EntryRow> WriteEntryAsync(string text)
    {
        State.NewRow();
        var row = State.Rows[^1];
        State.OnRawTextInput(row, text);
        await State.EndEditAsync(row);
        return row;
    }

    /// <summary>Opens a row in the detail pane. Every control over one entry lives
    /// there now, so a test about one has to say which entry is open — the pane
    /// beside the list is the subject, not the row in it.</summary>
    public Task OpenAsync(EntryRow row) => State.SelectAsync(row);

    /// <summary>
    /// Runs one act against a second list over the same folder — another
    /// device's edits landing through a sync pull, as far as this list can
    /// tell — so a reload afterwards has something to find.
    /// <para>
    /// A whole second state rather than a hand-written row: what is under test
    /// is this list re-reading a write it did not make, and only a real write
    /// through the module leaves the store the way a real one does.
    /// </para>
    /// </summary>
    public async Task FromElsewhereAsync(Func<TasksDesktopState, Task> write)
    {
        var settings = new WorkspaceSettingsStore(StorageRoot, Path.Combine(StorageRoot, "elsewhere.json"));

        using var elsewhere = TasksTestHost.StateFor(settings, GitHub);
        await elsewhere.InitializeAsync();
        await write(elsewhere);
    }

    /// <summary>The module's use cases over this host's folder, composed apart from
    /// the pane's own — what the MCP server's tools or a sync pull write through, as
    /// far as the pane can tell. A write through these is never the pane's own.</summary>
    public ModuleTasks EntriesElsewhere() =>
        TasksTestHost.EntriesFor(new WorkspaceSettingsStore(StorageRoot, Path.Combine(StorageRoot, "elsewhere.json")));

    /// <summary>As <see cref="EntriesElsewhere()"/>, raising <paramref name="changes"/> on
    /// every write: the process-wide notice an MCP write or another window's save is
    /// heard through. Hand it the one this host's state was composed over.</summary>
    public ModuleTasks EntriesElsewhere(TaskChangeNotice changes) =>
        TasksTestHost.EntriesFor(TasksTestHost.RepositoryFor(
            new WorkspaceSettingsStore(StorageRoot, Path.Combine(StorageRoot, "elsewhere.json"))), changes: changes);

    /// <summary>As <see cref="FromElsewhereAsync"/>, for the one act every test
    /// of it wants: the other machine wrote a new entry.</summary>
    public Task WriteFromElsewhereAsync(string text) =>
        FromElsewhereAsync(async elsewhere =>
        {
            var row = new EntryRow { RawText = text };
            elsewhere.Rows.Add(row);
            elsewhere.BeginEdit(row);
            await elsewhere.EndEditAsync(row);
        });

    /// <summary>
    /// Everything this host composed, given back in the order the app gives it
    /// back: the rendered pane first, then the state behind it, then the folder
    /// both were reading.
    /// <para>
    /// The state's turn is the one that is easy to leave out and the one that
    /// matters most here. It arms a debounce per keystroke and a timed flash per
    /// save, and a test finishes in milliseconds — so a host that dropped it
    /// instead of disposing it left both running, writing into the folder the
    /// next lines delete and, in CI, still queued on the runner's threads once
    /// the assembly was done. See <c>TasksDesktopStateLifetimeTests</c>.
    /// </para>
    /// </summary>
    public void Dispose()
    {
        Context.Dispose();
        State.Dispose();

        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    /// <summary>A GitHub that answers rather than reaches the network. What it
    /// created is recorded so a test can assert the push actually happened.</summary>
    // Differs from StubGitHubClient: answers pull request reads and merge acts and records what it created.
    internal sealed class FakeGitHubClient : IGitHubClient
    {
        /// <summary>What the open pull requests read answers, across every repository;
        /// each repository is answered its own.</summary>
        public List<GitHubOpenPullRequest> OpenPullRequests { get; } = [];

        /// <summary>The approvals each base branch's rules require, by branch; a branch
        /// not named here is one whose rules could not be read.</summary>
        public Dictionary<string, int?> RequiredApprovals { get; } = new(StringComparer.Ordinal);

        public Task<IReadOnlyDictionary<string, int?>> ReadRequiredApprovalsAsync(
            GitHubRepositoryRef repository,
            IReadOnlyCollection<string> branches,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, int?>>(
                branches.Where(RequiredApprovals.ContainsKey).ToDictionary(branch => branch, branch => RequiredApprovals[branch], StringComparer.Ordinal));

        /// <summary>How many open lists were read, across every repository.</summary>
        public int OpenReads { get; private set; }

        public Task<IReadOnlyList<GitHubOpenPullRequest>> ListOpenPullRequestsAsync(
            GitHubRepositoryRef repository,
            CancellationToken cancellationToken = default)
        {
            OpenReads++;

            // The open list GitHub keeps: what a test listed, and every open or draft
            // pull request whose status a test set, so a task row's pull request takes
            // its place in a stack from it as the pane's does.
            IReadOnlyList<GitHubOpenPullRequest> answer =
            [
                .. OpenPullRequests.Where(pull => string.Equals(pull.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase)),
                .. PullRequestStatuses.Values
                    .Where(status => status.State is GitHubItemState.Open or GitHubItemState.Draft
                        && string.Equals(status.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase)
                        && !OpenPullRequests.Any(pull => pull.Number == status.Number && string.Equals(pull.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase)))
                    .Select(Pinned)
            ];

            return OpenGate is { } gate ? gate.Task.ContinueWith(_ => answer, TaskScheduler.Default) : Task.FromResult(answer);
        }

        /// <summary>Set, the open read answers only once it completes — how a test holds
        /// that read back while another reader reads.</summary>
        public TaskCompletionSource? OpenGate { get; set; }

        /// <summary>What a read by number answers, whatever state each is in — the
        /// pull requests tasks link, merged and closed among them.</summary>
        public List<PullRequestByNumber> PullRequestsByNumber { get; } = [];

        /// <summary>Set, a read by number answers only once it completes — how a test
        /// holds that read back while the rest lands.</summary>
        public TaskCompletionSource? ByNumberGate { get; set; }

        /// <summary>Every pinned read asked — the read by number Repositories'
        /// source sends (local ADR 0102) — as <c>owner/name 1,2</c>.</summary>
        public List<string> PinnedReadByNumber { get; } = [];

        /// <summary>The pinned read answers what <see cref="PullRequestsByNumber"/> holds,
        /// as the read with each one's status answers it, held back by
        /// <see cref="ByNumberGate"/> and refused for <see cref="RefusedStatusReads"/>.</summary>
        public Task<IReadOnlyList<GitHubOpenPullRequest>> ListPullRequestsAsync(
            GitHubRepositoryRef repository,
            IReadOnlyCollection<int> numbers,
            CancellationToken cancellationToken = default)
        {
            PinnedReadByNumber.Add($"{repository.FullName} {string.Join(",", numbers.Order())}");

            if (RefusedStatusReads.Contains(repository.FullName))
            {
                return Task.FromException<IReadOnlyList<GitHubOpenPullRequest>>(new GitHubException($"{repository.FullName} refused."));
            }

            IReadOnlyList<GitHubOpenPullRequest> answer =
            [
                .. PullRequestsByNumber
                    .Where(pull => numbers.Contains(pull.Number) && string.Equals(pull.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase))
                    .Select(Pinned),
                .. PullRequestStatuses.Values
                    .Where(status => numbers.Contains(status.Number) && string.Equals(status.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase))
                    .Where(status => !PullRequestsByNumber.Any(pull => pull.Number == status.Number && string.Equals(pull.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase)))
                    .Select(Pinned)
            ];

            return ByNumberGate is { } gate ? gate.Task.ContinueWith(_ => answer, TaskScheduler.Default) : Task.FromResult(answer);
        }

        /// <summary>A pull request whose status a test set, as the pinned read gives it:
        /// the node a merge act names it by, its checks, the auto-merge request and the
        /// merge state, and a conflict where <see cref="ConflictingPullRequests"/> says.</summary>
        private GitHubOpenPullRequest Pinned(GitHubPullRequestStatus status) =>
            new(
                status.Number,
                $"https://github.com/{status.RepositoryFullName}/pull/{status.Number}",
                $"Pull request {status.Number}",
                status.RepositoryFullName,
                status.NodeId,
                IsDraft: status.State is GitHubItemState.Draft,
                HeadRefName: $"feature-{status.Number}",
                HeadSha: null,
                BaseRefName: status.BaseRefName ?? "main",
                AuthorLogin: null,
                ViewerDidAuthor: false,
                Checks: status.Checks,
                AutoMergeEnabled: status.AutoMergeEnabled,
                MergeReady: status.MergeReady,
                IsBehind: false,
                HasConflicts: ConflictingPullRequests.Contains(status.Number),
                MergeStateStatus: status.MergeReady ? "CLEAN" : null,
                PreferredMergeMethod: status.PreferredMergeMethod,
                UpdatedAt: null)
            {
                IsMerged = status.State is GitHubItemState.Merged,
                IsClosed = status.State is GitHubItemState.Closed,
                Reviews = new GitHubReviewSummary(status.ReviewState, 0, 0)
            };

        /// <summary>The pull requests whose branch conflicts with its base.</summary>
        public HashSet<int> ConflictingPullRequests { get; } = [];

        /// <summary>A pull request read by number as the pinned read gives it.</summary>
        private static GitHubOpenPullRequest Pinned(PullRequestByNumber pull) =>
            new(
                pull.Number,
                pull.Url,
                pull.Title,
                pull.RepositoryFullName,
                $"PR_{pull.Number}",
                IsDraft: pull.State is GitHubItemState.Draft,
                HeadRefName: $"feature-{pull.Number}",
                HeadSha: null,
                BaseRefName: pull.BaseRefName ?? "main",
                AuthorLogin: pull.AuthorLogin,
                ViewerDidAuthor: false,
                Checks: pull.CheckCounts switch
                {
                    { Failed: > 0 } => GitHubCheckState.Failing,
                    { Pending: > 0 } => GitHubCheckState.Pending,
                    { Total: > 0 } => GitHubCheckState.Passing,
                    _ => GitHubCheckState.None
                },
                AutoMergeEnabled: false,
                MergeReady: false,
                IsBehind: false,
                HasConflicts: false,
                MergeStateStatus: null,
                PreferredMergeMethod: GitHubMergeMethod.Merge,
                UpdatedAt: pull.CreatedAt)
            {
                IsMerged = pull.State is GitHubItemState.Merged,
                IsClosed = pull.State is GitHubItemState.Closed,
                MergedAt = pull.MergedAt,
                CheckCounts = pull.CheckCounts,
                HeadChecks = [.. pull.FailingChecks.Select(name => new GitHubCheck(name, GitHubCheckState.Failing, null, null, null))],
                Reviews = pull.Reviews
            };

        /// <summary>The repositories whose read by number GitHub refuses — a typo, or one
        /// the token cannot read.</summary>
        public HashSet<string> RefusedStatusReads { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<GitHubCommittedFile> CommitFileAsync(GitHubRepositoryRef repository, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public string? CreatedRepository { get; private set; }

        public string? CreatedTitle { get; private set; }

        public Task<GitHubIssue> CreateIssueAsync(
            GitHubRepositoryRef repository,
            string title,
            string? body,
            IEnumerable<string>? labels = null,
            CancellationToken cancellationToken = default)
        {
            CreatedRepository = repository.FullName;
            CreatedTitle = title;

            return Task.FromResult(new GitHubIssue(
                7,
                $"https://github.com/{repository.FullName}/issues/7",
                title,
                GitHubItemState.Open,
                DateTimeOffset.UtcNow));
        }

        public Task<GitHubIssueSnapshot> GetIssueAsync(
            GitHubRepositoryRef repository,
            int number,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GitHubIssueSnapshot(
                new GitHubIssue(number, $"https://github.com/{repository.FullName}/issues/{number}", "An issue", GitHubItemState.Open, null),
                [],
                DateTimeOffset.UtcNow));

        public Task<GitHubUploadedFile> UploadFileAsync(
            GitHubRepositoryRef repository,
            string path,
            string branch,
            byte[] content,
            string commitMessage,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GitHubUploadedFile(path, $"https://github.com/{repository.FullName}/blob/{branch}/{path}"));

        /// <summary>What GitHub holds for each pull request, by number, answered by the
        /// read by number. A merge act moves the entry the way GitHub would, so the
        /// re-read that follows it sees the result; a number not here answers not found.</summary>
        public Dictionary<int, GitHubPullRequestStatus> PullRequestStatuses { get; } = [];

        /// <summary>What every merge act throws, when set.</summary>
        public Exception? MergeFailure { get; set; }

        /// <summary>Every merge act asked for, as "act number".</summary>
        public List<string> MergeCalls { get; } = [];

        /// <summary>How many pull requests were read alone over REST — the default branch
        /// of a merge the read by number did not name.</summary>
        public int RestReads { get; private set; }

        /// <summary>One pull request over REST, from <see cref="PullRequestStatuses"/> or
        /// <see cref="PullRequestsByNumber"/>: its state and the branches a merge is judged
        /// by — the base branch the fixture names, else <c>main</c>, which is the
        /// repository's default branch here unless a status names another.</summary>
        public Task<GitHubPullRequest> GetPullRequestAsync(
            GitHubRepositoryRef repository,
            int number,
            CancellationToken cancellationToken = default)
        {
            RestReads++;

            if (PullRequestStatuses.TryGetValue(number, out var status))
            {
                return Task.FromResult(new GitHubPullRequest(
                    number,
                    $"https://github.com/{repository.FullName}/pull/{number}",
                    $"Pull request {number}",
                    status.State,
                    repository.FullName)
                {
                    BaseRefName = status.BaseRefName ?? "main",
                    DefaultBranch = status.DefaultBranch
                });
            }

            return PullRequestsByNumber.FirstOrDefault(pull =>
                    pull.Number == number && string.Equals(pull.RepositoryFullName, repository.FullName, StringComparison.OrdinalIgnoreCase)) is { } linked
                ? Task.FromResult(new GitHubPullRequest(number, linked.Url, linked.Title, linked.State, repository.FullName)
                {
                    BaseRefName = linked.BaseRefName ?? "main",
                    DefaultBranch = linked.DefaultBranch ?? "main"
                })
                : Task.FromException<GitHubPullRequest>(new GitHubException("Not Found"));
        }

        public Task EnableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act("enable", pullRequestId, status => status with { AutoMergeEnabled = true });

        public Task DisableAutoMergeAsync(GitHubRepositoryRef repository, string pullRequestId, CancellationToken cancellationToken = default) =>
            Act("disable", pullRequestId, status => status with { AutoMergeEnabled = false });

        public Task MergePullRequestAsync(GitHubRepositoryRef repository, string pullRequestId, GitHubMergeMethod method, CancellationToken cancellationToken = default) =>
            Act("merge", pullRequestId, status => status with { State = GitHubItemState.Merged, MergeReady = false });

        private Task Act(string act, string pullRequestId, Func<GitHubPullRequestStatus, GitHubPullRequestStatus> change)
        {
            if (MergeFailure is not null) return Task.FromException(MergeFailure);

            var status = PullRequestStatuses.Values.Single(candidate => candidate.NodeId == pullRequestId);
            MergeCalls.Add($"{act} {status.Number}");
            PullRequestStatuses[status.Number] = change(status);
            return Task.CompletedTask;
        }
    }
}
