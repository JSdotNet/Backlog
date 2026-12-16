using Backlog.Infrastructure.GitHub;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The service's whole job is translation: git's seven ways of not being on the
/// latest version become the four things a reader can do something about, and a
/// successful pull becomes news the panels hear. Both halves are asserted here,
/// because the pane trusts them and cannot check them.
/// </summary>
public sealed class DevbookUpdateServiceTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-devbook-update-tests");

    [Fact]
    public void Devbook_kept_in_the_storage_folder_has_no_latest_version_to_be_on()
    {
        var harness = CreateHarness();

        Assert.False(harness.Service.CanCheck(null));
        Assert.Null(harness.Service.Repository(null));
    }

    [Fact]
    public void A_repository_nobody_has_cloned_yet_cannot_be_checked()
    {
        var harness = CreateHarness(cloneDirectory: null);

        Assert.False(harness.Service.CanCheck(harness.Alias));
    }

    [Fact]
    public void An_alias_that_matches_no_configured_repository_cannot_be_checked()
    {
        var harness = CreateHarness();

        Assert.False(harness.Service.CanCheck("not-a-repository"));
    }

    /// <summary>No "bring the clone up to date" offer for an archived repository
    /// (local ADR 0029 §4): it cannot be checked, and a check or pull asked anyway
    /// reaches neither git nor GitHub. Unarchive offers it again.</summary>
    [Fact]
    public async Task An_archived_repositorys_clone_is_not_offered_an_update_until_it_is_unarchived()
    {
        var harness = CreateHarness(alongside: "JSdotNet/Other");
        Assert.IsType<Ok>(harness.Settings.SetRepositoryArchived(harness.Alias, archived: true).Value);

        Assert.False(harness.Service.CanCheck(harness.Alias));

        var check = await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);
        var pull = await harness.Service.PullAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.NotApplicable, check.Availability);
        Assert.Equal(DevbookUpdateAvailability.NotApplicable, pull.Availability);
        Assert.Equal(0, harness.Git.ChecksRequested);
        Assert.Equal(0, harness.Git.PullsRequested);

        // The repository itself is still found: the pane's "open the folder"
        // affordance asks for it, and a clone stays a clone while archived.
        Assert.NotNull(harness.Service.Repository(harness.Alias));

        Assert.IsType<Ok>(harness.Settings.SetRepositoryArchived(harness.Alias, archived: false).Value);
        Assert.True(harness.Service.CanCheck(harness.Alias));
    }

    [Fact]
    public async Task Checking_a_scope_with_no_clone_behind_it_asks_git_nothing()
    {
        var harness = CreateHarness();

        var state = await harness.Service.CheckAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.NotApplicable, state.Availability);
        Assert.Equal(0, harness.Git.ChecksRequested);
    }

    [Fact]
    public async Task A_clone_with_everything_the_remote_has_reports_up_to_date_and_offers_no_pull()
    {
        var harness = CreateHarness();
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.UpToDate, 0, 0, false, "origin/main", "On the latest version of origin/main.");

        var state = await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.UpToDate, state.Availability);
        Assert.False(state.CanPull);
        Assert.Equal("On the latest version of origin/main.", state.Message);
    }

    [Fact]
    public async Task A_clone_the_remote_has_moved_past_offers_a_pull_and_says_how_far_behind()
    {
        var harness = CreateHarness();
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 3, false, "origin/main", "3 commits behind origin/main.");

        var state = await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.UpdateAvailable, state.Availability);
        Assert.True(state.CanPull);
        Assert.Equal(3, state.BehindBy);
        Assert.Equal("3 behind", DevbookUpdatePresentation.BehindLabel(state));
        Assert.Equal("Pull latest", DevbookUpdatePresentation.ActionLabel(state));
    }

    /// <summary>
    /// Four git states, one screen state. Each still carries git's own sentence,
    /// because the reason is the useful half and this service has no better way of
    /// saying it than the tool that refused.
    /// </summary>
    [Theory]
    [InlineData(LocalGitRepositoryCurrency.Ahead, 0, false)]
    [InlineData(LocalGitRepositoryCurrency.Diverged, 2, false)]
    [InlineData(LocalGitRepositoryCurrency.NoUpstream, 0, false)]
    [InlineData(LocalGitRepositoryCurrency.Detached, 0, false)]
    [InlineData(LocalGitRepositoryCurrency.Unknown, 0, false)]
    [InlineData(LocalGitRepositoryCurrency.Behind, 4, true)]
    public async Task Everything_a_pull_cannot_fix_is_reported_as_blocked_with_gits_own_reason(
        LocalGitRepositoryCurrency currency,
        int behind,
        bool hasLocalChanges)
    {
        var harness = CreateHarness();
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            currency, 0, behind, hasLocalChanges, "origin/main", "the reason git gave");

        var state = await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.Blocked, state.Availability);
        Assert.False(state.CanPull);
        Assert.Equal("the reason git gave", state.Message);
        Assert.Null(DevbookUpdatePresentation.BehindLabel(state));
        Assert.Equal("Check now", DevbookUpdatePresentation.ActionLabel(state));
    }

    [Fact]
    public async Task A_successful_pull_tells_the_folder_source_its_content_was_replaced()
    {
        var harness = CreateHarness();
        harness.Git.NextPull = LocalGitRepositoryPullResult.Succeeded(
            "Pulled the latest JSdotNet/Backlog into the clone.",
            new LocalGitRepositoryUpdateCheck(LocalGitRepositoryCurrency.UpToDate, 0, 0, false, "origin/main", "On the latest version of origin/main."));

        var state = await harness.Service.PullAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(1, harness.Folders.ContentChangedAnnouncements);
        Assert.Equal(DevbookUpdateAvailability.UpToDate, state.Availability);
        Assert.Equal("Pulled the latest JSdotNet/Backlog into the clone.", state.Message);
    }

    [Fact]
    public async Task A_refused_pull_leaves_the_panels_alone_and_carries_the_refusal_up()
    {
        var harness = CreateHarness();
        harness.Git.NextPull = LocalGitRepositoryPullResult.Failed("There are local changes in the clone.");

        var state = await harness.Service.PullAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(0, harness.Folders.ContentChangedAnnouncements);
        Assert.Equal(DevbookUpdateAvailability.Blocked, state.Availability);
        Assert.Equal("There are local changes in the clone.", state.Message);
    }

    [Fact]
    public async Task Pulling_a_scope_with_no_clone_behind_it_asks_git_nothing_and_announces_nothing()
    {
        var harness = CreateHarness();

        var state = await harness.Service.PullAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(DevbookUpdateAvailability.NotApplicable, state.Availability);
        Assert.Equal(0, harness.Git.PullsRequested);
        Assert.Equal(0, harness.Folders.ContentChangedAnnouncements);
    }

    [Fact]
    public async Task The_check_is_asked_about_the_clone_the_knowledge_is_actually_read_from()
    {
        var harness = CreateHarness();

        await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(harness.CloneDirectory, harness.Git.LastCloneDirectory);
        Assert.Equal("JSdotNet/Backlog", harness.Git.LastRepository?.FullName);
    }

    // --- The clone alone, and the answer the overview already holds ----------

    /// <summary>The version control is the clone's: a branch is kept current by
    /// the snapshot's own cadence, so it offers no control of its own.</summary>
    [Fact]
    public void Only_a_scope_reading_its_clone_has_a_clone_to_update()
    {
        var harness = CreateHarness();
        var branchHarness = CreateHarness(cloneDirectory: null);

        Assert.True(harness.Service.CanUpdateClone(harness.Alias));
        Assert.False(branchHarness.Service.CanUpdateClone(branchHarness.Alias));
        Assert.False(harness.Service.CanUpdateClone(null));
    }

    /// <summary>The overview's look at the clone is the check a press would have
    /// run, so the pane is handed the same state without asking git again.</summary>
    [Fact]
    public async Task The_overviews_look_at_the_clone_is_the_state_a_check_would_give()
    {
        var harness = CreateHarness(withOverview: true);
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 3, false, "origin/main", "3 commits behind origin/main.");
        await harness.Overview!.LoadAsync(harness.Alias, TestContext.Current.CancellationToken);
        var checks = harness.Git.ChecksRequested;

        var seeded = harness.Service.SeededState(harness.Alias);
        var checkedState = await harness.Service.CheckAsync(harness.Alias, TestContext.Current.CancellationToken);

        Assert.Equal(checkedState, seeded);
        Assert.True(seeded!.CanPull);
        Assert.Equal(checks + 1, harness.Git.ChecksRequested);
    }

    /// <summary>The seed follows the clone's answer as soon as it lands, not once
    /// every branch has been compared.</summary>
    [Fact]
    public async Task The_clones_answer_seeds_the_state_before_the_comparisons_land()
    {
        var harness = CreateHarness(withOverview: true, holdComparisons: true);
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 3, false, "origin/main", "3 commits behind origin/main.");

        var load = harness.Overview!.LoadAsync(harness.Alias, TestContext.Current.CancellationToken);
        await harness.Overview.WhenLocalCheckedAsync(harness.Alias, TestContext.Current.CancellationToken);

        var seeded = harness.Service.SeededState(harness.Alias);
        Assert.Null(harness.Overview.Current(harness.Alias));
        Assert.Equal(DevbookUpdateAvailability.UpdateAvailable, seeded!.Availability);
        Assert.Equal(3, seeded.BehindBy);

        harness.Comparisons!.Gate!.SetResult();
        await load;
    }

    [Fact]
    public void Nothing_loaded_seeds_nothing()
    {
        var harness = CreateHarness(withOverview: true);

        Assert.Null(harness.Service.SeededState(harness.Alias));
    }

    /// <summary>A pull moves the clone, so the clone's row follows it; the
    /// branches are not asked about again.</summary>
    [Fact]
    public async Task A_pull_leaves_the_overview_holding_the_clone_it_left()
    {
        var harness = CreateHarness(withOverview: true);
        harness.Git.NextCheck = new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 3, false, "origin/main", "3 commits behind origin/main.");
        await harness.Overview!.LoadAsync(harness.Alias, TestContext.Current.CancellationToken);

        await harness.Service.PullAsync(harness.Alias, TestContext.Current.CancellationToken);

        var local = harness.Overview.Current(harness.Alias)!.Local!;
        Assert.Equal(LocalGitRepositoryCurrency.UpToDate, local.Currency);
        Assert.Equal(DevbookUpdateAvailability.UpToDate, harness.Service.SeededState(harness.Alias)!.Availability);
    }

    [Fact]
    public void The_busy_word_follows_which_of_the_two_things_the_button_is_doing()
    {
        Assert.Equal("Checking", DevbookUpdatePresentation.BusyLabel(DevbookUpdateState.NotChecked));
        Assert.Equal("Pulling", DevbookUpdatePresentation.BusyLabel(
            new DevbookUpdateState(DevbookUpdateAvailability.UpdateAvailable, 1, null)));
    }

    [Fact]
    public void One_commit_behind_still_reads_as_a_count_rather_than_as_a_bare_number()
    {
        var state = new DevbookUpdateState(DevbookUpdateAvailability.UpdateAvailable, 1, null);

        Assert.Equal("1 behind", DevbookUpdatePresentation.BehindLabel(state));
    }

    /// <summary>
    /// Three states, three colours. Asserted because the class is the only thing
    /// that tells "on the latest version" apart from "git refused" for somebody
    /// scanning the line rather than reading it.
    /// </summary>
    [Fact]
    public void The_status_line_wears_a_different_modifier_for_each_state_worth_distinguishing()
    {
        var classes = new[]
        {
            DevbookUpdateAvailability.NotChecked,
            DevbookUpdateAvailability.UpToDate,
            DevbookUpdateAvailability.UpdateAvailable,
            DevbookUpdateAvailability.Blocked
        }.Select(availability => DevbookUpdatePresentation.StatusClass(new DevbookUpdateState(availability, 0, null))).ToArray();

        Assert.All(classes, css => Assert.StartsWith("devbook-stack__update-status", css, StringComparison.Ordinal));
        Assert.Equal(classes.Length, classes.Distinct(StringComparer.Ordinal).Count());
    }

    // --- "Pull needed" ----------------------------------------------------------

    /// <summary>A clone that is behind its upstream says so, whether a pull would
    /// work or something is in the way of one; the reader should not have to press
    /// "Check now" to find out.</summary>
    [Fact]
    public void A_clone_a_pull_would_bring_level_warns_that_a_pull_is_needed()
    {
        var state = DevbookUpdateState.From(new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 3, false, "origin/main", "3 commits behind origin/main."));

        Assert.Equal(
            "Local devbook is 3 commits behind origin/main — pull needed.",
            DevbookUpdatePresentation.PullNeededWarning(state));
    }

    [Fact]
    public void One_commit_behind_warns_in_the_singular()
    {
        var state = DevbookUpdateState.From(new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.Behind, 0, 1, false, "origin/main", "1 commit behind origin/main."));

        Assert.Equal(
            "Local devbook is 1 commit behind origin/main — pull needed.",
            DevbookUpdatePresentation.PullNeededWarning(state));
    }

    /// <summary>Behind with local changes, or diverged: still a pull needed, and
    /// git's own reason says what is in the way of it.</summary>
    [Theory]
    [InlineData(LocalGitRepositoryCurrency.Behind, 0, 2, true)]
    [InlineData(LocalGitRepositoryCurrency.Diverged, 1, 2, false)]
    public void A_clone_behind_with_something_in_the_way_warns_with_gits_reason(
        LocalGitRepositoryCurrency currency,
        int ahead,
        int behind,
        bool hasLocalChanges)
    {
        var state = DevbookUpdateState.From(new LocalGitRepositoryUpdateCheck(
            currency, ahead, behind, hasLocalChanges, "origin/main", "Commit or discard them first."));

        Assert.Equal(
            "Pull needed: Commit or discard them first.",
            DevbookUpdatePresentation.PullNeededWarning(state));
    }

    [Theory]
    [InlineData(LocalGitRepositoryCurrency.UpToDate)]
    [InlineData(LocalGitRepositoryCurrency.Ahead)]
    [InlineData(LocalGitRepositoryCurrency.NoUpstream)]
    [InlineData(LocalGitRepositoryCurrency.Detached)]
    [InlineData(LocalGitRepositoryCurrency.Unknown)]
    public void A_clone_that_is_not_behind_warns_of_nothing(LocalGitRepositoryCurrency currency)
    {
        var state = DevbookUpdateState.From(new LocalGitRepositoryUpdateCheck(
            currency, currency is LocalGitRepositoryCurrency.Ahead ? 2 : 0, 0, false, "origin/main", "whatever git said"));

        Assert.Null(DevbookUpdatePresentation.PullNeededWarning(state));
        Assert.Null(DevbookUpdatePresentation.PullNeededWarning(DevbookUpdateState.NotChecked));
        Assert.Null(DevbookUpdatePresentation.PullNeededWarning(DevbookUpdateState.NotApplicable));
    }

    /// <summary>The warning wears a modifier of its own — the alert tone — apart
    /// from "on the latest version" and from a refusal that is not about being
    /// behind.</summary>
    [Fact]
    public void A_behind_clone_wears_the_warning_modifier_whether_or_not_a_pull_would_work()
    {
        var pullable = new DevbookUpdateState(DevbookUpdateAvailability.UpdateAvailable, 3, "3 behind.");
        var blockedBehind = new DevbookUpdateState(DevbookUpdateAvailability.Blocked, 2, "local changes");

        Assert.Contains("devbook-stack__update-status--behind", DevbookUpdatePresentation.StatusClass(pullable), StringComparison.Ordinal);
        Assert.Contains("devbook-stack__update-status--behind", DevbookUpdatePresentation.StatusClass(blockedBehind), StringComparison.Ordinal);
        Assert.DoesNotContain("--behind", DevbookUpdatePresentation.StatusClass(DevbookUpdateState.Blocked("unreachable")), StringComparison.Ordinal);
        Assert.DoesNotContain("--behind", DevbookUpdatePresentation.StatusClass(new DevbookUpdateState(DevbookUpdateAvailability.UpToDate, 0, null)), StringComparison.Ordinal);
    }

    /// <param name="alongside">A second repository configured after the one
    /// under test, for a test that archives it: one repository must stay
    /// active.</param>
    /// <param name="holdComparisons">Lists a second branch whose comparison
    /// waits for the test to release <see cref="Harness.Comparisons"/>' gate.</param>
    private Harness CreateHarness(string? cloneDirectory = "clone", bool withOverview = false, string? alongside = null, bool holdComparisons = false)
    {
        var gitHubSettings = new GitHubSettingsStore(_temp.Combine("github", Guid.NewGuid().ToString("n"), "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText(alongside is null ? "JSdotNet/Backlog" : $"JSdotNet/Backlog\n{alongside}");
        Assert.Empty(errors);

        var resolvedClone = cloneDirectory is null ? null : _temp.Combine(cloneDirectory);
        var repository = repositories[0] with
        {
            CloneDirectory = resolvedClone,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHubSettings.SetRepositories([repository, .. repositories.Skip(1)]).Value);

        var git = new ScriptedGitRepositoryService();
        var folders = new AnnouncementCountingFolderSource();

        DevbookBranchOverview? overview = null;
        ScriptedBranchComparisons? comparisons = null;
        if (withOverview)
        {
            // The overview looks at a clone only where the folder is there.
            if (resolvedClone is not null) Directory.CreateDirectory(resolvedClone);

            var catalog = new StubBranchCatalog { Branches = { "main" }, Heads = { [string.Empty] = new GitHubBranchHead("main", "sha-main") } };
            comparisons = new ScriptedBranchComparisons();
            if (holdComparisons)
            {
                catalog.Branches.Add("feature/a");
                comparisons.Gate = new TaskCompletionSource();
            }

            overview = new DevbookBranchOverview(gitHubSettings, catalog, new DevbookBranchComparisons(comparisons), git);
        }

        return new Harness(
            new DevbookUpdateService(gitHubSettings, git, folders, overview: overview),
            git,
            folders,
            repository.Alias,
            resolvedClone,
            gitHubSettings,
            overview,
            comparisons);
    }

    private sealed record Harness(
        DevbookUpdateService Service,
        ScriptedGitRepositoryService Git,
        AnnouncementCountingFolderSource Folders,
        string Alias,
        string? CloneDirectory,
        GitHubSettingsStore Settings,
        DevbookBranchOverview? Overview = null,
        ScriptedBranchComparisons? Comparisons = null);

    public void Dispose() => _temp.Dispose();
}

/// <summary>
/// A git adapter that answers what a test told it to and records what it was
/// asked. The real one is exercised against real repositories in
/// <c>LocalGitRepositoryUpdateTests</c>; what is under test here is the
/// translation on top of it, which needs the answers held still.
/// </summary>
internal sealed class ScriptedGitRepositoryService : ILocalGitRepositoryService
{
    internal LocalGitRepositoryUpdateCheck NextCheck { get; set; } =
        new(LocalGitRepositoryCurrency.UpToDate, 0, 0, false, "origin/main", "On the latest version of origin/main.");

    internal LocalGitRepositoryPullResult NextPull { get; set; } =
        LocalGitRepositoryPullResult.Succeeded("Pulled.", new LocalGitRepositoryUpdateCheck(
            LocalGitRepositoryCurrency.UpToDate, 0, 0, false, "origin/main", "On the latest version of origin/main."));

    internal int ChecksRequested { get; private set; }

    /// <summary>When set, a check throws it — a git that is not there at all.</summary>
    internal Exception? CheckFailure { get; set; }

    internal int PullsRequested { get; private set; }

    internal GitHubRepositoryRef? LastRepository { get; private set; }

    internal string? LastCloneDirectory { get; private set; }

    /// <summary>What the pull does to the folder on disk, for a test that wants
    /// to see whether the pane re-read it. A real pull replaces files; nothing
    /// else about this fake can.</summary>
    internal Action? OnPull { get; set; }

    public LocalGitRepositoryStatus GetStatus(GitHubRepositoryRef repository, string? cloneDirectory) =>
        new(cloneDirectory, IsCloned: true, CanClone: false, Summary: "Local clone is ready.");

    public Task<LocalGitRepositoryCloneResult> CloneAsync(GitHubRepositoryRef repository, string? cloneDirectory, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("These tests never clone.");

    public Task<LocalGitRepositoryUpdateCheck> CheckForUpdatesAsync(GitHubRepositoryRef repository, string? cloneDirectory, CancellationToken cancellationToken = default)
    {
        ChecksRequested++;
        LastRepository = repository;
        LastCloneDirectory = cloneDirectory;
        return CheckFailure is null ? Task.FromResult(NextCheck) : Task.FromException<LocalGitRepositoryUpdateCheck>(CheckFailure);
    }

    public Task<LocalGitRepositoryPullResult> PullAsync(GitHubRepositoryRef repository, string? cloneDirectory, CancellationToken cancellationToken = default)
    {
        PullsRequested++;
        LastRepository = repository;
        LastCloneDirectory = cloneDirectory;
        if (NextPull.Success) OnPull?.Invoke();
        return Task.FromResult(NextPull);
    }
}

/// <summary>
/// A folder source that resolves nothing and counts the one thing this test cares
/// about: whether the panels were told to re-read.
/// </summary>
// Differs from StubFolderSource: resolves nothing and counts the re-read announcements.
internal sealed class AnnouncementCountingFolderSource : IDevbookFolderSource
{
    public event Action? Changed;

    internal int ContentChangedAnnouncements { get; private set; }

    public string StorageDirectory => Path.GetTempPath();

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => DevbookFolderSetting.Defaults();

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
        DevbookFolderLocation.Unavailable(key, "Nothing is configured in this fixture.");

    public void NotifyContentChanged()
    {
        ContentChangedAnnouncements++;
        Changed?.Invoke();
    }
}
