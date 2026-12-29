using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Devbook.Storage;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Feedback;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The refresh button beside the source field, over the real snapshot cache, folder
/// source and database refresher: only GitHub is a stub.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookPaneRefreshTests
{
    private const string Kept = "Introduction and goals";
    private const string OldName = "Old record";
    private const string Renamed = "Renamed record";
    private const string Added = "Added building block";

    /// <summary>Scenario: Chapters renamed and added on the branch. The snapshot already holds the renamed and new files while the database
    /// still lists the old ones, which is what the Architecture tab reads by.</summary>
    [Fact]
    public async Task Refreshing_lists_the_renamed_and_new_chapters_a_stale_index_hid()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.FetchSecondCommitWithoutIndexingAsync();

        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        pane.WaitForAssertion(() => Assert.Contains(Kept, Navigation(pane), StringComparison.Ordinal));
        Assert.DoesNotContain(Renamed, Navigation(pane), StringComparison.Ordinal);
        Assert.DoesNotContain(Added, Navigation(pane), StringComparison.Ordinal);

        await PressAsync(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Contains(Kept, Navigation(pane), StringComparison.Ordinal);
            Assert.Contains(Renamed, Navigation(pane), StringComparison.Ordinal);
            Assert.Contains(Added, Navigation(pane), StringComparison.Ordinal);
            Assert.DoesNotContain(OldName, Navigation(pane), StringComparison.Ordinal);
            Assert.Equal("Up to date with main.", pane.Find("[data-testid='devbook-refresh-status']").TextContent.Trim());
        });
    }

    /// <summary>A push since the pane opened: the press fetches it, past the cadence the
    /// snapshot is otherwise re-checked on.</summary>
    [Theory]
    [InlineData("Architecture", "arc42", "ADR 0001: Renamed record")]
    [InlineData("Domain", "domain", "Domain, second")]
    [InlineData("Technology", "tech", "Technology, second")]
    [InlineData("Design", "design", "Design, second")]
    [InlineData("AI", "ai", "AI, second")]
    public async Task Refreshing_from_any_tab_fetches_the_branch_and_rebuilds_its_index(string tab, string folder, string title)
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, tab);
        await harness.SettleAsync();
        harness.PushSecondCommit();

        await PressAsync(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(harness.Toasts.Visible.Select(toast => toast.Message));
            Assert.Equal("Updated to the latest main.", pane.Find("[data-testid='devbook-refresh-status']").TextContent.Trim());
        });
        Assert.Equal(
            [".devbook/arc42/01-introduction.md", ".devbook/arc42/adr/0001-renamed.md", ".devbook/arc42/building-blocks/added.md"],
            harness.IndexedArc42Files());
        Assert.Contains(title, harness.IndexedTitles(folder), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_open_chapter_stays_open_when_it_still_exists()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Design");
        pane.WaitForAssertion(() => Assert.Contains(pane.FindAll(".devbook-menu__item"), item => item.TextContent.Contains("Kept", StringComparison.Ordinal)));
        await pane.InvokeAsync(() => pane.FindAll(".devbook-menu__item").Single(item => item.TextContent.Contains("Kept", StringComparison.Ordinal)).Click());
        pane.WaitForAssertion(() => Assert.Contains("The chapter being read.", pane.Markup, StringComparison.Ordinal));
        await harness.SettleAsync();
        harness.PushSecondCommit();

        await PressAsync(pane);

        pane.WaitForAssertion(() => Assert.Equal("Updated to the latest main.", pane.Find("[data-testid='devbook-refresh-status']").TextContent.Trim()));
        pane.WaitForAssertion(() => Assert.Contains("The chapter being read.", pane.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_open_technology_chapter_stays_open_when_it_still_exists()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Technology");
        pane.WaitForElement("[data-testid='technology-inspector-open-chapter']");
        await pane.InvokeAsync(() => pane.Find("[data-testid='technology-inspector-open-chapter']").Click());
        pane.WaitForAssertion(() => Assert.Contains("The runtime, first.", TechnologyChapter(pane), StringComparison.Ordinal));
        await harness.SettleAsync();
        harness.PushSecondCommit();

        await PressAsync(pane);

        pane.WaitForAssertion(() => Assert.Equal("Updated to the latest main.", pane.Find("[data-testid='devbook-refresh-status']").TextContent.Trim()));
        pane.WaitForAssertion(() => Assert.Contains("The runtime, second.", TechnologyChapter(pane), StringComparison.Ordinal));
    }

    /// <summary>Scenario: Refreshing offline.</summary>
    [Fact]
    public async Task A_refused_fetch_is_reported_and_keeps_what_is_on_screen()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        pane.WaitForAssertion(() => Assert.Contains(OldName, Navigation(pane), StringComparison.Ordinal));
        await harness.SettleAsync();
        var offline = new TaskCompletionSource();
        offline.SetException(new GitHubException("GitHub could not be reached."));
        harness.Branches.Gates[string.Empty] = offline;

        await PressAsync(pane);

        pane.WaitForAssertion(() =>
        {
            var toast = Assert.Single(harness.Toasts.Visible);
            Assert.Equal(ToastSeverity.Error, toast.Severity);
            Assert.Contains("GitHub could not be reached.", toast.Message, StringComparison.Ordinal);
            Assert.Null(Button(pane).GetAttribute("aria-busy"));
        });
        Assert.Contains(OldName, Navigation(pane), StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='devbook-refresh-status']"));
    }

    /// <summary>The window can close while the fetch is out. Its refusal is still published, and
    /// nothing fails.</summary>
    [Fact]
    public async Task A_fetch_refused_after_the_window_closed_is_still_reported()
    {
        await using var harness = await Harness.CreateAsync();
        var window = new ClosingWindow();
        harness.ShowIn(window);
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        await harness.SettleAsync();
        var resolves = harness.Branches.Resolves;
        var gate = new TaskCompletionSource();
        harness.Branches.Gates[string.Empty] = gate;
        await PressAsync(pane);
        pane.WaitForAssertion(() => Assert.Equal(resolves + 1, harness.Branches.Resolves));

        window.Close();
        gate.SetException(new GitHubException("GitHub could not be reached."));
        pane.WaitForAssertion(() => Assert.Null(Button(pane).GetAttribute("aria-busy")));

        await harness.AssertNoRedrawFailedAsync();
        Assert.Contains("GitHub could not be reached.", Assert.Single(harness.Toasts.Visible).Message, StringComparison.Ordinal);
    }

    /// <summary>The new commit is in and one of its files is refused: the panels read the
    /// new listing rather than chapters whose files are gone.</summary>
    [Fact]
    public async Task A_file_refused_after_the_fetch_is_reported_and_the_new_listing_is_read()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        await harness.SettleAsync();
        harness.PushSecondCommit();
        harness.Trees.Blobs.Remove(harness.Trees.Trees["second"][".devbook/arc42/building-blocks/added.md"]);
        var announced = harness.CountAnnouncements();

        await PressAsync(pane);

        pane.WaitForAssertion(() => Assert.Equal(ToastSeverity.Error, Assert.Single(harness.Toasts.Visible).Severity));
        Assert.True(announced() > 0);
    }

    [Fact]
    public async Task A_build_that_fails_is_reported_and_the_files_are_still_read_again()
    {
        await using var harness = await Harness.CreateAsync(refusedBuild: "The disk is full.");
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        await harness.SettleAsync();
        var announced = harness.CountAnnouncements();

        await PressAsync(pane);

        pane.WaitForAssertion(() => Assert.Contains("The disk is full.", Assert.Single(harness.Toasts.Visible).Message, StringComparison.Ordinal));
        Assert.Equal(1, announced());
    }

    /// <summary>The source also moves in Settings, which this pane only hears of.</summary>
    [Fact]
    public async Task What_a_refresh_said_goes_when_the_source_moves_elsewhere()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        await harness.SettleAsync();
        await PressAsync(pane);
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='devbook-refresh-status']")));

        harness.MoveSourceTo("release");

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='devbook-refresh-status']")));
    }

    [Fact]
    public async Task A_press_while_a_refresh_runs_starts_no_second_one()
    {
        await using var harness = await Harness.CreateAsync();
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        await harness.SettleAsync();
        var resolves = harness.Branches.Resolves;
        var gate = new TaskCompletionSource();
        harness.Branches.Gates[string.Empty] = gate;

        await PressAsync(pane);
        pane.WaitForAssertion(() => Assert.Equal("true", Button(pane).GetAttribute("aria-busy")));
        pane.WaitForAssertion(() => Assert.Equal(resolves + 1, harness.Branches.Resolves));
        await PressAsync(pane);

        gate.SetResult();
        pane.WaitForAssertion(() => Assert.Null(Button(pane).GetAttribute("aria-busy")));
        Assert.Equal(resolves + 1, harness.Branches.Resolves);
    }

    [Fact]
    public async Task The_button_is_named_and_titled()
    {
        await using var harness = await Harness.CreateAsync();

        var button = Button(harness.Render());

        Assert.Equal($"Refresh the devbook of {harness.Alias}", button.GetAttribute("aria-label"));
        Assert.Equal("Refresh: fetch this branch again and rebuild its index", button.GetAttribute("title"));
    }

    /// <summary>Scenario: Refreshing a clone. A clone has nothing to fetch: its files as they stand are indexed and
    /// read again, and GitHub is asked for no commit.</summary>
    [Fact]
    public async Task Refreshing_a_clone_indexes_it_again_and_fetches_nothing()
    {
        await using var harness = await Harness.CreateAsync(clone: true);
        var pane = harness.Render();
        await OpenAsync(pane, "Architecture");
        pane.WaitForAssertion(() => Assert.Contains(OldName, Navigation(pane), StringComparison.Ordinal));
        harness.RenameInClone();

        await PressAsync(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Contains(Renamed, Navigation(pane), StringComparison.Ordinal);
            Assert.DoesNotContain(OldName, Navigation(pane), StringComparison.Ordinal);
            Assert.Equal("Read again from disk.", pane.Find("[data-testid='devbook-refresh-status']").TextContent.Trim());
        });
        Assert.Empty(harness.Trees.TreesListed);
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<DevbookPane> pane) => pane.Find("[data-testid='devbook-refresh']");

    private static Task PressAsync(IRenderedComponent<DevbookPane> pane) =>
        pane.InvokeAsync(() => Button(pane).Click());

    private static Task OpenAsync(IRenderedComponent<DevbookPane> pane, string tab) =>
        pane.InvokeAsync(() => pane.FindAll("[role='tab']").Single(candidate => candidate.TextContent.Trim() == tab).Click());

    private static string TechnologyChapter(IRenderedComponent<DevbookPane> pane) =>
        pane.Find("[data-testid='tech-chapter-file'] .file-view__body").TextContent;

    private static string Navigation(IRenderedComponent<DevbookPane> pane) =>
        string.Join(" | ", pane.FindAll("[data-testid='arc42-surface-nav']").Select(nav => nav.TextContent));

    private sealed class RefusingRefresher(string why) : IDevbookDatabaseRefresher
    {
        public event Action<string>? Rebuilt { add { } remove { } }

        public IDisposable Watch(string root, DevbookCorpusProfile profile) => throw new NotSupportedException();

        public Task<bool> RefreshAsync(string repositoryRoot, CancellationToken cancellationToken = default) =>
            Task.FromException<bool>(new IOException(why));
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly TemporaryDirectory _temp = new("backlog-devbook-pane-refresh-tests");
        private readonly BunitContext _context = new();
        private GitHubRepositoryRef _repository = null!;
        private DevbookSnapshotCache _snapshots = null!;
        private DevbookFolderSource _folders = null!;
        private DevbookDatabaseRefresher _databases = null!;
        private GitHubSettingsStore _settings = null!;

        public StubTreeClient Trees { get; } = new();

        public StubBranchCatalog Branches { get; } = new();

        public ToastChannel Toasts { get; } = new();

        public string Alias => _repository.Alias;

        private string Root => _repository.CloneDirectory ?? _snapshots.SnapshotPath(_repository, null);

        /// <summary>The first commit fetched whole and indexed, as a repository read
        /// before is.</summary>
        public static async Task<Harness> CreateAsync(bool clone = false, string? refusedBuild = null)
        {
            var harness = new Harness();
            harness.Commit("first", new()
            {
                [".devbook/arc42/01-introduction.md"] = $"# {Kept}\n",
                [".devbook/arc42/adr/0001-old.md"] = $"# ADR 0001: {OldName}\n",
                [".devbook/domain/shop/context.md"] = "# Domain, first\n",
                [".devbook/tech/technology-graph.md"] = "# Technology graph\n",
                [".devbook/tech/runtime.md"] = "# Technology, first\n\n```meta\ntype: layer\n```\n\n## .NET\n\n```meta\ntype: runtime\n```\n\nThe runtime, first.\n",
                [".devbook/design/kept.md"] = "# Kept\n\nThe chapter being read.\n",
                [".devbook/design/another.md"] = "# Design, first\n",
                [".devbook/ai/adoption-map.md"] = "# AI, first\n"
            });
            harness.Commit("second", new()
            {
                [".devbook/arc42/01-introduction.md"] = $"# {Kept}\n",
                [".devbook/arc42/adr/0001-renamed.md"] = $"# ADR 0001: {Renamed}\n",
                [".devbook/arc42/building-blocks/added.md"] = $"# {Added}\n",
                [".devbook/domain/shop/context.md"] = "# Domain, second\n",
                [".devbook/tech/technology-graph.md"] = "# Technology graph\n",
                [".devbook/tech/runtime.md"] = "# Technology, second\n\n```meta\ntype: layer\n```\n\n## .NET\n\n```meta\ntype: runtime\n```\n\nThe runtime, second.\n",
                [".devbook/design/kept.md"] = "# Kept\n\nThe chapter being read.\n",
                [".devbook/design/another.md"] = "# Design, second\n",
                [".devbook/ai/adoption-map.md"] = "# AI, second\n"
            });
            harness.Branches.Heads[string.Empty] = new GitHubBranchHead("main", "first");

            await harness.ComposeAsync(clone, refusedBuild);
            return harness;
        }

        public IRenderedComponent<DevbookPane> Render() =>
            _context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, Alias));

        /// <summary>Has the toasts go with <paramref name="window"/>. Called before
        /// <see cref="Render"/>.</summary>
        public void ShowIn(ClosingWindow window) => window.Add<IToastChannel>(_context.Services, Toasts);

        public Task AssertNoRedrawFailedAsync() => ClosingWindow.AssertNoRedrawFailedAsync(_context);

        public void PushSecondCommit() => Branches.Heads[string.Empty] = new GitHubBranchHead("main", "second");

        public async Task FetchSecondCommitWithoutIndexingAsync()
        {
            PushSecondCommit();
            await _snapshots.FetchAsync(_repository, null, TestContext.Current.CancellationToken);
            await _snapshots.EnsureAsync(_repository, null, ["/"], TestContext.Current.CancellationToken);
        }

        /// <summary>Waits for the fetch opening the pane starts by itself, so what a test
        /// counts or moves next is the press's alone.</summary>
        public Task SettleAsync() => _folders.PendingFetch(_repository) ?? Task.CompletedTask;

        /// <summary>How often the folder source has announced new content since this call.</summary>
        public Func<int> CountAnnouncements()
        {
            var count = 0;
            _folders.Changed += () => Interlocked.Increment(ref count);
            return () => Volatile.Read(ref count);
        }

        public void MoveSourceTo(string branch) =>
            Assert.IsType<Ok>(_settings.SetRepositories([_repository with { DevbookBranch = branch }]).Value);

        public void RenameInClone()
        {
            File.Delete(Path.Combine(Root, ".devbook", "arc42", "adr", "0001-old.md"));
            File.WriteAllText(Path.Combine(Root, ".devbook", "arc42", "adr", "0001-renamed.md"), $"# ADR 0001: {Renamed}\n");
        }

        public IReadOnlyList<string> IndexedArc42Files() =>
            [.. Indexed("arc42").Files.Select(file => file.Path).Order(StringComparer.Ordinal)];

        public IReadOnlyList<string> IndexedTitles(string folder) => [.. Indexed(folder).Files.Select(file => file.Title)];

        private DevbookIndexDocument Indexed(string folder) =>
            DevbookIndexDocument.TryRead(Path.Combine(Root, ".devbook", folder)) ?? throw new InvalidOperationException($"{folder} has no index.");

        private void Commit(string sha, Dictionary<string, string> files)
        {
            Trees.Trees[sha] = files.ToDictionary(file => file.Key, file => $"{file.Key}@{file.Value.GetHashCode(StringComparison.Ordinal)}");
            foreach (var (path, text) in files) Trees.Blobs[Trees.Trees[sha][path]] = text;
        }

        private async Task ComposeAsync(bool clone, string? refusedBuild)
        {
            var store = new WorkspaceSettingsStore(_temp.Combine("store"));
            var settings = new GitHubSettingsStore(_temp.Combine("github", "github.json"));
            var features = new AppFeatureSettingsStore(AppFeatures.All, _temp.Combine("features", "features.json"));
            var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
            Assert.Empty(errors);
            _repository = Assert.Single(repositories) with
            {
                CloneDirectory = clone ? _temp.Combine("clone") : null,
                DevbookFolders = DevbookFolderSetting.Defaults()
            };
            Assert.IsType<Ok>(settings.SetRepositories([_repository]).Value);

            _settings = settings;
            _snapshots = new DevbookSnapshotCache(() => _temp.Combine("snapshots"), Trees, Branches);
            _folders = new DevbookFolderSource(settings, store, _snapshots);
            _databases = new DevbookDatabaseRefresher(() => TestDevbookStorage.CacheDirectory, watchFolder: (_, _) => null);

            if (clone)
            {
                foreach (var (path, blob) in Trees.Trees["first"])
                {
                    var file = Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, Trees.Blobs[blob]);
                }
            }
            else
            {
                await _snapshots.EnsureAsync(_repository, null, ["/"], TestContext.Current.CancellationToken);
            }

            Assert.True(await _databases.RefreshAsync(Root, TestContext.Current.CancellationToken));

            var services = _context.Services;
            _context.JSInterop.Mode = JSRuntimeMode.Loose;
            services.AddSingleton(store);
            services.AddSingleton(settings);
            services.AddSingleton<IAppFeatureSettings>(features);
            services.AddSingleton<IDevbookSnapshotCache>(_snapshots);
            services.AddSingleton<IDevbookFolderSource>(_folders);
            services.AddSingleton<IDevbookDatabaseRefresher>(refusedBuild is null ? _databases : new RefusingRefresher(refusedBuild));
            services.AddSingleton<IToastChannel>(Toasts);
            services.AddSingleton<ILocalGitRepositoryService>(new ScriptedGitRepositoryService());
            services.AddSingleton<IGitHubBranchCatalog>(Branches);
            services.AddSingleton<InstructionSourceDiscovery>();
            services.AddSingleton<Arc42DevbookStore>();
            services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
            services.AddSingleton<TechnologyDevbookService>();
            services.AddSingleton<DesignDevbookProvider>();
            services.AddSingleton<AiDevbookProvider>();
            services.AddSingleton<TechnologyDocumentProvider>();
            services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
            services.AddSingleton<DevbookMenu>();
            services.AddSingleton<DevbookScope>();
            services.AddSingleton<DevbookUpdateService>();
            services.AddSingleton<DevbookSourceSelection>();
            services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
            services.AddSingleton<DevbookFolderOpenService>();
            services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
            services.AddSingleton<DevbookChapterWriter>();
            services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        }

        public async ValueTask DisposeAsync()
        {
            await _context.DisposeAsync();
            _databases.Dispose();
            _temp.Dispose();
        }
    }
}
