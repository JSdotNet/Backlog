using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The app keeping a repository's database current by itself, and the
/// degrade ladder holding while it does (local ADR 0089 §8).
///
/// <para>Each test owns its refresher and its storage folder rather than the
/// process-wide one, so nothing here builds into another test's database.</para>
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public class DevbookDatabaseRefresherTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-refresher");
    private readonly string _root;
    private readonly string _cache;
    private readonly DevbookDatabaseRefresher _refresher;

    public DevbookDatabaseRefresherTests()
    {
        _root = _temp.Combine("repo");
        _cache = _temp.Combine("devbook-cache");
        Write(".devbook/domain/inbox/domain.md", "# Inbox\n\n```meta\nstatus: draft\n```\n\n## Inbox Item\n\n```meta\nrelated: [.devbook/domain/inbox/domain.md]\n```\n\nThe item a capture becomes.\n");
        Write(".devbook/arc42/01-introduction.md", "# 01. Introduction\n\nWhy the system exists.\n");
        _refresher = new DevbookDatabaseRefresher(() => _cache, quietInterval: TimeSpan.FromMinutes(5));
    }

    private string Target => DevbookDatabaseLocation.PathFor(Path.Combine(_cache, DevbookDatabaseLocation.DatabasesFolderName), _root)!;

    [Fact]
    public async Task An_absent_database_is_built_outside_the_repository()
    {
        Assert.False(File.Exists(Target));

        Assert.True(await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));

        Assert.True(File.Exists(Target));
        Assert.StartsWith(_cache, Target, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, "_meta")), "nothing is written into the repository");
        Assert.False(Directory.Exists(Path.Combine(_root, ".devbook", "_meta")), "nothing is written into .devbook/");
        Assert.False(File.Exists(Target + "-wal"));

        using var database = DevbookDatabase.TryOpen(Target);
        Assert.NotNull(database);
        Assert.Equal(DevbookDatabaseBuilder.GeneratedBy, database.Meta[DevbookDatabaseSchema.GeneratedByKey]);
        Assert.Contains(database.Chapters(".devbook/domain/inbox/domain.md"), chapter => chapter.Slug == "inbox-item");
    }

    /// <summary>The generated-at stamp comes from the refresher's clock, not a
    /// direct clock read (app-defaults ADR 0007).</summary>
    [Fact]
    public async Task The_build_is_stamped_with_the_refreshers_clock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 14, 9, 26, 53, 589, TimeSpan.Zero));
        var refresher = new DevbookDatabaseRefresher(() => _cache, quietInterval: TimeSpan.FromMinutes(5), time: clock);

        Assert.True(await refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));

        using var database = DevbookDatabase.TryOpen(Target);
        Assert.NotNull(database);
        Assert.Equal("2026-03-14T09:26:53.589Z", database.Meta[DevbookDatabaseSchema.GeneratedAtKey]);
    }

    [Fact]
    public async Task An_unchanged_repository_is_not_rebuilt()
    {
        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        Assert.False(await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("add")]
    [InlineData("delete")]
    public async Task A_changed_input_is_a_rebuild(string change)
    {
        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        switch (change)
        {
            case "edit":
                File.AppendAllText(Absolute(".devbook/arc42/01-introduction.md"), "\nOne more line.\n");
                break;
            case "add":
                Write(".devbook/architecture/02-constraints.md", "# 02. Constraints\n");
                break;
            case "delete":
                File.Delete(Absolute(".devbook/arc42/01-introduction.md"));
                break;
        }

        Assert.False(DevbookDatabaseBuilder.IsCurrent(_root, Target));
        Assert.True(await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));
        Assert.True(DevbookDatabaseBuilder.IsCurrent(_root, Target));
    }

    /// <summary>The reading order is derived, not authored (local ADR 0089 §2), so a
    /// <c>_reading-order.json</c> is no input: writing one leaves the database
    /// current and rebuilds nothing.</summary>
    [Fact]
    public async Task A_stray_reading_order_file_is_not_an_input()
    {
        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        Write(".devbook/_reading-order.json", "{ \"version\": 1, \"directories\": {} }");
        Write(".devbook/arc42/_reading-order.json", "{ \"version\": 1, \"directories\": {} }");

        Assert.True(DevbookDatabaseBuilder.IsCurrent(_root, Target));
        Assert.False(await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));
    }

    /// <summary>Rung three of the ladder, from the writing side: a database in a
    /// schema version this app does not read is ignored by the reader and
    /// replaced by the builder.</summary>
    [Fact]
    public async Task A_database_in_another_schema_version_is_replaced()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
        DevbookSchemaSource.Create(Target, DevbookDatabaseSchema.Version + 1);
        Assert.Null(DevbookDatabase.TryOpen(Target));

        Assert.True(await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken));

        using var database = DevbookDatabase.TryOpen(Target);
        Assert.NotNull(database);
    }

    /// <summary>Rung two holds between builds: an edit the app has not rebuilt
    /// for yet is drifted, so a reader serves that file from its Markdown.</summary>
    [Fact]
    public async Task A_file_edited_after_the_build_is_drifted_until_the_next_one()
    {
        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);
        File.AppendAllText(Absolute(".devbook/arc42/01-introduction.md"), "\nEdited in another editor.\n");

        using (var database = DevbookDatabase.TryOpen(Target))
        {
            Assert.NotNull(database);
            var state = database.FileStates(".devbook/arc42")[".devbook/arc42/01-introduction.md"];
            Assert.True(state.HasDrifted(Absolute(".devbook/arc42/01-introduction.md")));
        }

        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        using var rebuilt = DevbookDatabase.TryOpen(Target);
        var current = rebuilt!.FileStates(".devbook/arc42")[".devbook/arc42/01-introduction.md"];
        Assert.False(current.HasDrifted(Absolute(".devbook/arc42/01-introduction.md")));
    }

    [Fact]
    public async Task A_repository_with_no_devbook_gets_no_database()
    {
        var empty = Path.Combine(Path.GetDirectoryName(_root)!, "empty");
        Directory.CreateDirectory(empty);

        Assert.False(await _refresher.RefreshAsync(empty, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(DevbookDatabaseLocation.PathFor(Path.Combine(_cache, DevbookDatabaseLocation.DatabasesFolderName), empty)));
    }

    /// <summary>An ask never waits: it schedules one check and returns, and a
    /// second ask inside the quiet interval schedules nothing.</summary>
    [Fact]
    public async Task A_request_builds_in_the_background_once_per_quiet_interval()
    {
        _refresher.Request(_root);
        var first = _refresher.Pending(_root);
        _refresher.Request(_root);

        Assert.Same(first, _refresher.Pending(_root));
        await first.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Target));

        File.AppendAllText(Absolute(".devbook/arc42/01-introduction.md"), "\nChanged.\n");
        _refresher.Request(_root);

        Assert.Same(first, _refresher.Pending(_root));
        Assert.False(DevbookDatabaseBuilder.IsCurrent(_root, Target), "inside the quiet interval nothing rebuilt");
    }

    /// <summary>The waiting form still does its walk and its build off the
    /// caller's thread: a UI caller awaiting it must not sit for the build. The
    /// cache folder is the first thing a check asks for, so holding that answer
    /// holds the check where the caller can see whether it waited.</summary>
    [Fact]
    public async Task Refresh_async_returns_before_the_check_runs()
    {
        using var gate = new ManualResetEventSlim();
        using var refresher = new DevbookDatabaseRefresher(() => gate.Wait(TimeSpan.FromSeconds(10)) ? _cache : null);

        var refresh = refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        Assert.False(refresh.IsCompleted, "the check ran on the caller's thread");
        gate.Set();
        Assert.True(await refresh.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Target));
    }

    /// <summary>Cancelling the caller's token after the call has returned still
    /// reaches the build — which it cannot if the linked token source was
    /// disposed as the call returned.</summary>
    [Fact]
    public async Task Cancelling_after_refresh_async_returned_stops_the_build()
    {
        using var gate = new ManualResetEventSlim();
        using var refresher = new DevbookDatabaseRefresher(() => gate.Wait(TimeSpan.FromSeconds(10)) ? _cache : null);
        using var cancellation = new CancellationTokenSource();

        var refresh = refresher.RefreshAsync(_root, cancellation.Token);
        cancellation.Cancel();
        gate.Set();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Target), "a cancelled build leaves no database");
    }

    /// <summary>Disposing the refresher is the other way in: it stops a build a
    /// caller is waiting on.</summary>
    [Fact]
    public async Task Disposing_the_refresher_stops_a_refresh_async_in_flight()
    {
        using var gate = new ManualResetEventSlim();
        var refresher = new DevbookDatabaseRefresher(() => gate.Wait(TimeSpan.FromSeconds(10)) ? _cache : null);

        var refresh = refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);
        refresher.Dispose();
        gate.Set();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Target), "a cancelled build leaves no database");
    }

    /// <summary>Two checks of one repository take turns, so a build that started on
    /// older files cannot land after the newer one.</summary>
    [Fact]
    public async Task Checks_of_one_repository_run_one_at_a_time()
    {
        using var gate = new ManualResetEventSlim();
        var entered = 0;
        using var refresher = new DevbookDatabaseRefresher(() =>
        {
            Interlocked.Increment(ref entered);
            return gate.Wait(TimeSpan.FromSeconds(10)) ? _cache : null;
        });

        var first = refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);
        await Polling.WaitUntilAsync(() => Task.FromResult(Volatile.Read(ref entered) == 1));
        var second = refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);

        // Long enough for the second to reach the build, had nothing held it.
        await Task.WhenAny(second, Task.Delay(500, TestContext.Current.CancellationToken));
        Assert.Equal(1, Volatile.Read(ref entered));
        gate.Set();
        Assert.True(await first);
        Assert.False(await second, "the second check found the first one's database current");
    }

    /// <summary>Two worktrees of one repository are two databases, each built from
    /// its own files.</summary>
    [Fact]
    public async Task Two_worktrees_are_built_into_two_databases()
    {
        var worktree = Path.Combine(_root, ".claude", "worktrees", "feature");
        Write(Path.Combine(".claude", "worktrees", "feature", ".devbook", "tech", "tooling.md"), "# Tooling\n\n## Git\n\n```meta\nstatus: adopted\n```\n");

        await _refresher.RefreshAsync(_root, TestContext.Current.CancellationToken);
        await _refresher.RefreshAsync(worktree, TestContext.Current.CancellationToken);

        var worktreeTarget = DevbookDatabaseLocation.PathFor(Path.Combine(_cache, DevbookDatabaseLocation.DatabasesFolderName), worktree)!;
        Assert.NotEqual(Target, worktreeTarget);

        using var main = DevbookDatabase.TryOpen(Target);
        using var feature = DevbookDatabase.TryOpen(worktreeTarget);
        Assert.Empty(main!.Chapters(".devbook/tech/tooling.md"));
        Assert.NotEmpty(feature!.Chapters(".devbook/tech/tooling.md"));
    }

    /// <summary>
    /// The location is process-wide, and a test process runs many hosts side by
    /// side, each starting its own app refresher. A host that is gone must stop
    /// answering for the location: its cache-folder delegate reads a disposed
    /// service provider, and the next host to ask threw
    /// <see cref="ObjectDisposedException"/> from inside an import (the flaky
    /// <c>ImportPlanChangeSetTests</c> in <c>Backlog.HostComposition.UnitTests</c>).
    /// </summary>
    [Fact]
    public void A_disposed_app_refresher_hands_the_location_back_to_the_one_still_running()
    {
        var first = _temp.Combine("first-cache");
        var second = _temp.Combine("second-cache");
        var secondGone = false;

        using var running = DevbookDatabaseRefresher.StartForApp(() => first);
        var stopped = DevbookDatabaseRefresher.StartForApp(() => secondGone ? throw new ObjectDisposedException("IServiceProvider") : second);
        Assert.Equal(Path.Combine(second, DevbookDatabaseLocation.DatabasesFolderName), DevbookDatabaseLocation.DatabasesDirectory);

        stopped.Dispose();
        secondGone = true;

        Assert.Equal(Path.Combine(first, DevbookDatabaseLocation.DatabasesFolderName), DevbookDatabaseLocation.DatabasesDirectory);
    }

    /// <summary>Hosts stop in any order: the one still running keeps the location
    /// when an earlier one stops.</summary>
    [Fact]
    public void An_app_refresher_stopping_out_of_order_leaves_the_latest_in_place()
    {
        var first = _temp.Combine("first-cache");
        var second = _temp.Combine("second-cache");

        var stopped = DevbookDatabaseRefresher.StartForApp(() => first);
        using var running = DevbookDatabaseRefresher.StartForApp(() => second);

        stopped.Dispose();

        Assert.Equal(Path.Combine(second, DevbookDatabaseLocation.DatabasesFolderName), DevbookDatabaseLocation.DatabasesDirectory);
    }

    [Fact]
    public void The_last_app_refresher_to_stop_restores_the_location_it_found()
    {
        var found = DevbookDatabaseLocation.DatabasesDirectory;

        using (DevbookDatabaseRefresher.StartForApp(() => _cache))
        {
            Assert.Equal(Path.Combine(_cache, DevbookDatabaseLocation.DatabasesFolderName), DevbookDatabaseLocation.DatabasesDirectory);
        }

        Assert.Equal(found, DevbookDatabaseLocation.DatabasesDirectory);
    }

    private void Write(string relativePath, string text)
    {
        var file = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private string Absolute(string relativePath) =>
        Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose()
    {
        _refresher.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
