using Backlog.Desktop.Composition;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.Extensions;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Opening the app has to show the backlog that is already there.
/// <para>
/// The list is a parameterless child of the shell, so Blazor does not re-render
/// it just because the shell finished loading — the state has to say it changed.
/// Reading an empty store finishes before the first render and hides that, which
/// is why this test seeds an entry first: with anything on disk the read is
/// genuinely asynchronous, and a shell that stays quiet leaves a populated
/// backlog showing "Nothing here yet."
/// </para>
/// </summary>
public sealed class HomeInitialLoadTests
{
    [Fact]
    public async Task Entries_already_in_the_store_are_on_screen_at_first_render()
    {
        using var harness = await CreateHarnessAsync("# Seeded entry");
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();

        // Nothing else touches the list, so this only ever completes because the
        // load announced itself. Without that there is no second render and this
        // waits until it gives up.
        // The rail opens on Now, across plans, which an unplanned entry is not in: the
        // entry is counted under Without plan and listed once that is selected.
        component.WaitForAssertion(() =>
            Assert.Equal("1", component.Find("[data-testid='plan-rail-without-plan'] [data-testid='plan-rail-count']").TextContent.Trim()));

        component.Find("[data-testid='plan-rail-without-plan']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='empty-state']"));
            Assert.Contains("Seeded entry", component.Find("[data-testid='entry-list']").TextContent);
        });
    }

    /// <summary>Dev PCs is opened from the header, outside the group of takeovers: it leaves the
    /// window rather than taking its screen (local ADR 0103 §8). Scenario: Every optional feature is
    /// off.</summary>
    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-backlogs-header-links-to-dev-pcs</remarks>
    [Fact]
    public async Task Every_optional_feature_is_off()
    {
        using var harness = await CreateHarnessAsync("# Seeded entry");
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        var features = harness.Context.Services.GetRequiredService<IAppFeatureSettings>();
        Assert.All(AppFeatures.All, feature => Assert.Null(features.SetEnabled(feature.Key, false)));

        var component = harness.Context.Render<Home>();

        Assert.Single(component.FindAll(".app-header__nav > [data-testid='window-links']:last-child > [data-testid='dev-pcs-link']"));
    }

    /// <summary>
    /// Once the list is on screen, a Done entry's pull request that was never read
    /// is asked about in the background — but only while the GitHub integration is
    /// switched on. Off, the shell asks GitHub nothing at all.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_done_entrys_unread_pull_request_is_read_after_load_only_with_github_on(bool gitHubOn)
    {
        var client = new CountingGitHubClient();
        using var harness = await CreateHarnessAsync(
            "# Seeded entry\n`task` `!done` `repo:backlog`\n",
            client,
            gitHubOn,
            linkPullRequest: 708);
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();

        // Loaded: the rail opens on Now, across plans, which lists no unplanned entry.
        component.WaitForAssertion(() =>
            Assert.Contains("Seeded entry", harness.Context.Services.GetRequiredService<TasksDesktopState>().Rows.Select(row => row.PreviewTitle)));

        // The flag-off case is only meaningful if there was something to read.
        Assert.NotEmpty(Assert.Single(harness.Context.Services.GetRequiredService<TasksDesktopState>().Rows).PullRequestLinks);

        if (gitHubOn)
        {
            component.WaitForAssertion(() => Assert.True(client.StatusReads > 0));
        }
        else
        {
            Assert.Equal(0, client.StatusReads);
            Assert.Equal(0, client.StateReads);
        }
    }

    /// <summary>Switching the GitHub integration on after the list loaded checks
    /// then, rather than waiting for a reload that may not come.</summary>
    [Fact]
    public async Task Turning_github_on_later_reads_the_unread_pull_requests()
    {
        var client = new CountingGitHubClient();
        using var harness = await CreateHarnessAsync(
            "# Seeded entry\n`task` `!done` `repo:backlog`\n",
            client,
            gitHubOn: false,
            linkPullRequest: 708);
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();
        // Loaded: the rail opens on Now, across plans, which lists no unplanned entry.
        component.WaitForAssertion(() =>
            Assert.Contains("Seeded entry", harness.Context.Services.GetRequiredService<TasksDesktopState>().Rows.Select(row => row.PreviewTitle)));
        Assert.Equal(0, client.StatusReads);

        var features = Assert.IsType<AppFeatureSettingsStore>(harness.Context.Services.GetRequiredService<IAppFeatureSettings>());
        _ = features.SetEnabled(TasksFeatures.GitHubIntegration, true);

        component.WaitForAssertion(() => Assert.True(client.StatusReads > 0));
    }

    private static async Task<Harness> CreateHarnessAsync(
        string entryText,
        IGitHubClient? gitHubClient = null,
        bool gitHubOn = false,
        int? linkPullRequest = null)
    {
        var temp = new TemporaryDirectory("backlog-home-initial-load");
        var root = temp.Path;
        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));

        // Written through the real use case, so the store is left exactly as the
        // app leaves it — index and all.
        var saved = Assert.IsType<Ok<SaveTaskFromText.Response>>((await TasksTestHost.EntriesFor(store).SaveFromTextAsync(null, entryText, 0)).Value).Value;

        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));

        if (linkPullRequest is { } number)
        {
            var (repositories, _) = GitHubSettings.ParseText("JSdotNet/Backlog");
            gitHubSettings.SetRepositories(repositories);

            var linked = await TasksTestHost.EntriesFor(store).LinkToIssueAsync(
                saved.Entry.Id,
                "JSdotNet/Backlog",
                number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EntryProjectionDto.PullRequestTargetType,
                TestContext.Current.CancellationToken);
            Assert.IsNotType<Failure>(linked.Value);
        }

        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        _ = featureSettings.SetEnabled(TasksFeatures.GitHubIntegration, gitHubOn);

        var gitHub = new GitHubIntegration(gitHubSettings, gitHubClient ?? new StubGitHubClient(), new StubProbe());
        var devbookFolderSource = new DevbookFolderSource(gitHubSettings, store);

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddShellSurfaces();
        context.Services.AddSingleton(new ShellNavigationStore(Path.Combine(root, "shell", "shell-navigation.json")));
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(gitHub)));
        context.Services.AddSingleton<IAppUpdateService, UnsupportedAppUpdateService>();
        context.Services.AddSingleton<IDevbookFolderSource>(devbookFolderSource);
        // The Roadmap module the way a host wires it: a real plan document under the
        // same storage root, so the band draws what was stored rather than a fixture.
        PlanCalls.AddTo(context.Services, sp =>
            TasksTestHost.PlanningFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        // The band gathers an item's linked and tagged work through this port before it
        // opens the editor, so a host that composes the band composes the rollup with it.
        context.Services.AddSingleton<IRoadmapItemRollup>(sp =>
            new Backlog.Modules.Work.FileSystem.RoadmapItemRollupService(
                TasksTestHost.EntriesFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        context.Services.AddSingleton<IImportedPlanSource>(sp =>
            TasksTestHost.ImportedPlansFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapWorkChanges>(TasksTestHost.WorkChanges());
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        context.Services.AddSingleton<IRoadmapActualHours>(new ScriptedActualHours());
        context.Services.AddSingleton<IRoadmapViewPreferences>(new Backlog.Modules.Work.FileSystem.RoadmapViewPreferences(null));
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        // Over a registry that knows the configured repository, so the start-up
        // reconcile leaves a recorded pull request's owner/name as it was written.
        context.Services.AddScoped(sp => new TasksDesktopState(
            TasksTestHost.TaskStoreFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
            TasksTestHost.EntriesFor(TasksTestHost.RepositoryFor(sp.GetRequiredService<WorkspaceSettingsStore>()), new ConfiguredRepositoryDirectory()).DesktopHandlers(),
            sp.GetRequiredService<GitHubIntegration>(),
            TasksCopilotCli.Unavailable,
            toasts: sp.GetRequiredService<IToastChannel>(),
            pullRequestStates: TasksTestHost.PullRequestStatesOver(sp.GetRequiredService<GitHubIntegration>())));
        // Home answers the Inbox's Capture button through the module's runner and
        // injects it hard, so a host that renders Home composes the module and
        // picks where its sources are kept, the same as the application hosts do.
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton<ICaptureRunLog>(
            new CaptureRunLogStore(Path.Combine(root, "capture", "capture-runs.json")));
        context.Services.AddSingleton<ICaptureTargetLedger>(
            new CaptureTargetLedgerStore(Path.Combine(root, "capture", "capture-targets.json")));
        context.Services.AddCaptureModule();
        InboxTestHost.AddCaptureDelivery(context.Services);

        TasksTestHost.AddToastChannel(context.Services);
        // The Inbox pane the shell now composes: its state over the in-memory
        // module, the same terms as the Tasks state above.
        _ = InboxTestHost.AddInboxState(context.Services);

        return new Harness(temp, context);
    }

    /// <summary>Counts the pull request reads — the read by number Repository
    /// Management's source sends, and the one over REST it falls back to — and answers
    /// each like a GitHub that cannot find it: the count is the whole question here.</summary>
    // Differs from StubGitHubClient: counts the pull request reads and answers each as not found.
    private sealed class CountingGitHubClient : IGitHubClient
    {
        private int _statusReads;
        private int _stateReads;

        public int StatusReads => Volatile.Read(ref _statusReads);
        public int StateReads => Volatile.Read(ref _stateReads);

        public Task<GitHubIssue> CreateIssueAsync(GitHubRepositoryRef repository, string title, string? body, IEnumerable<string>? labels = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubIssueSnapshot> GetIssueAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<GitHubOpenPullRequest>> ListPullRequestsAsync(GitHubRepositoryRef repository, IReadOnlyCollection<int> numbers, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _statusReads);
            return Task.FromException<IReadOnlyList<GitHubOpenPullRequest>>(new GitHubException("Not Found"));
        }

        public Task<GitHubPullRequest> GetPullRequestAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _stateReads);
            return Task.FromException<GitHubPullRequest>(new GitHubException("Not Found"));
        }

        public Task<GitHubUploadedFile> UploadFileAsync(GitHubRepositoryRef repository, string path, string branch, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubCommittedFile> CommitFileAsync(GitHubRepositoryRef repository, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>The one repository the harness configures, under its own
    /// owner/name; everything else is unknown and forgotten once registered.</summary>
    private sealed class ConfiguredRepositoryDirectory : IRepositoryDirectory
    {
        private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

        public IReadOnlyList<TasksRepositoryRef> Repositories => [Backlog];

        public TasksRepositoryRef? Resolve(string name) =>
            string.Equals(name, Backlog.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, Backlog.Alias, StringComparison.OrdinalIgnoreCase)
                ? Backlog
                : null;

        public Result<TasksRepositoryRef> Register(string name) => new TasksRepositoryRef(name, name, name);
    }

    private sealed record Harness(TemporaryDirectory Temp, BunitContext Context) : IDisposable
    {
        public void Dispose()
        {
            Context.Dispose();
            TestDatabases.Release(Temp.Path);
            Temp.Dispose();
        }
    }
}
