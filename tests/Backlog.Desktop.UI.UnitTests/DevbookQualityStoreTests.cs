using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Devbook.Quality;
using Backlog.Modules.Devbook.UI;
using Backlog.SharedKernel.Devbook;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Quality tab's reading is kept per repository: a return to the tab reads no claim
/// again, and a chapter or a trace that moved is read anew. Counted at the store's seam,
/// over a clone on disk and an evidence folder.
/// </summary>
/// <remarks>Rule: .devbook/architecture/10-quality-requirements.md#the-quality-tab-reopens-without-reading-its-claims</remarks>
public sealed class DevbookQualityStoreTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task A_second_open_reads_no_claim_again()
    {
        var harness = Harness();

        var first = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);
        var second = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal(1, harness.Reads);
        Assert.Same(first.Reading, second.Reading);
        Assert.Equal(["Guest pays"], Titles(second.Reading, "Inbox"));
        Assert.Equal(["Search answers locally"], Titles(second.Reading, DevbookQuality.ArchitectureKey));
    }

    [Fact]
    public async Task A_chapter_that_moved_is_read_again()
    {
        var harness = Harness();
        await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        var requirements = Path.Combine(harness.Repo, ".domain", "inbox", "requirements.md");
        File.AppendAllText(requirements, Requirement("Refund returns the money"));
        File.SetLastWriteTimeUtc(requirements, DateTime.UtcNow.AddMinutes(1));
        var after = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal(2, harness.Reads);
        Assert.Equal(["Guest pays", "Refund returns the money"], Titles(after.Reading, "Inbox"));
    }

    [Fact]
    public async Task A_trace_of_another_commit_is_read_again_and_the_same_trace_is_not()
    {
        var harness = Harness();
        await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        // Past the trace's lifetime the same table is read again: same commit, no new reading.
        harness.Time.Advance(DevbookTraceStore.Lifetime + TimeSpan.FromSeconds(1));
        await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);
        Assert.Equal(1, harness.Reads);

        File.WriteAllText(Path.Combine(harness.Evidence, "e6eae8b", "trace.json"), Trace("b0b0b0b0b0"));
        harness.Time.Advance(DevbookTraceStore.Lifetime + TimeSpan.FromSeconds(1));
        var after = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.Equal(2, harness.Reads);
        Assert.Equal("b0b0b0b0b0", after.Reading.Trace?.Commit);
    }

    [Fact]
    public async Task The_folders_moving_forgets_every_reading()
    {
        var harness = Harness();
        await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);
        var told = 0;
        harness.Store.Changed += () => told++;

        harness.Source.NotifyContentChanged();
        await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.True(told > 0);
        Assert.Equal(2, harness.Reads);
    }

    [Theory]
    [InlineData("evidence/release", "No trace on evidence/release · ran, passed and proven show once a run publishes one")]
    [InlineData("", "The evidence source is turned off · ran, passed and proven stay hidden")]
    public async Task Without_a_trace_the_source_line_follows_the_repository_s_evidence_setting(string evidenceRef, string says)
    {
        var harness = Harness(traced: false);
        var before = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);
        Assert.StartsWith("No trace on evidence/main", before.Reading.SourceLine, StringComparison.Ordinal);

        harness.Settings.SetEvidenceSource("backlog", evidenceRef, null);
        var after = await harness.Store.LoadAsync("backlog", TestContext.Current.CancellationToken);

        Assert.StartsWith(says, after.Reading.SourceLine, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private static IEnumerable<string> Titles(DevbookQualityReading reading, string boundary) =>
        reading.Boundaries.Single(candidate => candidate.Key == boundary).Claims.Select(claim => claim.Title);

    private QualityHarness Harness(bool traced = true)
    {
        var repo = TempDir();
        WriteChapters(repo);
        var evidence = TempDir();
        Directory.CreateDirectory(Path.Combine(evidence, "e6eae8b"));
        File.WriteAllText(Path.Combine(evidence, "e6eae8b", "trace.json"), Trace("e6eae8b6b0"));

        var settings = new GitHubSettingsStore(Path.Combine(TempDir(), "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        settings.SetRepositories(repositories);
        settings.SetCloneDirectory("backlog", repo);

        var source = new EvidenceOverClone(new DevbookFolderSource(settings), new DevbookEvidence("backlog", DevbookEvidence.DefaultRef, "e1", evidence, traced ? ["e6eae8b/trace.json"] : []));
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var harness = new QualityHarness(repo, evidence, source, time, settings);
        harness.Store = new DevbookQualityStore(
            new DomainDevbookStore(source),
            new DevbookTraceStore(source, time),
            new DevbookScenarioStore(source),
            source,
            (view, trace, catalog, folders) =>
            {
                Interlocked.Increment(ref harness.ReadCount);
                return DevbookQualityReading.Read(view, trace, catalog, folders);
            });
        return harness;
    }

    private static void WriteChapters(string repo)
    {
        var inbox = Path.Combine(repo, ".domain", "inbox");
        Directory.CreateDirectory(inbox);
        File.WriteAllText(Path.Combine(inbox, "context.md"), "# Inbox\n\n```meta\ntype: context\n```\n\nTriage.\n");
        File.WriteAllText(Path.Combine(inbox, "requirements.md"), "# Requirements\n\n```meta\ntype: requirements\n```\n" + Requirement("Guest pays"));

        var arc42 = Path.Combine(repo, ".arc42");
        Directory.CreateDirectory(arc42);
        File.WriteAllText(Path.Combine(arc42, DevbookQualityReading.QualityChapter), """
            # 10. Quality Requirements

            ## Search answers locally

            ```meta
            tests: [count:dotnet:Search.Tests.SearchTests.Search_makes_no_cloud_call]
            ```

            Search returns with no cloud round-trip.
            """);
    }

    private static string Requirement(string title) => $"""


        ### Requirement: {title}

        ```meta
        type: requirement
        ```

        The system SHALL do it.

        """;

    private static string Trace(string commit) => $$"""
        { "version": 1, "branch": "main", "commit": "{{commit}}", "ranAt": "2026-12-21T10:00:00Z", "depth": "full", "testingLevel": 1, "rows": [] }
        """;

    private string TempDir()
    {
        var temp = new TemporaryDirectory("devbook-quality-store-tests");
        _temps.Add(temp);
        return temp.Path;
    }

    private sealed class QualityHarness(string repo, string evidence, EvidenceOverClone source, FakeTimeProvider time, GitHubSettingsStore settings)
    {
        public int ReadCount;

        public string Repo { get; } = repo;

        public GitHubSettingsStore Settings { get; } = settings;

        public string Evidence { get; } = evidence;

        public EvidenceOverClone Source { get; } = source;

        public FakeTimeProvider Time { get; } = time;

        public DevbookQualityStore Store { get; set; } = default!;

        public int Reads => Volatile.Read(ref ReadCount);
    }

    // Differs from StubFolderSource: a real clone's folders with an evidence folder beside them.
    private sealed class EvidenceOverClone(IDevbookFolderSource inner, DevbookEvidence evidence) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default) =>
            inner.PrepareListingAsync(key, repositoryAlias, cancellationToken);

        public Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default) =>
            inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);

        public string? EvidenceRef(string? repositoryAlias) => inner.EvidenceRef(repositoryAlias);

        public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult<DevbookEvidence?>(evidence);

        public void NotifyContentChanged() => inner.NotifyContentChanged();
    }
}
