using Backlog.SharedKernel.Storage;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;

namespace Backlog.Infrastructure.FileSystem.UnitTests;

/// <summary>
/// The backup loop: armed from the settings, fired by the clock, and one
/// consistent copy of the database committed each time. Driven through a
/// <see cref="FakeTimeProvider"/> so a slot is reached by moving the clock
/// rather than waiting for it, and through a fake client so nothing here talks
/// to GitHub.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class BackupWorkerTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-backup-worker-tests");

    private string _root => _temp.Combine("data");

    // Tuesday 15 September 2026, 09:00. FakeTimeProvider's local zone is UTC
    // unless told otherwise, so local and UTC agree throughout.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero));

    private readonly RecordingGitHubClient _gitHub = new();

    private readonly WorkspaceSettingsStore _settings;
    private readonly FileBackupStateStore _state;

    public BackupWorkerTests()
    {
        _settings = new WorkspaceSettingsStore(_root, Path.Combine(_root, "settings.json"), _ => null);
        _state = new FileBackupStateStore(Path.Combine(_root, "backup-state.json"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private BackupWorker Worker() => new(_settings, _gitHub, _state, _time);

    private static readonly BackupSchedule DailyAtSix = BackupSchedule.Off with { Cadence = BackupCadence.Daily, At = new TimeOnly(18, 0) };

    private async Task SeedDatabaseAsync()
    {
        await new SqliteTaskRepository(_settings.RootDirectory)
            .SaveAsync(new TaskItem("Back me up", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);
        SqliteConnection.ClearAllPools();
    }

    /// <summary>Waits for the run in flight to end. The worker raises
    /// <c>Changed</c> at both ends; the end is the one with nothing running.</summary>
    private static async Task RunToEndAsync(BackupWorker worker, Func<Task> trigger)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged()
        {
            if (!worker.IsRunning && worker.Last.AttemptedAt is not null) ended.TrySetResult();
        }

        worker.Changed += OnChanged;
        try
        {
            await trigger();
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            worker.Changed -= OnChanged;
        }
    }

    /// <summary>The due time a subscriber reads while it is being told the run
    /// ended. Read inside the handler, because a value that only becomes right
    /// afterwards is one nothing redraws for.</summary>
    private static async Task<DateTimeOffset?> NextDueAtRunEndAsync(BackupWorker worker, Func<Task> trigger)
    {
        DateTimeOffset? seen = null;
        void OnChanged()
        {
            if (!worker.IsRunning) seen = worker.NextDue;
        }

        worker.Changed += OnChanged;
        try
        {
            await RunToEndAsync(worker, trigger);
            return seen;
        }
        finally
        {
            worker.Changed -= OnChanged;
        }
    }

    [Fact]
    public void Nothing_is_armed_until_there_is_a_repository_and_a_schedule()
    {
        using var worker = Worker();
        Assert.Null(worker.NextDue);
        Assert.False(worker.IsConfigured);

        _settings.TrySetRepository("JSdotNet/Notes");
        Assert.Null(worker.NextDue);
        Assert.True(worker.IsConfigured);

        _settings.SetBackupSchedule(DailyAtSix);
        Assert.Equal(new DateTimeOffset(2026, 9, 15, 18, 0, 0, TimeSpan.Zero), worker.NextDue);

        _settings.ClearRepository();
        Assert.Null(worker.NextDue);
    }

    [Fact]
    public async Task The_slot_fires_and_commits_one_copy_of_the_database()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        using var worker = Worker();

        await RunToEndAsync(worker, () =>
        {
            _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
            return Task.CompletedTask;
        });

        var commit = Assert.Single(_gitHub.Commits);
        Assert.Equal("JSdotNet/Notes", commit.Repository.FullName);
        Assert.Equal(BackupWorker.RepositoryPath, commit.Path);
        Assert.Equal("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(commit.Content, 0, 16));

        Assert.True(worker.Last.Committed);
        Assert.Null(worker.Last.Error);
        Assert.NotNull(worker.Last.SucceededAt);

        // Re-armed for tomorrow, not for the slot that just fired.
        Assert.Equal(new DateTimeOffset(2026, 9, 16, 18, 0, 0, TimeSpan.Zero), worker.NextDue);
    }

    /// <summary>Requirement "A missed backup is taken after the app opens",
    /// .devbook/domain/work/requirements.task.md: a slot that went by while the app was
    /// closed is owed, and taken shortly after start rather than at the next slot.</summary>
    [Fact]
    public async Task Closed_at_backup_time()
    {
        // Given a daily backup due at 18:00, last taken yesterday at 18:00, and the app
        // closed at 18:00 today
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        var yesterdayAtSix = new DateTimeOffset(2026, 9, 14, 18, 0, 0, TimeSpan.Zero);
        _state.Save(new BackupState(yesterdayAtSix, yesterdayAtSix, true, null));
        _time.Advance(TimeSpan.FromHours(11));

        // When the app opens at 20:00
        using var worker = Worker();
        await RunToEndAsync(worker, () =>
        {
            _time.Advance(BackupWorker.CatchUpDelay + TimeSpan.FromSeconds(2));
            return Task.CompletedTask;
        });

        // Then a backup is taken soon after
        Assert.Single(_gitHub.Commits);
        Assert.Equal(new DateTimeOffset(2026, 9, 15, 20, 0, 0, TimeSpan.Zero) + BackupWorker.CatchUpDelay + TimeSpan.FromSeconds(2), worker.Last.SucceededAt);
    }

    /// <summary>Requirement "A backup with nothing new is skipped",
    /// .devbook/domain/work/requirements.task.md: the backup goes out through the real
    /// GitHub client, whose transport alone is faked as a repository that keeps the file.</summary>
    [Fact]
    public async Task No_change_since_the_last_backup()
    {
        // Given a backlog unchanged since its last backup
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        var repository = new ContentsRepository();
        using var worker = new BackupWorker(_settings, new GitHubClient(repository), _state, _time);
        await RunToEndAsync(worker, worker.RequestBackupAsync);
        Assert.Equal(1, repository.Commits);
        _settings.SetBackupSchedule(DailyAtSix);

        // When the scheduled backup runs
        await RunToEndAsync(worker, () =>
        {
            _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
            return Task.CompletedTask;
        });

        // Then no commit is made
        Assert.Equal(1, repository.Commits);
        Assert.False(worker.Last.Committed);
        Assert.Null(worker.Last.Error);
    }

    /// <summary>Requirement "A backup leaves the local backlog as it is",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task A_backup_runs()
    {
        // Given a backlog with an edit in progress: an edit saved under a change set that
        // is still open
        var tasks = new SqliteTaskRepository(_settings.RootDirectory);
        var edited = new TaskItem("Draft the brief", "First go.", EntryType.Task);
        await tasks.SaveAsync(new TaskItem("Water the plants", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);
        await tasks.SaveAsync(edited, TestContext.Current.CancellationToken);
        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();
        using var editing = ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, "Edit the brief"));
        edited.UpdateContent("Second go, half written.");
        await tasks.SaveAsync(edited, TestContext.Current.CancellationToken);
        var before = (await tasks.ListAsync(TestContext.Current.CancellationToken))
            .Select(task => (task.Id, task.Title, task.ContentMd, task.UpdatedAt)).ToList();
        SqliteConnection.ClearAllPools();
        var revisions = await CountAsync(_settings.DatabasePath, "revisions");

        // When a backup is taken
        await RunToEndAsync(worker, worker.RequestBackupAsync);

        // Then the local backlog holds the same tasks as before
        Assert.Single(_gitHub.Commits);
        Assert.Equal(before, (await tasks.ListAsync(TestContext.Current.CancellationToken))
            .Select(task => (task.Id, task.Title, task.ContentMd, task.UpdatedAt)).ToList());
        SqliteConnection.ClearAllPools();
        Assert.Equal(revisions, await CountAsync(_settings.DatabasePath, "revisions"));
    }

    /// <summary>Requirement "A backup carries no checkpoint",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task Checkpoints_on_the_machine()
    {
        // Given three checkpoints beside the database
        await SeedDatabaseAsync();
        var checkpoints = new AgentCheckpoints(() => _settings.RootDirectory, _time);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(checkpoints.TakeIfDue());
            _time.Advance(AgentCheckpoints.MinimumInterval);
        }

        Assert.Equal(3, checkpoints.List().Count);
        SqliteConnection.ClearAllPools();
        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();

        // When a backup is taken
        await RunToEndAsync(worker, worker.RequestBackupAsync);

        // Then the backup holds none of them: one file, the database itself
        var commit = Assert.Single(_gitHub.Commits);
        Assert.Equal(BackupWorker.RepositoryPath, commit.Path);
        Assert.DoesNotContain(AgentCheckpoints.FolderName, commit.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(commit.Content, 0, 16));
    }

    /// <summary>A machine that already took yesterday's slot owes nothing this
    /// morning.</summary>
    [Fact]
    public void A_slot_already_taken_is_not_owed_again()
    {
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        _state.Save(new BackupState(_time.GetUtcNow().AddHours(-15), _time.GetUtcNow().AddHours(-15), true, null));
        using var worker = Worker();

        Assert.Equal(new DateTimeOffset(2026, 9, 15, 18, 0, 0, TimeSpan.Zero), worker.NextDue);
    }

    [Fact]
    public async Task The_button_works_without_a_schedule_and_an_unchanged_database_is_reported_as_such()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _gitHub.AnswerCommitted = false;
        using var worker = Worker();

        await RunToEndAsync(worker, worker.RequestBackupAsync);

        Assert.Single(_gitHub.Commits);
        Assert.False(worker.Last.Committed);
        Assert.Null(worker.Last.Error);
        Assert.NotNull(worker.Last.SucceededAt);
        Assert.Null(worker.NextDue);
    }

    [Fact]
    public async Task A_refusal_is_reported_in_githubs_words_and_the_last_success_is_kept()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        var earlier = _time.GetUtcNow().AddDays(-1);
        _state.Save(new BackupState(earlier, earlier, true, null));
        _gitHub.Refusal = new GitHubException("GitHub rejected the token — check it hasn't expired.");
        using var worker = Worker();

        await RunToEndAsync(worker, worker.RequestBackupAsync);

        Assert.Equal("GitHub rejected the token — check it hasn't expired.", worker.Last.Error);
        Assert.Equal(earlier, worker.Last.SucceededAt);
        Assert.Equal(_time.GetUtcNow(), worker.Last.AttemptedAt);
    }

    [Fact]
    public async Task A_backlog_with_no_database_yet_is_said_rather_than_thrown()
    {
        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();

        await RunToEndAsync(worker, worker.RequestBackupAsync);

        Assert.Empty(_gitHub.Commits);
        Assert.Equal("There is no backlog database to back up yet.", worker.Last.Error);
    }

    [Fact]
    public async Task A_request_with_no_repository_does_nothing()
    {
        await SeedDatabaseAsync();
        using var worker = Worker();

        await worker.RequestBackupAsync();

        Assert.Empty(_gitHub.Commits);
        Assert.Null(worker.Last.AttemptedAt);
    }

    /// <summary>Pressing the button twice is one backup.</summary>
    [Fact]
    public async Task A_request_during_a_run_starts_no_second_one()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _gitHub.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var worker = Worker();

        var first = worker.RequestBackupAsync();
        await _gitHub.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(worker.IsRunning);

        await worker.RequestBackupAsync();

        _gitHub.Hold.SetResult();
        await first;

        Assert.Single(_gitHub.Commits);
        Assert.False(worker.IsRunning);
    }

    [Fact]
    public async Task The_end_of_a_scheduled_run_is_told_with_the_next_slot_already_armed()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        using var worker = Worker();

        var seen = await NextDueAtRunEndAsync(worker, () =>
        {
            _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
            return Task.CompletedTask;
        });

        Assert.Equal(new DateTimeOffset(2026, 9, 16, 18, 0, 0, TimeSpan.Zero), seen);
    }

    /// <summary>The button settles a slot the schedule still owed, so the catch-up
    /// that was waiting does not take a second backup.</summary>
    [Fact]
    public async Task A_backup_made_by_hand_settles_the_slot_that_was_owed()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        _state.Save(new BackupState(_time.GetUtcNow().AddDays(-2), _time.GetUtcNow().AddDays(-2), true, null));
        using var worker = Worker();
        Assert.Equal(_time.GetLocalNow() + BackupWorker.CatchUpDelay, worker.NextDue);

        var seen = await NextDueAtRunEndAsync(worker, worker.RequestBackupAsync);

        Assert.Equal(new DateTimeOffset(2026, 9, 15, 18, 0, 0, TimeSpan.Zero), seen);

        // A tick raises before it first awaits, so one that fired is seen here.
        var raised = 0;
        worker.Changed += () => raised++;
        _time.Advance(BackupWorker.CatchUpDelay + TimeSpan.FromSeconds(2));
        Assert.Equal(0, raised);
    }

    /// <summary>The timer is one-shot, so a tick that found a run in flight has to
    /// arm the next one itself, and say so.</summary>
    [Fact]
    public async Task A_slot_that_lands_during_a_run_is_armed_again_and_told()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        _state.Save(new BackupState(_time.GetUtcNow().AddHours(-15), _time.GetUtcNow().AddHours(-15), true, null));
        _gitHub.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var worker = Worker();

        var run = worker.RequestBackupAsync();
        await _gitHub.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        List<DateTimeOffset?> seen = [];
        void OnChanged() => seen.Add(worker.NextDue);
        worker.Changed += OnChanged;
        _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
        worker.Changed -= OnChanged;

        // The run in flight began before the slot, so the slot is still owed.
        Assert.Equal([_time.GetLocalNow() + BackupWorker.CatchUpDelay], seen);

        _gitHub.Hold.SetResult();
        await run;
        Assert.Single(_gitHub.Commits);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worker_disposed_during_a_run_arms_nothing(bool scheduled)
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        _state.Save(new BackupState(_time.GetUtcNow().AddHours(-15), _time.GetUtcNow().AddHours(-15), true, null));
        _gitHub.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var worker = Worker();

        await RunToEndAsync(worker, async () =>
        {
            var run = Task.CompletedTask;
            if (scheduled) _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
            else run = worker.RequestBackupAsync();

            await _gitHub.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            worker.Dispose();
            await run;
        });

        // A timer armed after the dispose would tick here, and a tick raises
        // before it first awaits.
        var raised = 0;
        worker.Changed += () => raised++;
        _time.Advance(TimeSpan.FromDays(2));

        Assert.Equal(0, raised);
        Assert.Empty(_gitHub.Commits);
        Assert.False(worker.IsRunning);
    }

    /// <summary>No database, so the whole run happens inside the advance and what
    /// follows needs no waiting.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_subscriber_that_throws_does_not_stop_the_schedule(bool atStart)
    {
        _settings.TrySetRepository("JSdotNet/Notes");
        _settings.SetBackupSchedule(DailyAtSix);
        using var worker = Worker();

        void Throw()
        {
            if (worker.IsRunning == atStart) throw new InvalidOperationException("A screen threw.");
        }

        worker.Changed += Throw;
        _time.Advance(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(2));
        worker.Changed -= Throw;

        Assert.False(worker.IsRunning);
        Assert.Equal(new DateTimeOffset(2026, 9, 16, 18, 0, 0, TimeSpan.Zero), worker.NextDue);

        _time.Advance(TimeSpan.FromDays(1));

        Assert.Equal(_time.GetUtcNow(), worker.Last.AttemptedAt);
        Assert.Equal(new DateTimeOffset(2026, 9, 17, 18, 0, 0, TimeSpan.Zero), worker.NextDue);
    }

    [Fact]
    public void The_state_survives_a_restart_and_an_unreadable_file_reads_as_none()
    {
        var path = Path.Combine(_root, "state", "backup-state.json");
        var at = new DateTimeOffset(2026, 9, 14, 18, 0, 0, TimeSpan.Zero);
        new FileBackupStateStore(path).Save(new BackupState(at, at, true, null));

        var reopened = new FileBackupStateStore(path);
        Assert.Equal(at, reopened.Current.SucceededAt);
        Assert.True(reopened.Current.Committed);

        File.WriteAllText(path, "not json");
        Assert.Equal(BackupState.None, new FileBackupStateStore(path).Current);
    }

    /// <summary>The figure the Storage page shows as "Keeping n daily copies":
    /// one per day a copy was committed on. A second commit the same day and a
    /// backup that found nothing changed add no day; a commit the next day does.</summary>
    [Fact]
    public async Task Daily_copies_count_the_days_a_copy_was_committed_on()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();

        await RunToEndAsync(worker, worker.RequestBackupAsync);
        Assert.Equal(1, worker.Last.DailyCopies);
        Assert.Equal(_time.GetUtcNow(), worker.Last.LastCopyAt);

        _time.Advance(TimeSpan.FromHours(2));
        await RunToEndAsync(worker, worker.RequestBackupAsync);
        Assert.Equal(1, worker.Last.DailyCopies);

        _time.Advance(TimeSpan.FromDays(1));
        _gitHub.AnswerCommitted = false;
        await RunToEndAsync(worker, worker.RequestBackupAsync);
        Assert.Equal(1, worker.Last.DailyCopies);

        _gitHub.AnswerCommitted = true;
        await RunToEndAsync(worker, worker.RequestBackupAsync);
        Assert.Equal(2, worker.Last.DailyCopies);
        Assert.Equal(_time.GetUtcNow(), worker.Last.LastCopyAt);
    }

    /// <summary>A failed run keeps the count, and the count survives a restart.</summary>
    [Fact]
    public async Task Daily_copies_survive_a_failure_and_a_restart()
    {
        await SeedDatabaseAsync();
        _settings.TrySetRepository("JSdotNet/Notes");
        var earlier = _time.GetUtcNow().AddDays(-1);
        _state.Save(new BackupState(earlier, earlier, true, null) { DailyCopies = 6, LastCopyAt = earlier });
        _gitHub.Refusal = new GitHubException("GitHub rejected the token.");
        using var worker = Worker();

        await RunToEndAsync(worker, worker.RequestBackupAsync);

        Assert.Equal(6, worker.Last.DailyCopies);
        Assert.Equal(6, new FileBackupStateStore(_state.StorePath).Current.DailyCopies);
    }

    /// <summary>The backup copy leaves the change journal out (local ADR 0086 §11): the
    /// committed file holds the tasks and no revision or change set, and is smaller
    /// than the live database, which keeps every revision it had.</summary>
    [Fact]
    public async Task The_backup_copy_leaves_the_change_journal_out_and_the_live_database_keeps_it()
    {
        var repository = new SqliteTaskRepository(_settings.RootDirectory);
        var body = new string('x', 64 * 1024);
        for (var i = 0; i < 20; i++)
        {
            var task = new TaskItem($"Task {i}", body, EntryType.Task);
            using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, $"Create {i}")))
            {
                await repository.SaveAsync(task, TestContext.Current.CancellationToken);
            }

            // A second change set over the same task leaves a revision holding the
            // whole earlier document — what makes the journal weigh.
            using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, $"Edit {i}")))
            {
                task.UpdateContent(body + i);
                await repository.SaveAsync(task, TestContext.Current.CancellationToken);
            }
        }

        SqliteConnection.ClearAllPools();
        var liveRevisions = await CountAsync(_settings.DatabasePath, "revisions");
        Assert.True(liveRevisions >= 20, $"Expected the seed to journal revisions, found {liveRevisions}.");

        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();
        await RunToEndAsync(worker, worker.RequestBackupAsync);

        var commit = Assert.Single(_gitHub.Commits);
        var restored = _temp.Combine("restored.db");
        await File.WriteAllBytesAsync(restored, commit.Content, TestContext.Current.CancellationToken);

        Assert.Equal(0L, await CountAsync(restored, "revisions"));
        Assert.Equal(0L, await CountAsync(restored, "change_sets"));
        Assert.Equal(20L, await CountAsync(restored, "tasks"));

        // Vacuumed: the freed pages left the file, so the copy is smaller than the
        // live file by at least the revisions' bodies.
        var live = new FileInfo(_settings.DatabasePath).Length;
        Assert.True(commit.Content.LongLength < live - (20L * 64 * 1024),
            $"The copy is {commit.Content.LongLength} bytes beside a live file of {live}.");
        Assert.Equal(commit.Content.LongLength, worker.Last.LastCopyBytes);

        SqliteConnection.ClearAllPools();
        Assert.Equal(liveRevisions, await CountAsync(_settings.DatabasePath, "revisions"));
    }

    /// <summary>A database from before the journal existed backs up as it is.</summary>
    [Fact]
    public async Task A_database_without_journal_tables_backs_up_unchanged()
    {
        var path = _settings.DatabasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE tasks (id TEXT PRIMARY KEY); INSERT INTO tasks VALUES ('a');";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        _settings.TrySetRepository("JSdotNet/Notes");
        using var worker = Worker();
        await RunToEndAsync(worker, worker.RequestBackupAsync);

        var commit = Assert.Single(_gitHub.Commits);
        var restored = _temp.Combine("restored.db");
        await File.WriteAllBytesAsync(restored, commit.Content, TestContext.Current.CancellationToken);
        Assert.Equal(1L, await CountAsync(restored, "tasks"));
        Assert.Equal(0L, await CountAsync(restored, "sqlite_master WHERE name = 'revisions'"));
    }

    private static async Task<long> CountAsync(string databasePath, string table)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {table};";
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The Contents API of one repository that keeps the files committed to it:
    /// a GET answers the file's git blob sha, or not found before its first commit; a PUT
    /// keeps the bytes and is counted.</summary>
    private sealed class ContentsRepository : IGitHubTransport
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

        public int Commits { get; private set; }

        public string Description => "In-memory repository";

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<System.Text.Json.JsonElement> SendAsync(
            HttpMethod method, string path, object? body = null, string? apiVersion = null, CancellationToken cancellationToken = default)
        {
            if (method == HttpMethod.Get)
            {
                if (!_files.TryGetValue(path, out var held))
                    throw new GitHubException("Not Found") { Status = System.Net.HttpStatusCode.NotFound };

                return Task.FromResult(Json($$"""{ "sha": "{{BlobSha(held)}}" }"""));
            }

            var payload = Assert.IsType<Dictionary<string, object?>>(body);
            var content = Convert.FromBase64String((string)payload["content"]!);
            _files[path] = content;
            Commits++;
            return Task.FromResult(Json($$"""{ "content": { "sha": "{{BlobSha(content)}}" } }"""));
        }

        private static System.Text.Json.JsonElement Json(string json)
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }

        /// <summary>The id git gives a blob: SHA-1 over <c>blob {length}\0</c> and the bytes.</summary>
        private static string BlobSha(byte[] content)
        {
            using var sha1 = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA1);
            sha1.AppendData(System.Text.Encoding.ASCII.GetBytes($"blob {content.Length}\0"));
            sha1.AppendData(content);
            return Convert.ToHexStringLower(sha1.GetHashAndReset());
        }
    }

    // Differs from StubGitHubClient: records each backup commit and can hold one open.
    private sealed class RecordingGitHubClient : IGitHubClient
    {
        public List<(GitHubRepositoryRef Repository, string Path, byte[] Content, string Message)> Commits { get; } = [];

        public bool AnswerCommitted { get; set; } = true;

        public GitHubException? Refusal { get; set; }

        /// <summary>When set, a commit waits on this before answering, so a
        /// test can hold a run open.</summary>
        public TaskCompletionSource? Hold { get; set; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<GitHubCommittedFile> CommitFileAsync(GitHubRepositoryRef repository, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            if (Hold is not null) await Hold.Task.WaitAsync(cancellationToken);
            if (Refusal is not null) throw Refusal;

            Commits.Add((repository, path, content, commitMessage));
            return new GitHubCommittedFile(path, "sha", AnswerCommitted);
        }

        public Task<GitHubIssue> CreateIssueAsync(GitHubRepositoryRef repository, string title, string? body, IEnumerable<string>? labels = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubIssueSnapshot> GetIssueAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GitHubUploadedFile> UploadFileAsync(GitHubRepositoryRef repository, string path, string branch, byte[] content, string commitMessage, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
