using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests.FileSystem;

/// <summary>
/// What a devbook folder resolves to when its repository is read from a
/// branch, and — the point of the whole change — whether the caller may write to
/// what it was handed.
/// </summary>
public class DevbookFolderSourceBranchTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devbook-folder-source-branch-tests");

    private string _root => _temp.Path;

    private string WorkspaceRoot => Path.Combine(_root, "workspace");

    private string AppData => Path.Combine(_root, "appdata");

    private GitHubSettingsStore Settings()
    {
        var store = new GitHubSettingsStore(Path.Combine(_root, "github.json"), () => WorkspaceRoot);
        Assert.IsType<Ok>(store.SetRepositories([new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog")]).Value);
        return store;
    }

    private WorkspaceSettingsStore Workspace() => new(AppData, Path.Combine(AppData, "settings.json"));

    private DevbookFolderSource Source(GitHubSettingsStore settings, IDevbookSnapshotCache? snapshots) =>
        new(settings, Workspace(), snapshots);

    /// <summary>Waits for whatever background fetch a resolve started, so the
    /// next resolve sees its outcome rather than racing it. A gated stub is
    /// released here, after the pending fetch has been taken hold of: released
    /// earlier, the fetch can finish before there is anything to wait on.</summary>
    private static async Task Settle(DevbookFolderSource source, GitHubSettingsStore settings, StubSnapshotCache cache)
    {
        var pending = source.PendingFetch(settings.Current.Find("backlog")!);
        cache.FetchGate?.TrySetResult();
        if (pending is not null) await pending;
    }

    // --- The evidence source -----------------------------------------------------

    private const string PublishedRun = "3f9c2e1/journeys/.devbook/domain/work/scenarios/fill-the-backlog/run.json";

    /// <summary>A repository's evidence is the snapshot of <c>evidence/main</c>: the
    /// first ask starts its index download without waiting on it and answers none,
    /// the download landing is announced, and the next ask names the evidence commit
    /// and where each published run sits.</summary>
    [Fact]
    public async Task The_evidence_ref_is_fetched_on_demand_and_names_its_commit()
    {
        var snapshotPath = Path.Combine(_root, "evidence");
        var cache = new StubSnapshotCache(snapshotPath, fetched: false, PublishedRun, "3f9c2e1/manifest.json") { FetchGate = new TaskCompletionSource() };
        var settings = Settings();
        var source = Source(settings, cache);
        var announced = 0;
        source.Changed += () => Interlocked.Increment(ref announced);

        Assert.Null(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
        var pending = source.PendingEvidenceFetch(settings.Current.Find("backlog")!);
        cache.FetchGate!.TrySetResult();
        if (pending is not null) await pending;
        var evidence = await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal(1, announced);
        Assert.NotNull(evidence);
        Assert.Equal(DevbookEvidence.DefaultRef, evidence.Ref);
        Assert.Equal("sha-1", evidence.Commit);
        Assert.Equal(1, cache.Fetches);
        Assert.Equal(
            Path.Combine(snapshotPath, "3f9c2e1", "journeys", ".devbook", "domain", "work", "scenarios", "fill-the-backlog"),
            evidence.RunFolder(".devbook/domain/work/scenarios/fill-the-backlog"));

        // A second ask inside the recheck interval asks GitHub nothing.
        Assert.NotNull(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
        Assert.Equal(1, cache.Fetches);
    }

    /// <summary>A repository that never published has no evidence and reads as
    /// before: the failed fetch announces nothing, so no panel reloads for it.</summary>
    [Fact]
    public async Task A_repository_without_the_evidence_ref_has_no_evidence()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: false) { Failure = "No branch evidence/main." };
        var settings = Settings();
        var source = Source(settings, cache);
        var announced = 0;
        source.Changed += () => Interlocked.Increment(ref announced);

        Assert.Null(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
        if (source.PendingEvidenceFetch(settings.Current.Find("backlog")!) is { } pending) await pending;
        Assert.Null(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
        Assert.Equal(0, announced);
        Assert.Null(await new DevbookFolderSource(Settings(), Workspace()).PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
    }

    /// <summary>An evidence file is fetched when it is not on disk, and nothing
    /// outside the evidence is ever asked for.</summary>
    [Fact]
    public async Task Evidence_files_are_fetched_only_inside_the_evidence_and_only_when_missing()
    {
        var snapshotPath = Path.Combine(_root, "evidence");
        var cache = new StubSnapshotCache(snapshotPath, fetched: true, PublishedRun);
        var source = Source(Settings(), cache);
        var evidence = await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken);
        Assert.NotNull(evidence);
        var folder = evidence.RunFolder(".devbook/domain/work/scenarios/fill-the-backlog")!;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "run.json"), "{}");

        await source.PrepareEvidenceFilesAsync(
            evidence,
            [Path.Combine(folder, "run.json"), Path.Combine(folder, "cart.png"), Path.Combine(_root, "elsewhere.png")],
            TestContext.Current.CancellationToken);

        Assert.Equal(["3f9c2e1/journeys/.devbook/domain/work/scenarios/fill-the-backlog/cart.png"], Assert.Single(cache.Selections));
    }

    // --- The repository's own evidence source ---------------------------------------

    /// <summary>A repository that names another ref is read from that ref, and every
    /// file of it is fetched from there too.</summary>
    [Fact]
    public async Task A_repository_that_names_an_evidence_ref_is_read_from_it()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, PublishedRun);
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", "evidence/release", null).Value);
        var source = Source(settings, cache);

        var evidence = await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken);
        Assert.NotNull(evidence);
        if (source.PendingEvidenceFetch(settings.Current.Find("backlog")!) is { } pending) await pending;
        await source.PrepareEvidenceFilesAsync(
            evidence,
            [Path.Combine(evidence.RunFolder(".devbook/domain/work/scenarios/fill-the-backlog")!, "cart.png")],
            TestContext.Current.CancellationToken);

        Assert.Equal("evidence/release", evidence.Ref);
        Assert.All(cache.Refs, used => Assert.Equal("evidence/release", used));
        Assert.NotEmpty(cache.Refs);
    }

    /// <summary>An empty ref turns the evidence source off: no evidence, and GitHub is
    /// never asked for it, so the viewers read the chapter's own runs as before.</summary>
    [Fact]
    public async Task An_empty_evidence_ref_turns_the_source_off()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, PublishedRun);
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", "", null).Value);
        var source = Source(settings, cache);

        Assert.Null(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
        Assert.Null(source.PendingEvidenceFetch(settings.Current.Find("backlog")!));
        Assert.Equal(0, cache.Fetches);
        Assert.Empty(cache.Refs);
    }

    [Theory]
    [InlineData(null, "evidence/main")]
    [InlineData("evidence/release", "evidence/release")]
    [InlineData("", null)]
    public void The_configured_evidence_ref_is_answered_from_the_settings_alone(string? configured, string? expected)
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: false, PublishedRun);
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", configured, null).Value);
        IDevbookFolderSource source = Source(settings, cache);

        Assert.Equal(expected, source.EvidenceRef("backlog"));
        Assert.Equal(0, cache.Fetches);
    }

    /// <summary>A prefix narrows the evidence to the folder it names inside the ref: a
    /// run published outside it is no run of this repository's, and the files keep
    /// their ref-relative paths so they are fetched where they are.</summary>
    [Fact]
    public async Task A_prefix_reads_only_the_runs_under_it()
    {
        const string underMain = "main/journeys/.devbook/domain/work/scenarios/fill-the-backlog/run.json";
        const string outside = "release/3f9c2e1/journeys/.devbook/domain/work/scenarios/fill-the-backlog/run.json";
        var snapshotPath = Path.Combine(_root, "evidence");
        var cache = new StubSnapshotCache(snapshotPath, fetched: true, outside, underMain);
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", null, "main").Value);

        var evidence = await Source(settings, cache).PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken);

        Assert.NotNull(evidence);
        Assert.Equal(DevbookEvidence.DefaultRef, evidence.Ref);
        Assert.Equal("main", evidence.Prefix);
        Assert.Equal([underMain], evidence.Files);
        Assert.Equal(
            Path.Combine(snapshotPath, "main", "journeys", ".devbook", "domain", "work", "scenarios", "fill-the-backlog"),
            evidence.RunFolder(".devbook/domain/work/scenarios/fill-the-backlog"));
    }

    /// <summary>Changing the source is read at the next ask, not after a restart.</summary>
    [Fact]
    public async Task A_changed_source_is_read_at_the_next_ask()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, PublishedRun, "other/journeys/x/run.json");
        var settings = Settings();
        var source = Source(settings, cache);

        Assert.Equal(2, (await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken))!.Files.Count);

        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", null, "other").Value);
        Assert.Equal(["other/journeys/x/run.json"], (await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken))!.Files);

        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", "", null).Value);
        Assert.Null(await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken));
    }

    // --- A feature branch's evidence ref ----------------------------------------------

    private const string BranchRef = "evidence/claude-guest-checkout";

    /// <summary>A feature branch's evidence is its own ref, read whole: the repository's
    /// custom evidence ref and folder are the default branch's alone. The first ask waits
    /// on the index download, which only the ref asked for, and the next asks GitHub
    /// nothing inside the recheck interval, however the ref is spaced.</summary>
    [Fact]
    public async Task A_branch_evidence_ref_is_read_whole_beside_the_configured_one()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: false, "abc1234/manifest.json", "abc1234/capture/03-paid.png");
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", "proof/main", "main").Value);
        var source = Source(settings, cache);

        var evidence = await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken);

        Assert.NotNull(evidence);
        Assert.Equal(BranchRef, evidence.Ref);
        Assert.Equal(string.Empty, evidence.Prefix);
        Assert.Equal(["abc1234/manifest.json", "abc1234/capture/03-paid.png"], evidence.Files);
        Assert.Equal([BranchRef], cache.Refs);

        Assert.Equal(BranchRef, (await source.PrepareBranchEvidenceAsync("backlog", $" {BranchRef} ", TestContext.Current.CancellationToken))?.Ref);
        Assert.Equal(1, cache.Fetches);
    }

    /// <summary>A branch ref's download landing reloads no open panel: its one reader
    /// waited on it, and a pull request list probing every branch must not reload the
    /// Devbook once per branch. The configured ref still announces its own.</summary>
    [Fact]
    public async Task A_branch_evidence_ref_that_lands_announces_nothing()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: false, "abc1234/manifest.json") { PerRef = true };
        var settings = Settings();
        var source = Source(settings, cache);
        var announced = 0;
        source.Changed += () => Interlocked.Increment(ref announced);

        Assert.NotNull(await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken));
        Assert.NotNull(await source.PrepareBranchEvidenceAsync("backlog", "evidence/claude-other", TestContext.Current.CancellationToken));

        Assert.Equal(2, cache.Fetches);
        Assert.Equal(0, announced);
    }

    /// <summary>The configured ref and a branch ref are cached apart: asking one never
    /// answers with the other.</summary>
    [Fact]
    public async Task The_configured_and_a_branch_evidence_ref_are_cached_apart()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, PublishedRun);
        var source = Source(Settings(), cache);

        Assert.Equal(DevbookEvidence.DefaultRef, (await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken))?.Ref);
        Assert.Equal(BranchRef, (await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken))?.Ref);
        Assert.Equal(DevbookEvidence.DefaultRef, (await source.PrepareEvidenceAsync("backlog", TestContext.Current.CancellationToken))?.Ref);
    }

    /// <summary>A branch that never published has no ref; the miss is remembered per
    /// spelling, so a list that asks on every render costs GitHub one request per
    /// spelling per interval and reloads no panel.</summary>
    [Fact]
    public async Task A_missing_branch_evidence_ref_is_asked_for_once_per_interval()
    {
        const string dashed = "evidence/Claude-Guest_Checkout";
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: false) { Failure = $"No branch {BranchRef}." };
        var source = Source(Settings(), cache);
        var announced = 0;
        source.Changed += () => Interlocked.Increment(ref announced);

        foreach (var _ in Enumerable.Range(0, 3))
        {
            Assert.Null(await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken));
            Assert.Null(await source.PrepareBranchEvidenceAsync("backlog", dashed, TestContext.Current.CancellationToken));
        }

        Assert.Equal([BranchRef, dashed], cache.Refs);
        Assert.Equal(0, announced);
    }

    /// <summary>A repository whose evidence source is off reads no branch's evidence
    /// either, and GitHub is never asked.</summary>
    [Fact]
    public async Task An_evidence_source_turned_off_reads_no_branch_evidence()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, "abc1234/manifest.json");
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetEvidenceSource("backlog", "", null).Value);
        var source = Source(settings, cache);

        Assert.Null(await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken));
        Assert.Equal(0, cache.Fetches);
        Assert.Empty(cache.Refs);
        Assert.Null(await new DevbookFolderSource(Settings(), Workspace()).PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken));
        Assert.Null(await source.PrepareBranchEvidenceAsync("unknown", BranchRef, TestContext.Current.CancellationToken));
    }

    /// <summary>The configured ref is the default branch's evidence, never a feature
    /// branch's, so asking for it as a branch's answers none.</summary>
    [Fact]
    public async Task The_configured_evidence_ref_is_no_branch_s()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, "abc1234/manifest.json");
        var source = Source(Settings(), cache);

        Assert.Null(await source.PrepareBranchEvidenceAsync("backlog", DevbookEvidence.DefaultRef, TestContext.Current.CancellationToken));
        Assert.Equal(0, cache.Fetches);
    }

    /// <summary>An archived repository's branch evidence is served from disk as it is,
    /// and GitHub is never asked for it (local ADR 0102 §2).</summary>
    [Fact]
    public async Task An_archived_repository_s_branch_evidence_is_served_as_it_is()
    {
        var cache = new StubSnapshotCache(Path.Combine(_root, "evidence"), fetched: true, "abc1234/manifest.json");
        var settings = TwoRepositories();
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var source = Source(settings, cache);

        Assert.Equal(BranchRef, (await source.PrepareBranchEvidenceAsync("backlog", BranchRef, TestContext.Current.CancellationToken))?.Ref);
        Assert.Equal(0, cache.Fetches);
    }

    // --- The default repository (local ADR 0102) ---------------------------------

    /// <summary>The devbook-only composition answers an unscoped question for the
    /// default repository, which is the first active one: an archived first entry is
    /// passed over for the next.</summary>
    [Fact]
    public void An_unscoped_question_falls_back_to_the_first_active_repository()
    {
        var settings = new GitHubSettingsStore(Path.Combine(_root, "github.json"), () => WorkspaceRoot);
        Assert.IsType<Ok>(settings.SetRepositories(
        [
            new GitHubRepositoryRef("budget", "innovadis-dev", "Budgetbeheer"),
            new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog")
        ]).Value);
        Assert.IsType<Ok>(settings.SetRepositoryArchived("budget", archived: true).Value);

        var location = new DevbookFolderSource(settings, Workspace(), useRepositoryFallbackWhenNoAlias: true).Resolve(".domain");

        Assert.Equal("JSdotNet/Backlog", location.RepositoryFullName);
    }

    // --- An archived repository (local ADR 0102 §2) ---------------------------

    /// <summary>Only a clone of an active repository is editable: an archived
    /// repository's clone still reads, says it is archived, and refuses every
    /// edit — and Unarchive gives the edit back with nothing re-entered.</summary>
    [Fact]
    public void An_archived_repositorys_clone_reads_and_is_not_editable_until_it_is_unarchived()
    {
        var settings = TwoRepositories();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var source = Source(settings, new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true));

        var archived = source.Resolve(".domain", "backlog");

        Assert.True(archived.Available);
        Assert.Equal(DevbookSourceKind.LocalFolder, archived.Source);
        Assert.True(archived.RepositoryArchived);
        Assert.False(archived.CanEdit);
        Assert.Equal(Path.Combine(clone, ".domain"), archived.FullPath);

        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: false).Value);
        var unarchived = source.Resolve(".domain", "backlog");

        Assert.False(unarchived.RepositoryArchived);
        Assert.True(unarchived.CanEdit);
    }

    /// <summary>No automatic snapshot fetch: the snapshot on disk is served as it
    /// is, and neither the resolve nor the head re-check behind it asks GitHub.</summary>
    [Fact]
    public void An_archived_repositorys_snapshot_is_served_as_it_is_and_nothing_is_fetched()
    {
        var settings = TwoRepositories();
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".domain/context-map.md");
        var source = Source(settings, cache);

        var location = source.Resolve(".domain", "backlog");

        Assert.True(location.Available);
        Assert.Equal(DevbookSourceKind.Branch, location.Source);
        Assert.True(location.RepositoryArchived);
        Assert.False(location.CanEdit);
        Assert.Null(source.PendingFetch(settings.Current.Find("backlog")!));
        Assert.Equal(0, cache.Fetches);
    }

    /// <summary>With no snapshot on disk there is nothing to read, and the answer
    /// says why rather than "fetching": nothing is on its way.</summary>
    [Fact]
    public void An_archived_repository_with_no_snapshot_says_it_is_archived_and_fetches_nothing()
    {
        var settings = TwoRepositories();
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false, ".domain/context-map.md");
        var source = Source(settings, cache);

        var location = source.Resolve(".domain", "backlog");

        Assert.False(location.Available);
        Assert.False(location.Pending);
        Assert.True(location.RepositoryArchived);
        Assert.Contains("archived", location.Message, StringComparison.Ordinal);
        Assert.Null(source.PendingFetch(settings.Current.Find("backlog")!));
        Assert.Equal(0, cache.Fetches);
    }

    /// <summary>Preparing a listing or an area is the panels' own way of asking
    /// for files, and for an archived repository it asks for none: what is on
    /// disk is what reads.</summary>
    [Fact]
    public async Task Preparing_an_archived_repositorys_snapshot_fetches_nothing()
    {
        var settings = TwoRepositories();
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md", ".arc42/_meta/index.json");
        var source = Source(settings, cache);

        var listing = await source.PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);
        var content = await source.PrepareContentAsync(".arc42", "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(listing.Available);
        Assert.True(content.Available);
        Assert.True(content.RepositoryArchived);
        Assert.Empty(cache.Selections);
        Assert.Equal(0, cache.Fetches);
    }

    /// <summary>An archived repository needs an active one beside it: the
    /// registry never holds only archived repositories (local ADR 0102).</summary>
    private GitHubSettingsStore TwoRepositories()
    {
        var store = new GitHubSettingsStore(Path.Combine(_root, "github.json"), () => WorkspaceRoot);
        Assert.IsType<Ok>(store.SetRepositories(
        [
            new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog"),
            new GitHubRepositoryRef("other", "JSdotNet", "Other")
        ]).Value);
        return store;
    }

    // --- A review folder (local ADR 0089 §4) ------------------------------------

    /// <summary>The list the menu draws a tab per folder from is the registry's, read
    /// through the port, so Devbook never reaches for the repository itself.</summary>
    [Fact]
    public void The_review_folders_are_the_ones_the_registry_lists()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "docs/guides").Value);
        var source = Source(settings, snapshots: null);

        Assert.Equal(["defaults", "docs/guides"], source.ReviewFolders("backlog"));
        Assert.Empty(source.ReviewFolders("nope"));
        Assert.Empty(source.ReviewFolders(null));
    }

    [Fact]
    public void A_port_that_predates_review_folders_lists_none() =>
        Assert.Empty(((IDevbookFolderSource)new LegacyFolderSource()).ReviewFolders("backlog"));

    /// <summary>The scenario "A clone with editing on": the folder reads from the
    /// clone, and nothing in it is editable.</summary>
    [Fact]
    public void A_review_folder_reads_from_the_clone_and_is_never_editable()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, "defaults", "guides"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);

        var location = Source(settings, new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true))
            .Resolve(DevbookReviewFolders.Key("defaults"), "backlog");

        Assert.True(location.Available);
        Assert.Equal(DevbookSourceKind.LocalFolder, location.Source);
        Assert.Equal(Path.Combine(clone, "defaults"), location.FullPath);
        Assert.False(location.RepositoryArchived);
        Assert.False(location.CanEdit);
    }

    /// <summary>The scenario "A device with no clone": the folder reads from the
    /// snapshot of the repository's devbook branch, and a remark is keyed by that
    /// branch as a section's is.</summary>
    [Fact]
    public void A_review_folder_reads_from_the_devbook_branchs_snapshot_without_a_clone()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: false).Value);
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);
        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, "defaults/guides/setup.md"))
            .Resolve(DevbookReviewFolders.Key("defaults"), "backlog");

        Assert.True(location.Available);
        Assert.Equal(DevbookSourceKind.Branch, location.Source);
        Assert.Equal(Path.Combine(snapshot, "defaults"), location.FullPath);
        Assert.Equal("release/2.0", location.Branch);
        Assert.False(location.CanEdit);
    }

    [Fact]
    public void A_folder_the_repository_does_not_list_is_unavailable()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, "defaults"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);

        var location = Source(settings, snapshots: null).Resolve(DevbookReviewFolders.Key("defaults"), "backlog");

        Assert.False(location.Available);
        Assert.Contains("defaults", location.Message, StringComparison.Ordinal);
    }

    /// <summary>Local ADR 0102 §2 holds for a review folder as for a section: the
    /// snapshot on disk reads as it is, nothing is fetched, and the location says the
    /// repository is archived so no remark or state is written.</summary>
    [Fact]
    public async Task An_archived_repositorys_review_folder_reads_its_snapshot_and_fetches_nothing()
    {
        var settings = TwoRepositories();
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);
        Assert.IsType<Ok>(settings.SetRepositoryArchived("backlog", archived: true).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, "defaults/guides/setup.md");
        var source = Source(settings, cache);

        var content = await source.PrepareContentAsync(DevbookReviewFolders.Key("defaults"), "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(content.Available);
        Assert.True(content.RepositoryArchived);
        Assert.Empty(cache.Selections);
        Assert.Equal(0, cache.Fetches);
    }

    [Fact]
    public async Task Preparing_a_review_folders_content_fetches_that_folder()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, "defaults/guides/setup.md");

        await Source(settings, cache).PrepareContentAsync(DevbookReviewFolders.Key("defaults"), "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["defaults/", "!_archify"], cache.Selections.Last());
    }

    // A fake written before review folders.
    // Differs from StubFolderSource: implements only the port's required members, so the default ReviewFolders answers.
    private sealed class LegacyFolderSource : IDevbookFolderSource
    {
        public event Action? Changed { add { } remove { } }

        public void NotifyContentChanged()
        {
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => [];

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            DevbookFolderLocation.Unavailable(key, "none");
    }

    // --- Reading a branch -----------------------------------------------------

    [Fact]
    public void A_fetched_branch_resolves_read_only()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".domain/context-map.md")).Resolve(".domain", "backlog");

        Assert.True(location.Available);
        Assert.Equal(DevbookSourceKind.Branch, location.Source);
        Assert.False(location.CanEdit);
        Assert.Equal(Path.Combine(snapshot, ".domain"), location.FullPath);
    }

    /// <summary>The folder's existence is a fact about the commit, read off the
    /// index — not about the disk, where nothing is until a reader asks. This is
    /// what lets the menu list an area before one of its chapters is here.</summary>
    [Fact]
    public void A_folder_the_index_names_resolves_before_any_file_is_on_disk()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".arc42/01-intro.md")).Resolve(".arc42", "backlog");

        Assert.True(location.Available);
        Assert.False(Directory.Exists(Path.Combine(snapshot, ".arc42")));
    }

    /// <summary>Resolution never waits on the network — it runs on every panel
    /// load, and one that blocked on GitHub would put it in front of opening a
    /// tab. But a branch nobody has fetched is fetched, in the background, from
    /// the first resolve: the answer in the meantime is "fetching", as news
    /// rather than as an error, and the second resolve does not start a second
    /// download.</summary>
    [Fact]
    public async Task A_branch_nobody_has_fetched_is_fetched_in_the_background()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");
        var cache = new StubSnapshotCache(snapshot, fetched: false, ".domain/context-map.md") { FetchGate = new TaskCompletionSource() };
        var source = Source(settings, cache);

        var first = source.Resolve(".domain", "backlog");
        var second = source.Resolve(".domain", "backlog");

        Assert.False(first.Available);
        Assert.True(first.Pending);
        Assert.Equal(DevbookSourceKind.Branch, first.Source);
        Assert.Contains("Fetching the default branch of JSdotNet/Backlog", first.Message, StringComparison.Ordinal);
        Assert.True(second.Pending);

        // Let the download land, as the stub's fetch does by making the index
        // appear, and the folder is there without anybody pressing anything.
        await Settle(source, settings, cache);

        Assert.Equal(1, cache.Fetches);
        var landed = source.Resolve(".domain", "backlog");
        Assert.True(landed.Available);
        Assert.False(landed.Pending);
    }

    /// <summary>What the panels listen for. The pane's own update control
    /// announces a pull the same way, and a panel showing "fetching" has no
    /// other way to learn it can stop.</summary>
    [Fact]
    public async Task A_fetch_that_lands_announces_the_content_changed()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false) { FetchGate = new TaskCompletionSource() };
        var source = Source(settings, cache);
        var announced = 0;
        source.Changed += () => announced++;

        source.Resolve(".domain", "backlog");
        await Settle(source, settings, cache);

        Assert.Equal(1, announced);
    }

    /// <summary>A download that came back with nothing is the one case that is
    /// an error, and the words are the adapter's — a 404 for a private repository
    /// with no token, say — rather than a paraphrase. It is not retried on the
    /// next render: once per interval, or when the settings change.</summary>
    [Fact]
    public async Task A_failed_first_fetch_reports_the_reason_and_does_not_retry_per_resolve()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false) { Failure = "Not Found" };
        var source = Source(settings, cache);

        source.Resolve(".domain", "backlog");
        await Settle(source, settings, cache);

        var location = source.Resolve(".domain", "backlog");
        source.Resolve(".domain", "backlog");

        Assert.False(location.Available);
        Assert.False(location.Pending);
        Assert.Contains("Could not fetch the default branch of JSdotNet/Backlog", location.Message, StringComparison.Ordinal);
        Assert.Contains("Not Found", location.Message, StringComparison.Ordinal);
        Assert.Equal(1, cache.Fetches);
    }

    /// <summary>A settings change may be the fix for the failure being
    /// remembered — a token added — so it is forgotten, and the next resolve
    /// asks again.</summary>
    [Fact]
    public async Task Changing_the_repository_settings_retries_a_remembered_failure()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false) { Failure = "Not Found" };
        var source = Source(settings, cache);

        source.Resolve(".domain", "backlog");
        await Settle(source, settings, cache);
        Assert.Equal(1, cache.Fetches);

        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "main", useLocalFolder: false).Value);
        source.Resolve(".domain", "backlog");
        await Settle(source, settings, cache);

        Assert.Equal(2, cache.Fetches);
    }

    /// <summary>A snapshot on disk is served at once; the head check behind it is
    /// the auto-fetch's business and never stands between the reader and the
    /// folder.</summary>
    [Fact]
    public void A_fetched_branch_is_served_while_it_is_re_checked()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");
        var cache = new StubSnapshotCache(snapshot, fetched: true, ".domain/context-map.md") { FetchGate = new TaskCompletionSource() };

        var location = Source(settings, cache).Resolve(".domain", "backlog");

        Assert.True(location.Available);
        Assert.False(location.Pending);
    }

    /// <summary>"Which of these am I reading?" is a real question the moment the
    /// same repository can be read two ways.</summary>
    [Fact]
    public void The_scope_label_names_the_branch()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: false).Value);

        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".domain/context-map.md")).Resolve(".domain", "backlog");

        Assert.Equal("JSdotNet/Backlog (release/2.0)", location.ScopeLabel);
    }

    /// <summary>A remark is kept under the branch the chapter was read from: the
    /// name for a named branch's snapshot, null for the default branch's and for a
    /// clone — the default branch, as the annotation store reads null.</summary>
    [Fact]
    public void A_named_branchs_snapshot_carries_the_branch_its_remarks_are_kept_under()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: false).Value);

        var location = Source(settings, new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".domain/context-map.md"))
            .Resolve(".domain", "backlog");

        Assert.Equal("release/2.0", location.Branch);
    }

    /// <summary>The same key, asked without resolving a folder — what a closed-world
    /// caller (the <c>list_annotations</c> tool) keys a repository's remarks by. It
    /// reads the registry and nothing else, so no fetch is started.</summary>
    [Fact]
    public void The_remark_branch_is_read_from_the_registry_without_resolving_anything()
    {
        var settings = Settings();
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: false).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false, ".domain/context-map.md");
        var source = Source(settings, cache);

        var named = source.RemarkBranch("backlog");

        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: true).Value);

        Assert.Equal("release/2.0", named);
        Assert.Null(source.RemarkBranch("backlog"));
        Assert.Null(source.RemarkBranch("unknown"));
        Assert.Equal(0, cache.Fetches);
        Assert.Null(source.PendingFetch(settings.Current.Find("backlog")!));
    }

    [Fact]
    public void The_default_branchs_snapshot_and_a_clone_carry_no_branch()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".domain/context-map.md");

        var snapshot = Source(settings, cache).Resolve(".domain", "backlog");

        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "release/2.0", useLocalFolder: true).Value);
        var local = Source(settings, cache).Resolve(".domain", "backlog");

        Assert.Equal(DevbookSourceKind.Branch, snapshot.Source);
        Assert.Null(snapshot.Branch);
        Assert.Equal(DevbookSourceKind.LocalFolder, local.Source);
        Assert.Null(local.Branch);
    }

    /// <summary>The folder is not missing from somebody's disk, it is missing
    /// from the commit — so telling them to check their clone would send them
    /// looking somewhere that has nothing to do with it.</summary>
    [Fact]
    public void A_folder_the_branch_does_not_carry_says_the_branch_lacks_it()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".domain/context-map.md")).Resolve(".design", "backlog");

        Assert.False(location.Available);
        Assert.Contains("has no Design devbook folder", location.Message, StringComparison.Ordinal);
    }

    // --- Reading a clone ------------------------------------------------------

    /// <summary>The upgrade case, at the resolution end: a repository configured
    /// before branch loading existed keeps resolving to its clone, editable.</summary>
    [Fact]
    public void A_configured_clone_still_resolves_writable()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);

        var location = Source(settings, new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true))
            .Resolve(".domain", "backlog");

        Assert.True(location.Available);
        Assert.Equal(DevbookSourceKind.LocalFolder, location.Source);
        Assert.True(location.CanEdit);
        Assert.Equal(Path.Combine(clone, ".domain"), location.FullPath);
    }

    [Fact]
    public void Choosing_the_branch_over_a_clone_reads_the_snapshot()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.SetDevbookSource("backlog", "main", useLocalFolder: false).Value);

        var snapshot = Path.Combine(_root, "snapshot");

        var location = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".domain/context-map.md")).Resolve(".domain", "backlog");

        Assert.Equal(Path.Combine(snapshot, ".domain"), location.FullPath);
        Assert.False(location.CanEdit);
    }

    // --- Preparing a branch ---------------------------------------------------

    /// <summary>Listing is the index and the generated titles, and nothing
    /// else: a menu costs one listing, never a chapter. The listing joins the
    /// download the resolve inside it started, so one menu is one fetch.</summary>
    [Fact]
    public async Task Preparing_the_listing_of_an_unfetched_branch_fetches_the_index_once_and_no_chapter()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false, ".arc42/01-intro.md", ".arc42/_meta/index.json");

        var location = await Source(settings, cache).PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);

        Assert.True(location.Available);
        Assert.False(location.Pending);
        Assert.Equal(1, cache.Fetches);
        Assert.Equal([["**/_meta/index.json"]], cache.Selections);
    }

    /// <summary>An index on disk is served at once. The head re-check the
    /// auto-fetch starts behind it is its own business — the listing neither
    /// waits for it nor starts a second one.</summary>
    [Fact]
    public async Task Preparing_the_listing_of_a_fetched_branch_serves_the_index_while_the_head_is_rechecked()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md") { FetchGate = new TaskCompletionSource() };
        var source = Source(settings, cache);

        var location = await source.PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);
        await source.PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);

        Assert.True(location.Available);

        // Counted after the re-check has landed, not before: the listing returns
        // without waiting for it, and the re-check runs on the pool, so read
        // early the count is whatever the scheduler got round to — 0 on a busy
        // CI runner. Settle only releases the one fetch already in flight, so
        // "one, not two" is the same claim after it as before.
        await Settle(source, settings, cache);

        Assert.Equal(1, cache.Fetches);
    }

    /// <summary>The area, whole, and without the rendered diagram artifacts
    /// beside its chapters — they are the bulk of the folder and nothing reads
    /// them until a rendered diagram is shown.</summary>
    [Fact]
    public async Task Preparing_content_fetches_the_areas_folder_without_rendered_artifacts()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md");

        await Source(settings, cache).PrepareContentAsync(".arc42", "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([".arc42/", "!_archify"], cache.Selections.Last());
    }

    /// <summary>A caller naming what it needs names it relative to the folder;
    /// the source spells it against the repository.</summary>
    [Fact]
    public async Task Preparing_named_paths_spells_them_against_the_folder()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md");

        await Source(settings, cache).PrepareContentAsync(".arc42", "backlog", ["_c4/", "_meta/graph.json", "**/AGENTS.md", "!bin"], TestContext.Current.CancellationToken);

        Assert.Equal([".arc42/_c4/", ".arc42/_meta/graph.json", "**/AGENTS.md", "!bin"], cache.Selections.Last());
    }

    /// <summary>The instructions folder is the repository root, so a folder-
    /// relative path is already a repository-relative one.</summary>
    [Fact]
    public async Task Preparing_the_instructions_area_names_paths_from_the_root()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".github/copilot-instructions.md");

        await Source(settings, cache).PrepareContentAsync("instructions", "backlog", [".github/", "CLAUDE.md"], TestContext.Current.CancellationToken);

        Assert.Equal([".github/", "CLAUDE.md"], cache.Selections.Last());
    }

    [Fact]
    public async Task A_local_folder_prepares_without_touching_the_snapshots()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false);

        var location = await Source(settings, cache).PrepareContentAsync(".domain", "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(location.Available);
        Assert.Equal(0, cache.Fetches);
        Assert.Empty(cache.Selections);
    }

    /// <summary>GitHub's reason, not a paraphrase, and only when there is nothing
    /// here to read instead — and the listing does not ask again on its own,
    /// because the auto-fetch is rationing exactly that.</summary>
    [Fact]
    public async Task A_branch_that_cannot_be_fetched_reports_the_reason_without_asking_again()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: false) { Failure = "GitHub refused the listing." };
        var source = Source(settings, cache);

        var location = await source.PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);
        var again = await source.PrepareListingAsync(".arc42", "backlog", TestContext.Current.CancellationToken);

        Assert.False(location.Available);
        Assert.False(location.Pending);
        Assert.Contains("GitHub refused the listing.", location.Message, StringComparison.Ordinal);
        Assert.Equal(DevbookSourceKind.Branch, location.Source);
        Assert.False(again.Available);
        Assert.Equal(1, cache.Fetches);
    }

    [Fact]
    public async Task A_folder_with_nothing_fetched_is_unavailable_when_its_files_cannot_be_fetched()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md") { Failure = "Offline." };

        var location = await Source(settings, cache).PrepareContentAsync(".arc42", "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(location.Available);
        Assert.Equal("Offline.", location.Message);
    }

    /// <summary>What was fetched before stays readable when the network is not
    /// there — the property the whole snapshot design exists to keep.</summary>
    [Fact]
    public async Task A_folder_with_something_fetched_stays_available_when_more_cannot_be_fetched()
    {
        var settings = Settings();
        var cache = new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true, ".arc42/01-intro.md", ".arc42/02-goals.md")
        {
            Failure = "Offline.",
            FetchedPaths = { ".arc42/01-intro.md" }
        };

        var location = await Source(settings, cache).PrepareContentAsync(".arc42", "backlog", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(location.Available);
    }

    // --- Listing a branch -----------------------------------------------------

    /// <summary>The tree a branch hands back lists what the commit has, at the
    /// paths the files will be at, whether or not they are here yet.</summary>
    [Fact]
    public void The_file_tree_of_a_branch_lists_the_index()
    {
        var settings = Settings();
        var snapshot = Path.Combine(_root, "snapshot");
        var source = Source(settings, new StubSnapshotCache(snapshot, fetched: true, ".arc42/01-intro.md", ".arc42/adr/0001-x.md", ".arc42/_meta/index.json"));

        var location = source.Resolve(".arc42", "backlog");
        var tree = source.FileTree(location);

        Assert.IsType<DevbookSnapshotFileTree>(tree);
        Assert.Equal([Path.Combine(snapshot, ".arc42", "01-intro.md")], tree.EnumerateFiles(location.FullPath!, "*.md"));
        Assert.Equal([Path.Combine(snapshot, ".arc42", "_meta"), Path.Combine(snapshot, ".arc42", "adr")], tree.EnumerateDirectories(location.FullPath!).Order(StringComparer.Ordinal));
        Assert.True(tree.FileExists(Path.Combine(snapshot, ".arc42", "adr", "0001-x.md")));
        Assert.False(File.Exists(Path.Combine(snapshot, ".arc42", "01-intro.md")));
    }

    [Fact]
    public void The_file_tree_of_a_clone_is_the_disk()
    {
        var settings = Settings();
        var clone = Path.Combine(_root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, ".domain"));
        Assert.IsType<Ok>(settings.SetCloneDirectory("backlog", clone).Value);
        var source = Source(settings, new StubSnapshotCache(Path.Combine(_root, "snapshot"), fetched: true));

        var tree = source.FileTree(source.Resolve(".domain", "backlog"));

        Assert.Same(DevbookDiskFileTree.Instance, tree);
    }

    /// <summary>A composition that never built a snapshot cache answers exactly
    /// what it answered before branch loading existed.</summary>
    [Fact]
    public void With_no_snapshot_cache_a_repository_with_no_clone_asks_for_one()
    {
        var location = Source(Settings(), snapshots: null).Resolve(".domain", "backlog");

        Assert.False(location.Available);
        Assert.Contains("Add a local clone directory", location.Message, StringComparison.Ordinal);
    }

    /// <summary>The storage folder is never read as a devbook, however it
    /// happens to be laid out: an unscoped ask is told to pick a repository.</summary>
    [Fact]
    public void The_storage_folder_is_not_a_scope()
    {
        var workspace = Workspace();
        Directory.CreateDirectory(Path.Combine(workspace.RootDirectory, ".domain"));

        var source = new DevbookFolderSource(Settings(), workspace);
        var location = source.Resolve(".domain");

        Assert.False(location.Available);
        Assert.Equal(DevbookFolderSource.NoRepositoryScoped, location.Message);
        Assert.Empty(source.Folders(null));
    }

    public void Dispose()
    {
        _temp.Dispose();

        GC.SuppressFinalize(this);
    }

    /// <summary>Counts fetches, because "resolution starts one download and only
    /// one" is one of the things under test, and records every selection asked
    /// of it, because what a reader asks for is the other. A fetch makes the
    /// index appear — the <paramref name="files"/> it lists — unless it was told
    /// to fail; <see cref="FetchGate"/> holds it open so a test can look at the
    /// world mid-download.</summary>
    private sealed class StubSnapshotCache(string path, bool fetched, params string[] files) : IDevbookSnapshotCache
    {
        private readonly object _gate = new();
        private bool _fetched = fetched;
        private readonly bool _fetchedAtStart = fetched;

        public int Fetches { get; private set; }

        public List<string[]> Selections { get; } = [];

        /// <summary>The ref every fetch and ensure asked for, in order.</summary>
        public List<string?> Refs { get; } = [];

        public TaskCompletionSource? FetchGate { get; init; }

        /// <summary>When set, every fetch and ensure fails with this reason.</summary>
        public string? Failure { get; init; }

        public HashSet<string> FetchedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>When set, a fetch puts only its own ref on disk, so a test that
        /// reads several refs sees each one's first fetch as the one that lands it.</summary>
        public bool PerRef { get; init; }

        private readonly HashSet<string> _fetchedRefs = new(StringComparer.Ordinal);

        public string SnapshotPath(GitHubRepositoryRef repository, string? branch) => path;

        public DevbookSnapshot? TryRead(GitHubRepositoryRef repository, string? branch)
        {
            lock (_gate)
            {
                var onDisk = PerRef ? _fetchedAtStart || _fetchedRefs.Contains(branch ?? string.Empty) : _fetched;
                return onDisk ? new DevbookSnapshot(branch ?? "main", "sha-1", DateTimeOffset.UtcNow) : null;
            }
        }

        public DevbookSnapshotIndex? TryReadIndex(GitHubRepositoryRef repository, string? branch)
        {
            if (TryRead(repository, branch) is not { } snapshot) return null;

            var entries = new List<DevbookSnapshotEntry>();
            var directories = new HashSet<string>(StringComparer.Ordinal);

            foreach (var file in files)
            {
                var parts = file.Split('/');
                for (var depth = 1; depth < parts.Length; depth++)
                {
                    var directory = string.Join('/', parts[..depth]);
                    if (directories.Add(directory)) entries.Add(new DevbookSnapshotEntry(directory, "tree", true));
                }

                entries.Add(new DevbookSnapshotEntry(file, "blob", false));
            }

            return new DevbookSnapshotIndex(snapshot, entries, FetchedPaths, false);
        }

        public async Task<DevbookSnapshotResult> FetchAsync(
            GitHubRepositoryRef repository,
            string? branch,
            CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                Fetches++;
                Refs.Add(branch);
            }

            if (FetchGate is not null) await FetchGate.Task;

            if (Failure is not null) return DevbookSnapshotResult.Failed(TryRead(repository, branch), Failure);

            lock (_gate)
            {
                _fetched = true;
                _fetchedRefs.Add(branch ?? string.Empty);
            }

            return new DevbookSnapshotResult(TryRead(repository, branch), true, false, null);
        }

        public Task<DevbookSnapshotResult> CheckAsync(
            GitHubRepositoryRef repository,
            string? branch,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new DevbookSnapshotResult(TryRead(repository, branch), false, false, null));

        public Task<DevbookSnapshotResult> EnsureAsync(
            GitHubRepositoryRef repository,
            string? branch,
            IReadOnlyCollection<string> selection,
            CancellationToken cancellationToken = default)
        {
            Selections.Add([.. selection]);
            lock (_gate) Refs.Add(branch);

            return Task.FromResult(Failure is not null
                ? DevbookSnapshotResult.Failed(TryRead(repository, branch), Failure)
                : new DevbookSnapshotResult(TryRead(repository, branch), false, false, null));
        }
    }
}
