using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.UnitTests.Plans.Storage;
using Backlog.Modules.Work.UnitTests.Storage;

namespace Backlog.Modules.Work.UnitTests.Tasks.Storage;

/// <summary>
/// The store the whole product sits on. What these assert is that an aggregate
/// put in comes back out unchanged — every field, and the owned collections with
/// their order — because a store that quietly drops one is a store that loses
/// somebody's work without ever failing.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteTaskRepositoryTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-sqlite-tests");
    private readonly string _root;
    private readonly SqliteTaskRepository _repository;

    /// <summary>A fixed instant for the reads that compare stamps, so what is
    /// before and after a bound is decided by the test rather than by how long it
    /// took to run.</summary>
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    public SqliteTaskRepositoryTests()
    {
        _root = _temp.Path;
        _repository = new SqliteTaskRepository(_root);
    }

    [Fact]
    public async Task A_new_store_holds_nothing()
    {
        Assert.Empty(await _repository.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_database_is_one_file_under_the_root()
    {
        await _repository.SaveAsync(new TaskItem("Ship it", "Body.", EntryType.Task), TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(_root, "backlog.db"), _repository.DatabasePath);
        Assert.True(File.Exists(_repository.DatabasePath));
    }

    [Fact]
    public async Task No_markdown_file_is_written_for_a_task()
    {
        await _repository.SaveAsync(new TaskItem("Ship it", "# Heading\n\nBody.\n", EntryType.Task), TestContext.Current.CancellationToken);

        Assert.Empty(Directory.EnumerateFiles(_root, "*.md", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_saved_task_comes_back_whole()
    {
        var task = new TaskItem(
            "Ship SpecManager",
            "# Ship SpecManager\n\nThe body, in markdown.\n",
            EntryType.Task,
            Priority.High,
            repoIds: ["JSdotNet/Backlog"],
            tags: ["ship", "q3"]);

        task.SetArea("repos");
        task.SetOrder(4);
        task.OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));
        task.SetEffort(13);
        var step = task.AddSubItem("Write the tests", "xUnit");
        task.AddSubItem("Then the code");
        task.SetSubItemStatus(step.Id, SubItemStatus.Done);
        task.RecordUsage("copied");
        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(task.Id, loaded.Id);
        Assert.Equal("Ship SpecManager", loaded.Title);
        Assert.Equal("# Ship SpecManager\n\nThe body, in markdown.\n", loaded.ContentMd);
        Assert.Equal(EntryType.Task, loaded.Type);
        Assert.Equal(EntryStatus.InProgress, loaded.Status);
        Assert.Equal(Priority.High, loaded.Priority);
        Assert.Equal("repos", loaded.Area);
        Assert.Equal(4, loaded.Order);
        Assert.Equal(13, loaded.Effort);
        Assert.Equal(["JSdotNet/Backlog"], loaded.RepoIds);
        Assert.Equal(["ship", "q3"], loaded.Tags);
        Assert.Equal(task.CreatedAt, loaded.CreatedAt);

        Assert.Collection(
            loaded.SubItems,
            first =>
            {
                Assert.Equal("Write the tests", first.Title);
                Assert.Equal("xUnit", first.Notes);
                Assert.Equal(SubItemStatus.Done, first.Status);
                Assert.Equal(0, first.Order);
            },
            second =>
            {
                Assert.Equal("Then the code", second.Title);
                Assert.Null(second.Notes);
                Assert.Equal(SubItemStatus.Pending, second.Status);
                Assert.Equal(1, second.Order);
            });

        var usage = Assert.Single(loaded.UsageEvents);
        Assert.Equal("copied", usage.Action);
        Assert.Equal(task.UsageEvents[0].Timestamp, usage.Timestamp);

        var projection = Assert.Single(loaded.ProjectionRefs);
        Assert.Equal(new ProjectionRef("JSdotNet/Backlog", "42", "issue"), projection);
    }

    /// <summary>
    /// The content is markdown and the store is not. Nothing may normalise it —
    /// no trailing newline added, no leading whitespace trimmed — because the
    /// document is the person's, not ours.
    /// </summary>
    [Theory]
    [InlineData("# Heading\n\n- [ ] a step\n\n```csharp\nvar x = 1;\n```\n")]
    [InlineData("no trailing newline")]
    [InlineData("  leading and trailing spaces  ")]
    [InlineData("")]
    [InlineData("windows\r\nline\r\nendings\r\n")]
    public async Task Markdown_content_round_trips_byte_for_byte(string content)
    {
        var task = new TaskItem("Title", content, EntryType.Idea);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(content, loaded.ContentMd);
    }

    [Fact]
    public async Task Scheduling_and_dependencies_round_trip()
    {
        var task = new TaskItem("Renew the certificate", string.Empty, EntryType.Idea);
        task.SetDueOn(new DateOnly(2026, 8, 21));
        task.SetReminder(new DateTime(2026, 8, 21, 9, 0, 0, DateTimeKind.Unspecified));
        task.SetRecurrence(new Recurrence(2, RecurrenceUnit.Week));
        task.SetInMyDayOn(new DateOnly(2026, 8, 19));
        task.SetCompletedOn(new DateOnly(2026, 9, 22));
        task.SetStartedOn(new DateOnly(2026, 9, 2));
        task.SetView(EntryView.Notes);
        task.SetDependsOn(["a1b2c3", "d4e5f6"]);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(new DateOnly(2026, 8, 21), loaded.DueOn);
        Assert.Equal(new DateTime(2026, 8, 21, 9, 0, 0), loaded.RemindAt);
        Assert.Equal(new Recurrence(2, RecurrenceUnit.Week), loaded.Recurrence);
        Assert.Equal(new DateOnly(2026, 8, 19), loaded.InMyDayOn);
        Assert.Equal(new DateOnly(2026, 9, 22), loaded.CompletedOn);
        Assert.Equal(new DateOnly(2026, 9, 2), loaded.StartedOn);
        Assert.Equal(EntryView.Notes, loaded.View);
        Assert.Equal(["a1b2c3", "d4e5f6"], loaded.DependsOn);
    }

    /// <summary>The Devbook references are the task's own field rather than text,
    /// so they need a column of their own: set, replaced and cleared, each comes
    /// back as it was written, in order.</summary>
    [Fact]
    public async Task Devbook_references_are_set_replaced_and_cleared()
    {
        var task = new TaskItem("Link the chapter", "The body.", EntryType.Task);
        task.SetDevbookReferences([".devbook/domain/tasks/domain.md#task", ".devbook/arc42/adr/0007.md"]);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal([".devbook/domain/tasks/domain.md#task", ".devbook/arc42/adr/0007.md"], loaded.DevbookReferences);
        Assert.Equal("The body.", loaded.ContentMd);

        loaded.SetDevbookReferences([".devbook/design/README.md"]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        Assert.Equal(
            [".devbook/design/README.md"],
            (await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.DevbookReferences);

        loaded.SetDevbookReferences([]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        Assert.Empty((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.DevbookReferences);
    }

    /// <summary>The planned hours are one JSON column of their own: they come back in
    /// date order, are replaced whole and clear, and the body is untouched.</summary>
    [Fact]
    public async Task Planned_hours_are_set_replaced_and_cleared()
    {
        var monday = new DateOnly(2026, 10, 12);
        var task = new TaskItem("Refactor sync", "The body.", EntryType.Task);
        task.SetPlannedHours([PlannedHoursBlock.Create(monday.AddDays(1), 2.5m), PlannedHoursBlock.Create(monday, 3m)]);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(
            [PlannedHoursBlock.Create(monday, 3m), PlannedHoursBlock.Create(monday.AddDays(1), 2.5m)],
            loaded.PlannedHours);
        Assert.Equal("The body.", loaded.ContentMd);

        loaded.SetPlannedHours([PlannedHoursBlock.Create(monday.AddDays(3), 1m)]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        Assert.Equal(
            [PlannedHoursBlock.Create(monday.AddDays(3), 1m)],
            (await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.PlannedHours);

        loaded.SetPlannedHours([]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        Assert.Empty((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.PlannedHours);
    }

    /// <summary>
    /// The migration for the <c>planned_hours</c> column: a file written by the build
    /// before it — every column up to and including <c>source_ref</c> — opens, reads its
    /// rows as having no hours planned, and takes a block on the next save.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_planned_hours_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL,
                    updated_at TEXT NULL, deleted_at TEXT NULL, attachment_path TEXT NULL,
                    completed_on TEXT NULL, started_on TEXT NULL, devbook_refs TEXT NOT NULL DEFAULT '[]',
                    blocked_since TEXT NULL, source_ref TEXT NULL
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at, $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before planned hours existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before planned hours existed", loaded.Title);
        Assert.Empty(loaded.PlannedHours);

        loaded.SetPlannedHours([PlannedHoursBlock.Create(new DateOnly(2026, 10, 12), 4m)]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        var again = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal([PlannedHoursBlock.Create(new DateOnly(2026, 10, 12), 4m)], again!.PlannedHours);
    }

    /// <summary>A linked task's source reference is one JSON column: it comes back
    /// equal, flags and all, without the load restamping the task — and a task with
    /// none reads as local work.</summary>
    [Fact]
    public async Task A_source_reference_round_trips_and_clears()
    {
        var sourceUpdatedAt = new DateTimeOffset(2026, 10, 1, 8, 15, 0, TimeSpan.FromHours(2));
        var source = new SourceRef(
            "github", "JSdotNet/Backlog", "I_kwDO42", "https://github.com/JSdotNet/Backlog/issues/42", "#42",
            "Job", "open", sourceUpdatedAt, [LinkedTaskFlags.Vanished, LinkedTaskFlags.MultiplePlanTags],
            Backlog.Modules.Work.Abstractions.Tasks.Connectors.NormalisedSourceState.Active,
            "The title at the source");

        var task = new TaskItem("Linked", "The body.", EntryType.Task);
        task.SetSourceRef(source);
        task.LoadStamps(Noon, null);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(source, loaded.SourceRef);
        Assert.Equal(sourceUpdatedAt, loaded.SourceRef!.SourceUpdatedAt);
        Assert.Equal(Backlog.Modules.Work.Abstractions.Tasks.Connectors.NormalisedSourceState.Active, loaded.SourceRef.NormalisedState);
        Assert.Equal("The title at the source", loaded.SourceRef.SourceTitle);
        Assert.Equal(Noon, loaded.UpdatedAt);

        loaded.SetSourceRef(null);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        Assert.Null((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.SourceRef);
    }

    /// <summary>The restore's read answers the tombstones and nothing else, whatever
    /// their stamps, and hands each back with its deletion.</summary>
    [Fact]
    public async Task Listing_the_deleted_tasks_answers_the_tombstones_only()
    {
        var live = new TaskItem("Still here", string.Empty, EntryType.Task);
        var deletedEarly = new TaskItem("Deleted long ago", string.Empty, EntryType.Task);
        deletedEarly.LoadStamps(Noon.AddYears(-1), Noon.AddYears(-1));
        var deletedNow = new TaskItem("Deleted just now", string.Empty, EntryType.Task);
        deletedNow.MarkDeleted();
        foreach (var task in new[] { live, deletedEarly, deletedNow })
        {
            await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        }

        ITaskRepository repository = _repository;
        var deleted = await repository.ListDeletedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            new[] { deletedEarly.Id, deletedNow.Id }.Order(),
            deleted.Select(task => task.Id).Order());
        Assert.All(deleted, task => Assert.NotNull(task.DeletedAt));
    }

    /// <summary>A linked task deleted with its source keeps saying so as a
    /// tombstone: the flag is what the sync reads to bring it back once the source
    /// is connected again, so it has to survive the row it is hidden in.</summary>
    [Fact]
    public async Task A_tombstone_deleted_with_its_source_keeps_its_flag()
    {
        var task = new TaskItem("Deleted with its source", string.Empty, EntryType.Task);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_3", "u", "#3", null, "open", Noon, [LinkedTaskFlags.DeletedWithSource]));
        task.MarkDeleted();

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetIncludingDeletedAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded?.DeletedAt);
        Assert.True(loaded!.SourceRef!.HasFlag(LinkedTaskFlags.DeletedWithSource));
    }

    /// <summary>The source's own word that an item is blocked, and its reason, come
    /// back with the reference; a reference that is not blocked writes neither.</summary>
    [Fact]
    public async Task A_blocked_source_reference_round_trips_with_its_reason()
    {
        var blocked = new TaskItem("Blocked at the source", string.Empty, EntryType.Task);
        blocked.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_2", "u", "#2", null, "open", Noon)
        {
            Blocked = true,
            BlockedReason = "Waiting on the design review",
        });
        var open = new TaskItem("Not blocked", string.Empty, EntryType.Task);
        open.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_3", "u", "#3", null, "open", Noon));

        await _repository.SaveAsync(blocked, TestContext.Current.CancellationToken);
        await _repository.SaveAsync(open, TestContext.Current.CancellationToken);

        var loadedBlocked = (await _repository.GetAsync(blocked.Id, TestContext.Current.CancellationToken))!.SourceRef!;
        Assert.True(loadedBlocked.Blocked);
        Assert.Equal("Waiting on the design review", loadedBlocked.BlockedReason);
        Assert.Equal(blocked.SourceRef, loadedBlocked);

        var loadedOpen = (await _repository.GetAsync(open.Id, TestContext.Current.CancellationToken))!.SourceRef!;
        Assert.False(loadedOpen.Blocked);
        Assert.Null(loadedOpen.BlockedReason);
        Assert.DoesNotContain("blocked", TaskPayloads.WriteSourceRef(loadedOpen)!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What the item waits on at the source comes back with the reference; a
    /// reference that waits on nothing writes no member, so its JSON is what it was
    /// before the member existed.</summary>
    [Fact]
    public async Task A_source_reference_round_trips_what_its_item_waits_on()
    {
        var waiting = new TaskItem("Waits at the source", string.Empty, EntryType.Task);
        waiting.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_4", "u", "#4", null, "open", Noon)
        {
            WaitsOn = ["I_1", "I_2"],
        });

        await _repository.SaveAsync(waiting, TestContext.Current.CancellationToken);

        var loaded = (await _repository.GetAsync(waiting.Id, TestContext.Current.CancellationToken))!.SourceRef!;
        Assert.Equal(["I_1", "I_2"], loaded.WaitsOn);
        Assert.Equal(waiting.SourceRef, loaded);

        var free = new SourceRef("github", "JSdotNet/Backlog", "I_5", "u", "#5", null, "open", Noon);
        Assert.DoesNotContain("WaitsOn", TaskPayloads.WriteSourceRef(free)!, StringComparison.Ordinal);
        Assert.Empty(TaskPayloads.ReadSourceRef(TaskPayloads.WriteSourceRef(free))!.WaitsOn);
    }

    /// <summary>A reference written before the normalised state was kept reads back
    /// with none, which is what tells the sync to treat the state as changed once.</summary>
    [Fact]
    public async Task A_source_reference_written_without_a_normalised_state_reads_back_without_one()
    {
        var task = new TaskItem("Linked earlier", string.Empty, EntryType.Task);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_1", "u", "#1", null, "open", Noon));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded!.SourceRef);
        Assert.Null(loaded.SourceRef.NormalisedState);
    }

    /// <summary>A <c>source_ref</c> written before the source's blocked-ness was kept
    /// carries neither member and reads as not blocked; one that is not blocked
    /// writes neither, so its JSON is what it was before.</summary>
    [Fact]
    public void A_source_reference_written_before_blocked_was_kept_reads_as_not_blocked()
    {
        const string older = """
            {"ConnectorId":"github","Target":"JSdotNet/Backlog","ExternalId":"I_1","Url":"u","DisplayKey":"#1",
             "SourceState":"open","SourceUpdatedAt":"2026-10-01T08:00:00+00:00","NormalisedState":"open","SourceTitle":"T"}
            """;

        var read = TaskPayloads.ReadSourceRef(older);

        Assert.NotNull(read);
        Assert.False(read.Blocked);
        Assert.Null(read.BlockedReason);

        var written = TaskPayloads.WriteSourceRef(read);
        Assert.DoesNotContain("Blocked", written, StringComparison.Ordinal);
        Assert.Equal(read, TaskPayloads.ReadSourceRef(written));
    }

    /// <summary>Why the source refused to finish the item comes back with the
    /// reference, so a task shows it after a restart.</summary>
    [Fact]
    public async Task A_write_back_refusal_round_trips_with_the_reference()
    {
        var task = new TaskItem("Refused at the source", string.Empty, EntryType.Task);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_4", "u", "#4", null, "open", Noon)
        {
            WriteBackRefusal = "GitHub refused (403): Resource not accessible by personal access token",
        });

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = (await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.SourceRef!;

        Assert.Equal("GitHub refused (403): Resource not accessible by personal access token", loaded.WriteBackRefusal);
        Assert.Equal(task.SourceRef, loaded);
    }

    /// <summary>A <c>source_ref</c> written before refusals were kept reads with
    /// none, and one with no refusal writes no member, so its JSON is what it was
    /// before.</summary>
    [Fact]
    public void A_source_reference_written_before_refusals_were_kept_reads_with_none()
    {
        const string older = """
            {"ConnectorId":"github","Target":"JSdotNet/Backlog","ExternalId":"I_1","Url":"u","DisplayKey":"#1",
             "SourceState":"open","SourceUpdatedAt":"2026-10-01T08:00:00+00:00","NormalisedState":"open","SourceTitle":"T"}
            """;

        var read = TaskPayloads.ReadSourceRef(older);

        Assert.NotNull(read);
        Assert.Null(read.WriteBackRefusal);
        Assert.DoesNotContain("WriteBackRefusal", TaskPayloads.WriteSourceRef(read), StringComparison.Ordinal);
    }

    /// <summary>Status is rehydrated through the constructor, so loading an
    /// in-progress row written before <c>started_on</c> existed does not invent a
    /// start date of today — there is no backfill.</summary>
    [Fact]
    public async Task An_in_progress_row_without_a_start_loads_without_one()
    {
        var task = new TaskItem(
            Guid.NewGuid(),
            "Already underway",
            string.Empty,
            EntryType.Task,
            EntryStatus.InProgress,
            Priority.Medium,
            repoIds: null,
            tags: null,
            sourceInboxId: null,
            createdAt: DateTimeOffset.UtcNow);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(EntryStatus.InProgress, loaded.Status);
        Assert.Null(loaded.StartedOn);
    }

    /// <summary>The hand-set block is a stored fact with a column of its own, read
    /// and written the way <c>completed_on</c> is: set, it comes back as the day it
    /// was; cleared, the next save empties the column rather than leaving the old
    /// date under a task that is no longer marked.</summary>
    [Fact]
    public async Task A_hand_set_block_is_saved_and_cleared()
    {
        var task = new TaskItem("Wait for the vendor", string.Empty, EntryType.Task);
        task.SetBlockedSince(new DateOnly(2026, 10, 5));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(new DateOnly(2026, 10, 5), loaded.BlockedSince);

        loaded.SetBlockedSince(null);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);

        Assert.Null((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.BlockedSince);
    }

    /// <summary>The agenda time is saved beside the My Day date it borrows its
    /// date from, and taking the task out of My Day clears it in the row too.</summary>
    [Fact]
    public async Task An_agenda_time_is_saved_and_cleared_with_my_day()
    {
        var task = new TaskItem("Standup", string.Empty, EntryType.Task);
        task.SetInMyDayOn(new DateOnly(2026, 10, 7));
        task.SetAgendaTime(new AgendaTime(new TimeOnly(10, 45), 45));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(new AgendaTime(new TimeOnly(10, 45), 45), loaded.AgendaTime);

        loaded.SetInMyDayOn(null);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);

        Assert.Null((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.AgendaTime);
    }

    /// <summary>
    /// The attachment is the one field the sync payload and the entry grammar both
    /// carry that this store once did not, so a task with a folder attached lost it
    /// on the first save — silently, because nothing threw. The path comes back
    /// verbatim: the record is a pointer, and rewriting a pointer is the store
    /// deciding where somebody's files are.
    /// </summary>
    [Fact]
    public async Task An_attachment_round_trips()
    {
        var task = new TaskItem("Sort the tax folder", string.Empty, EntryType.Task);
        task.SetAttachment(new Attachment(@"D:\Documents\Tax\2026"));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(new Attachment(@"D:\Documents\Tax\2026"), loaded.Attachment);
    }

    /// <summary>Detaching is a write like any other: the next save has to clear
    /// the column, not leave the old path behind under a task that no longer
    /// points at it.</summary>
    [Fact]
    public async Task Clearing_an_attachment_survives_the_next_save()
    {
        var task = new TaskItem("Sort the tax folder", string.Empty, EntryType.Task);
        task.SetAttachment(new Attachment("archive.zip"));
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.SetAttachment(null);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Null(loaded.Attachment);
    }

    /// <summary>
    /// A reminder is wall-clock intent: 09:00 means 09:00 wherever the person is.
    /// Storing an offset would move it, so the value must come back
    /// <see cref="DateTimeKind.Unspecified"/> rather than Utc or Local.
    /// </summary>
    [Fact]
    public async Task A_reminder_comes_back_without_a_timezone()
    {
        var task = new TaskItem("Stand-up", string.Empty, EntryType.Task);
        task.SetReminder(new DateTime(2026, 8, 21, 9, 15, 0, DateTimeKind.Unspecified));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(DateTimeKind.Unspecified, loaded.RemindAt!.Value.Kind);
        Assert.Equal(new DateTime(2026, 8, 21, 9, 15, 0), loaded.RemindAt);
    }

    /// <summary>Every-weekday is the one weekday-restricted repeat the grammar can
    /// spell, and it survives.</summary>
    [Fact]
    public async Task An_every_weekday_repeat_round_trips()
    {
        var weekdays = new Recurrence(
            1,
            RecurrenceUnit.Week,
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]);

        var task = new TaskItem("Stand-up", string.Empty, EntryType.Task);
        task.SetRecurrence(weekdays);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(weekdays, loaded.Recurrence);
    }

    /// <summary>
    /// A weekday set the grammar has no spelling for keeps its interval and loses
    /// its days.
    /// <para>
    /// Documented rather than fixed, and deliberately so. The repeat is stored as
    /// the same <c>repeat:</c> token <see cref="EntryTextParser"/> writes on the
    /// metadata line, which "has exactly one spelling for a weekday-restricted
    /// repeat, and it is Monday-to-Friday" — every other set is unwritable there
    /// too. A database that held Tuesday-and-Thursday would be a database holding
    /// a repeat the text cannot express, so the next time the metadata line was
    /// rewritten it would vanish anyway. Two stores that disagree is worse than
    /// one that is honestly narrow, and the grammar is the published language.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_weekday_set_the_grammar_cannot_spell_falls_back_to_its_interval()
    {
        var task = new TaskItem("Water the plants", string.Empty, EntryType.Task);
        task.SetRecurrence(new Recurrence(1, RecurrenceUnit.Week, [DayOfWeek.Tuesday, DayOfWeek.Thursday]));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(new Recurrence(1, RecurrenceUnit.Week), loaded.Recurrence);
    }

    [Fact]
    public async Task The_recurrence_provenance_id_round_trips()
    {
        var source = Guid.NewGuid();
        var task = new TaskItem(
            Guid.NewGuid(),
            "Next occurrence",
            string.Empty,
            EntryType.Task,
            EntryStatus.Ready,
            Priority.Medium,
            repoIds: null,
            tags: null,
            sourceInboxId: "inbox-7",
            createdAt: DateTimeOffset.UtcNow,
            recurrenceSourceId: source);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(source, loaded.RecurrenceSourceId);
        Assert.Equal("inbox-7", loaded.SourceInboxId);
    }

    [Fact]
    public async Task Saving_the_same_task_twice_updates_it_rather_than_duplicating_it()
    {
        var task = new TaskItem("First title", "First body.", EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.Rename("Second title");
        task.UpdateContent("Second body.");
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var all = await _repository.ListAsync(TestContext.Current.CancellationToken);
        var only = Assert.Single(all);
        Assert.Equal("Second title", only.Title);
        Assert.Equal("Second body.", only.ContentMd);
    }

    [Fact]
    public async Task Listing_puts_hand_ranked_tasks_first_and_falls_back_to_newest()
    {
        var ranked = new TaskItem("Ranked second", string.Empty, EntryType.Task);
        ranked.SetOrder(2);
        var rankedFirst = new TaskItem("Ranked first", string.Empty, EntryType.Task);
        rankedFirst.SetOrder(1);

        // Two that nobody ranked: they share rank 0, so recency decides.
        var older = Rehydrate("Older", DateTimeOffset.UtcNow.AddDays(-2));
        var newer = Rehydrate("Newer", DateTimeOffset.UtcNow.AddDays(-1));

        foreach (var task in new[] { ranked, older, rankedFirst, newer })
        {
            await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        }

        Assert.Equal(
            ["Newer", "Older", "Ranked first", "Ranked second"],
            (await _repository.ListAsync(TestContext.Current.CancellationToken)).Select(task => task.Title));
    }

    [Fact]
    public async Task Listing_returns_whole_aggregates_including_their_steps()
    {
        var task = new TaskItem("Has steps", "Body.", EntryType.Task);
        task.AddSubItem("A step");
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var only = Assert.Single(await _repository.ListAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Body.", only.ContentMd);
        Assert.Equal("A step", Assert.Single(only.SubItems).Title);
    }

    [Fact]
    public async Task Getting_a_task_that_is_not_there_is_not_an_error()
    {
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Deleting is saving a tombstone, and both reads have to hide what it marks.
    /// This is the half the app sees, and it has to look exactly like the removal
    /// it replaced.
    /// </summary>
    [Fact]
    public async Task A_tombstoned_task_is_gone_to_every_read()
    {
        var task = new TaskItem("Delete me", string.Empty, EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.MarkDeleted();
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        Assert.Null(await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken));
        Assert.Empty(await _repository.ListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The count is the length of the list, tombstones left out the same
    /// way — appending at "the end of the backlog" must not count a deleted task
    /// the list no longer shows.</summary>
    [Fact]
    public async Task The_count_is_the_live_tasks_and_skips_a_tombstone()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(0, await _repository.CountAsync(token));

        var kept = new TaskItem("Keep me", string.Empty, EntryType.Task);
        var deleted = new TaskItem("Delete me", string.Empty, EntryType.Task);
        await _repository.SaveAsync(kept, token);
        await _repository.SaveAsync(deleted, token);

        deleted.MarkDeleted();
        await _repository.SaveAsync(deleted, token);

        Assert.Equal(1, await _repository.CountAsync(token));
        Assert.Equal((await _repository.ListAsync(token)).Count, await _repository.CountAsync(token));
    }

    /// <summary>
    /// And the other half: the row is still there. That is the whole point of a
    /// tombstone — a task that is simply gone from this machine is
    /// indistinguishable from one the other machine has never seen, so the
    /// deletion would be undone by the next reconciliation. Asserted against the
    /// file with raw SQL, because every read through the port is supposed to be
    /// unable to see it.
    /// </summary>
    [Fact]
    public async Task A_tombstoned_task_keeps_its_row_and_its_stamp()
    {
        var task = new TaskItem("Delete me", string.Empty, EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.MarkDeleted();
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var (rows, deletedAt) = await ReadTombstoneAsync(task.Id);

        Assert.Equal(1, rows);
        Assert.NotNull(deletedAt);
        Assert.Equal(
            task.DeletedAt!.Value,
            DateTimeOffset.Parse(
                deletedAt!,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind));
    }

    /// <summary>
    /// The one read that sees a tombstone. Reconciling with the person's other
    /// machine is the one caller that has to tell "deleted here" from "never seen
    /// here": <see cref="SqliteTaskRepository.GetAsync"/> answers null to both,
    /// and a merge that believed it would take a stale inbound live document and
    /// resurrect a task somebody deleted.
    /// </summary>
    [Fact]
    public async Task A_tombstoned_task_is_still_there_for_the_read_that_reconciles()
    {
        var task = new TaskItem("Delete me", string.Empty, EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.MarkDeleted();
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        Assert.Null(await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken));

        var tombstoned = await _repository.GetIncludingDeletedAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(tombstoned);
        Assert.Equal(task.Id, tombstoned.Id);
        Assert.Equal(task.DeletedAt, tombstoned.DeletedAt);
    }

    /// <summary>A live task reads the same through both, so the reconciling read
    /// is a widening of the ordinary one rather than a second answer to the same
    /// question.</summary>
    [Fact]
    public async Task A_live_task_reads_the_same_through_both_gets()
    {
        var task = new TaskItem("Still here", "Body.", EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var ordinary = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);
        var reconciling = await _repository.GetIncludingDeletedAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(ordinary);
        Assert.NotNull(reconciling);
        Assert.Equal(ordinary.Title, reconciling.Title);
        Assert.Null(reconciling.DeletedAt);
    }

    [Fact]
    public async Task Reconciling_a_task_that_was_never_here_is_not_an_error()
    {
        Assert.Null(await _repository.GetIncludingDeletedAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The sync read shows a tombstone that the ordinary list hides. That
    /// difference is the whole reason it exists: a deletion travels as a
    /// tombstone or it does not travel at all, and a push selecting through the
    /// ordinary list would leave the person's other machine holding a task they
    /// deleted here.
    /// </summary>
    [Fact]
    public async Task The_sync_read_sees_a_tombstone_the_ordinary_list_hides()
    {
        await _repository.SaveAsync(Stamped("Still here", Noon), TestContext.Current.CancellationToken);
        await _repository.SaveAsync(
            Stamped("Deleted here", Noon.AddHours(1), deletedAt: Noon.AddHours(1)),
            TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Still here"],
            (await _repository.ListAsync(TestContext.Current.CancellationToken)).Select(task => task.Title));

        var changed = await _repository.ListChangedSinceAsync(
            Noon.AddHours(-1),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Still here", "Deleted here"], changed.Select(task => task.Title));
        Assert.Equal(Noon.AddHours(1), Assert.Single(changed, task => task.DeletedAt is not null).DeletedAt);
    }

    /// <summary>
    /// The bound is strictly later, not "at or later". A task stamped exactly at
    /// the watermark is one the last push had accepted; including it would make
    /// every run re-send its own final item for the life of the device, and the
    /// watermark would never move past it.
    /// </summary>
    [Fact]
    public async Task The_sync_read_leaves_out_a_task_stamped_exactly_at_the_bound()
    {
        await _repository.SaveAsync(Stamped("Already accepted", Noon), TestContext.Current.CancellationToken);

        Assert.Empty(await _repository.ListChangedSinceAsync(Noon, TestContext.Current.CancellationToken));
        Assert.Single(await _repository.ListChangedSinceAsync(
            Noon.AddTicks(-1),
            TestContext.Current.CancellationToken));
    }

    /// <summary>Oldest first, whatever order the rows were written in. The caller
    /// advances its watermark to the last item of each batch it gets accepted, so
    /// any other order would have it claim to have sent work it had not.</summary>
    [Fact]
    public async Task The_sync_read_hands_changes_back_oldest_first()
    {
        foreach (var task in new[]
        {
            Stamped("Third", Noon.AddHours(3)),
            Stamped("First", Noon.AddHours(1)),
            Stamped("Second", Noon.AddHours(2))
        })
        {
            await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        }

        var changed = await _repository.ListChangedSinceAsync(Noon, TestContext.Current.CancellationToken);

        Assert.Equal(["First", "Second", "Third"], changed.Select(task => task.Title));
    }

    /// <summary>Deleting the same task twice keeps the first instant. The second
    /// call says nothing new, and moving the stamp would quietly extend the
    /// tombstone's life past the retention its first deletion started.</summary>
    [Fact]
    public async Task Deleting_an_already_deleted_task_does_not_move_the_tombstone()
    {
        var task = new TaskItem("Delete me", string.Empty, EntryType.Task);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        task.MarkDeleted();
        var first = task.DeletedAt;

        task.MarkDeleted();

        Assert.Equal(first, task.DeletedAt);
    }

    /// <summary>
    /// The store survives the process that wrote it. This is the claim the whole
    /// change rests on, so it is asserted through a second repository over the
    /// same folder rather than through the one that did the writing.
    /// </summary>
    [Fact]
    public async Task A_task_survives_a_new_repository_over_the_same_folder()
    {
        var task = new TaskItem("Outlives the session", "Body.", EntryType.Task);
        task.AddSubItem("A step");
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var reopened = new SqliteTaskRepository(_root);
        var loaded = await reopened.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Outlives the session", loaded.Title);
        Assert.Equal("A step", Assert.Single(loaded.SubItems).Title);
    }

    /// <summary>A store rooted where nothing exists yet makes what it needs
    /// rather than refusing: a first run is the ordinary case.</summary>
    [Fact]
    public async Task A_root_that_does_not_exist_yet_is_created()
    {
        var nested = Path.Combine(_root, "not", "there", "yet");
        var repository = new SqliteTaskRepository(nested);

        await repository.SaveAsync(new TaskItem("First ever", string.Empty, EntryType.Idea), TestContext.Current.CancellationToken);

        Assert.Single(await repository.ListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The one that matters. A database an earlier build wrote — before the effort
    /// column existed — still opens, upgrades itself, and reads. There is no
    /// migration framework here on purpose, so <c>OpenAsync</c> brings the column
    /// in with an additive <c>ALTER</c> once <c>PRAGMA table_info</c> shows it
    /// absent, and a row written under the old schema reads back with a null
    /// estimate because the column it never had is null for it.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_effort_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 8, 20, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);
        var path = _repository.DatabasePath;

        // Hand-build the pre-effort schema and a row in it, through no code path
        // that knows the column was ever added.
        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]'
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before effort existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        // Release the seed connection's handle on the file before the repository
        // opens over it.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        // Opening over that file must not throw, and the old row reads back with no
        // estimate — the additive column defaults to null for a row that predates
        // it.
        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before effort existed", loaded.Title);
        Assert.Null(loaded.Effort);

        // The same for the tick, added later still: a row from before it reads as
        // unticked, whatever its status says.
        Assert.Null(loaded.CompletedOn);

        // And the upgraded columns are writable: a fresh estimate and a tick save
        // and read.
        loaded.SetEffort(5);
        loaded.SetCompletedOn(new DateOnly(2026, 9, 22));
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        var again = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(5, again!.Effort);
        Assert.Equal(new DateOnly(2026, 9, 22), again.CompletedOn);
    }

    /// <summary>
    /// The same contract for the attachment column, which arrived later than the
    /// effort one and so has a wider population of databases that predate it:
    /// a file written by any build up to then opens, reads its rows with nothing
    /// attached, and takes an attachment on the next save.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_attachment_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);
        var path = _repository.DatabasePath;

        // The schema exactly as the build before this column created it — every
        // column up to and including the stamps, and not this one.
        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL,
                    updated_at TEXT NULL, deleted_at TEXT NULL
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before attachments existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before attachments existed", loaded.Title);
        Assert.Null(loaded.Attachment);

        loaded.SetAttachment(new Attachment("notes/"));
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        var again = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(new Attachment("notes/"), again!.Attachment);
    }

    /// <summary>
    /// The same contract for the Devbook references column, the latest of them: a
    /// file written by the build before it — every column up to and including
    /// <c>started_on</c> — opens, reads its rows with no references, and takes them
    /// on the next save.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_devbook_references_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL,
                    updated_at TEXT NULL, deleted_at TEXT NULL, attachment_path TEXT NULL,
                    completed_on TEXT NULL, started_on TEXT NULL
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at, $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before Devbook references existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before Devbook references existed", loaded.Title);
        Assert.Empty(loaded.DevbookReferences);
        // Nor a source reference: the column arrived later still, and a row from
        // before it is the local task it always was.
        Assert.Null(loaded.SourceRef);

        loaded.SetDevbookReferences([".devbook/domain/tasks/domain.md#task"]);
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        var again = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal([".devbook/domain/tasks/domain.md#task"], again!.DevbookReferences);
    }

    /// <summary>
    /// The same contract for the <c>blocked_since</c> column, the latest of them: a
    /// file written by the build before it — every column up to and including
    /// <c>devbook_refs</c> — opens, reads its rows as not marked blocked, and takes
    /// a mark on the next save.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_blocked_since_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL,
                    updated_at TEXT NULL, deleted_at TEXT NULL, attachment_path TEXT NULL,
                    completed_on TEXT NULL, started_on TEXT NULL, devbook_refs TEXT NOT NULL DEFAULT '[]'
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at, $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before hand-set blocks existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before hand-set blocks existed", loaded.Title);
        Assert.Null(loaded.BlockedSince);

        loaded.SetBlockedSince(new DateOnly(2026, 10, 5));
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        var again = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(new DateOnly(2026, 10, 5), again!.BlockedSince);
    }

    /// <summary>The notification whose answer filed a follow-up is provenance with a
    /// column of its own, read and written the way <c>recurrence_source_id</c> is.</summary>
    [Fact]
    public async Task The_notification_a_follow_up_was_filed_from_comes_back()
    {
        var notification = Guid.NewGuid();
        var task = new TaskItem(
            Guid.NewGuid(),
            "Follow-up: Show the empty state",
            "Add the screenshot",
            EntryType.Prompt,
            EntryStatus.Ready,
            Priority.Medium,
            repoIds: null,
            tags: ["+notifications"],
            sourceInboxId: null,
            createdAt: DateTimeOffset.UtcNow,
            sourceNotificationId: notification);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(notification, loaded.SourceNotificationId);
    }

    /// <summary>
    /// The additive contract for <c>source_notification_id</c>: a file written by the
    /// build before it — every column up to and including <c>planned_hours</c> — opens,
    /// reads its rows as filed from no answer, and keeps one written on the next save.
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_source_notification_id_column_still_opens_and_reads()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL,
                    updated_at TEXT NULL, deleted_at TEXT NULL, attachment_path TEXT NULL,
                    completed_on TEXT NULL, started_on TEXT NULL, devbook_refs TEXT NOT NULL DEFAULT '[]',
                    blocked_since TEXT NULL, source_ref TEXT NULL, agenda_at TEXT NULL,
                    agenda_minutes INTEGER NULL, planned_hours TEXT NOT NULL DEFAULT '[]'
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at)
                VALUES ($id, $title, 'prompt', 'ready', 'medium', $created_at, $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before follow-ups were filed from answers");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before follow-ups were filed from answers", loaded.Title);
        Assert.Null(loaded.SourceNotificationId);

        var notification = Guid.NewGuid();
        var filed = new TaskItem(
            Guid.NewGuid(), "Follow-up", string.Empty, EntryType.Prompt, EntryStatus.Ready, Priority.Medium,
            repoIds: null, tags: null, sourceInboxId: null, createdAt: DateTimeOffset.UtcNow,
            sourceNotificationId: notification);
        await _repository.SaveAsync(filed, TestContext.Current.CancellationToken);

        Assert.Equal(notification, (await _repository.GetAsync(filed.Id, TestContext.Current.CancellationToken))!.SourceNotificationId);
    }

    /// <summary>
    /// A row written when <c>follow_up</c> was still a type reads back as a task
    /// rather than throwing. <c>ParseType</c> no longer knows the word, so a file
    /// carrying it would fail every read of that row — which is a person's entry
    /// lost to a vocabulary change. Opening normalizes the retired value away
    /// instead, once, in place. Once a file is stamped the setup does not run
    /// again, so the row stands for a file last set up before the stamp existed —
    /// one that carries none. (A build that old writing into a file this one has
    /// already stamped would leave its row unfixed; local ADR 0086 §4 records that.)
    /// </summary>
    [Fact]
    public async Task A_row_written_with_the_retired_follow_up_type_reads_back_as_a_task()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 8, 20, 9, 0, 0, TimeSpan.Zero);

        // The table has to exist before the raw insert can put a retired value in
        // it, and the repository's own open is what creates it.
        await _repository.SaveAsync(Rehydrate("Something else entirely", createdAt), TestContext.Current.CancellationToken);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at)
                VALUES ($id, $title, 'follow_up', 'ready', 'medium', $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Rework the onboarding email");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await ForgetSchemaStampAsync();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Rework the onboarding email", loaded.Title);
        Assert.Equal(EntryType.Task, loaded.Type);
    }

    /// <summary>
    /// A Done entry from before the tick split reads back ticked, on the day it
    /// last changed — and only that one. A Done entry changed since the split's
    /// bound is left as it is, because unticked is by then something a person may
    /// have chosen, and a tombstone is not touched at all. The stamp is not moved,
    /// so the seed is not a sync edit. The rows stand for a file last set up
    /// before the seed existed, so it carries no schema stamp.
    /// </summary>
    [Fact]
    public async Task A_done_entry_from_before_the_tick_split_reads_back_ticked()
    {
        var before = Guid.NewGuid();
        var after = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var open = Guid.NewGuid();

        // The table has to exist before the raw inserts, and the repository's own
        // open is what creates it.
        await _repository.SaveAsync(Rehydrate("Something else entirely", Noon), TestContext.Current.CancellationToken);

        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            async Task InsertAsync(Guid id, string status, string updatedAt, string? deletedAt)
            {
                await using var insert = seed.CreateCommand();
                insert.CommandText = """
                    INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at, deleted_at)
                    VALUES ($id, 'Entry', 'task', $status, 'medium', '2026-09-01T09:00:00.0000000+00:00', $updated_at, $deleted_at);
                    """;
                insert.Parameters.AddWithValue("$id", id.ToString());
                insert.Parameters.AddWithValue("$status", status);
                insert.Parameters.AddWithValue("$updated_at", updatedAt);
                insert.Parameters.AddWithValue("$deleted_at", (object?)deletedAt ?? DBNull.Value);
                await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            await InsertAsync(before, "done", "2026-09-20T15:30:00.0000000+00:00", null);
            await InsertAsync(after, "done", "2026-09-26T08:00:00.0000000+00:00", null);
            await InsertAsync(deleted, "done", "2026-09-20T15:30:00.0000000+00:00", "2026-09-20T15:30:00.0000000+00:00");
            await InsertAsync(open, "in_progress", "2026-09-20T15:30:00.0000000+00:00", null);
        }

        await ForgetSchemaStampAsync();

        var ticked = await _repository.GetAsync(before, TestContext.Current.CancellationToken);

        Assert.Equal(new DateOnly(2026, 9, 20), ticked!.CompletedOn);
        Assert.Equal(new DateTimeOffset(2026, 9, 20, 15, 30, 0, TimeSpan.Zero), ticked.UpdatedAt);

        Assert.Null((await _repository.GetAsync(after, TestContext.Current.CancellationToken))!.CompletedOn);
        Assert.Null((await _repository.GetIncludingDeletedAsync(deleted, TestContext.Current.CancellationToken))!.CompletedOn);
        Assert.Null((await _repository.GetAsync(open, TestContext.Current.CancellationToken))!.CompletedOn);
    }

    /// <summary>
    /// A Done entry saved unticked now stays unticked. The seed's bound is in the
    /// past for every build that carries it, so nothing this build writes can fall
    /// inside it — a bound still ahead of the clock would tick the entry on the
    /// next open and overrule the person who left it unticked.
    /// </summary>
    [Fact]
    public async Task A_done_entry_saved_unticked_now_stays_unticked()
    {
        var task = new TaskItem("Ship it", "Body.", EntryType.Task);
        task.OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        Assert.Null((await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken))!.CompletedOn);
    }

    /// <summary>
    /// The assertion the whole sync design rests on, and the one a test over the
    /// aggregate structurally cannot make.
    /// <para>
    /// Rehydration has no load-only path: <c>Read</c> replays a stored task
    /// through the ordinary command-side setters, and every one of those restamps
    /// <c>UpdatedAt</c> to now. So a read that ended anywhere but
    /// <c>LoadStamps</c> would overwrite the column it had just read, every task
    /// would look as though it had been edited the instant it was loaded, and
    /// last-write-wins would compare load times instead of edit times. A stamp
    /// written far enough in the past that "now" could never be mistaken for it.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Reading_a_task_does_not_restamp_it()
    {
        var createdAt = new DateTimeOffset(2026, 1, 5, 8, 30, 0, TimeSpan.Zero);
        var task = Rehydrate("Written a while ago", createdAt);

        // Give it every field the load path replays through a mutator, so a
        // restamp anywhere in Read has something to fire on.
        task.SetArea("projects");
        task.SetEffort(3);
        task.SetDueOn(new DateOnly(2026, 2, 1));
        task.SetDependsOn(["other"]);
        task.SetAttachment(new Attachment("folder/"));
        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "1", "issue"));
        task.LoadStamps(createdAt, deletedAt: null);

        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(createdAt, loaded.UpdatedAt);
        Assert.Null(loaded.DeletedAt);
    }

    /// <summary>An edit moves the stamp forward, which is the other half of the
    /// same contract: reading must not touch it, and editing must.</summary>
    [Fact]
    public async Task Editing_a_task_moves_its_stamp_past_what_was_stored()
    {
        var createdAt = new DateTimeOffset(2026, 1, 5, 8, 30, 0, TimeSpan.Zero);
        var task = Rehydrate("Edit me", createdAt);
        task.LoadStamps(createdAt, deletedAt: null);
        await _repository.SaveAsync(task, TestContext.Current.CancellationToken);

        var loaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);
        loaded!.Rename("Edited");
        await _repository.SaveAsync(loaded, TestContext.Current.CancellationToken);

        var reloaded = await _repository.GetAsync(task.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(reloaded);
        Assert.True(reloaded.UpdatedAt > createdAt);
    }

    /// <summary>
    /// A database an earlier build wrote — before either stamp column existed —
    /// still opens and reads, and its rows come back stamped with their own
    /// creation time rather than with nothing.
    /// <para>
    /// Left null they would be unusable rather than merely unknown: the sync push
    /// asks for documents changed since a watermark, and <c>null &gt; watermark</c>
    /// is never true, so a row that predates the column would never travel and
    /// would stay invisible to the person's other machine for good. Creation time
    /// is the weakest statement that is actually true of it.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_database_written_before_the_stamp_columns_reads_back_stamped_from_creation()
    {
        var id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 8, 20, 9, 0, 0, TimeSpan.Zero);

        Directory.CreateDirectory(_root);

        // Hand-build the pre-stamp schema and a row in it, through no code path
        // that knows either column was ever added.
        await using (var seed = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString()))
        {
            await seed.OpenAsync(TestContext.Current.CancellationToken);

            await using var create = seed.CreateCommand();
            create.CommandText = """
                CREATE TABLE tasks (
                    id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, content_md TEXT NOT NULL DEFAULT '',
                    type TEXT NOT NULL, status TEXT NOT NULL, priority TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0, area TEXT NULL, created_at TEXT NOT NULL,
                    source_inbox_id TEXT NULL, recurrence_source_id TEXT NULL, due_on TEXT NULL,
                    remind_at TEXT NULL, recurrence TEXT NULL, in_my_day_on TEXT NULL, view TEXT NULL,
                    tags TEXT NOT NULL DEFAULT '[]', repo_ids TEXT NOT NULL DEFAULT '[]',
                    depends_on TEXT NOT NULL DEFAULT '[]', sub_items TEXT NOT NULL DEFAULT '[]',
                    usage_events TEXT NOT NULL DEFAULT '[]', projections TEXT NOT NULL DEFAULT '[]',
                    effort INTEGER NULL, import_plan_id TEXT NULL, import_item_id TEXT NULL
                );
                """;
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            await using var insert = seed.CreateCommand();
            insert.CommandText = """
                INSERT INTO tasks (id, title, type, status, priority, created_at)
                VALUES ($id, $title, 'task', 'ready', 'high', $created_at);
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$title", "Written before the stamps existed");
            insert.Parameters.AddWithValue(
                "$created_at",
                createdAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var loaded = await _repository.GetAsync(id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("Written before the stamps existed", loaded.Title);
        Assert.Equal(createdAt, loaded.UpdatedAt);

        // A row that predates the tombstone column is live, not deleted. Null there
        // is the value rather than a missing one, so the old row needs no seeding
        // and must not read as gone.
        Assert.Null(loaded.DeletedAt);
        Assert.Single(await _repository.ListAsync(TestContext.Current.CancellationToken));

        // And the backfill actually wrote the column rather than the read merely
        // coalescing it, so the very first sync sees a real value.
        var stored = await ReadUpdatedAtAsync(id);
        Assert.NotNull(stored);
        Assert.Equal(
            createdAt,
            DateTimeOffset.Parse(
                stored!,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind));

        // And the file now says so: stamped with this schema, with the sync read's
        // index over a column the old file did not have.
        Assert.Equal(SqliteTaskRepository.Schema.Fingerprint, await ScalarAsync<string>("SELECT fingerprint FROM schema_stamps WHERE owner = 'tasks';"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_tasks_updated';"));
    }

    // --- Schema stamp ------------------------------------------------------

    [Fact]
    public async Task A_fresh_database_is_stamped_and_indexed_for_the_sync_read()
    {
        await _repository.SaveAsync(new TaskItem("First", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        Assert.Equal(SqliteTaskRepository.Schema.Fingerprint, await ScalarAsync<string>("SELECT fingerprint FROM schema_stamps WHERE owner = 'tasks';"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_tasks_updated';"));
    }

    /// <summary>
    /// The point of the stamp: a file already set up is not set up again, so a
    /// read takes no write lock for the seeding <c>UPDATE</c>s. Shown by a row the
    /// setup would rewrite, slipped in behind the stamp — it is still there,
    /// untouched, after another round of operations.
    /// </summary>
    [Fact]
    public async Task An_already_stamped_database_is_not_set_up_again()
    {
        var id = Guid.NewGuid();
        await _repository.SaveAsync(new TaskItem("First", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        await ExecuteAsync($"""
            INSERT INTO tasks (id, title, type, status, priority, created_at)
            VALUES ('{id}', 'Behind the stamp', 'follow_up', 'ready', 'medium', '2026-08-20T09:00:00.0000000+00:00');
            """);

        await _repository.GetAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);
        await _repository.SaveAsync(new TaskItem("Second", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        Assert.Equal("follow_up", await ScalarAsync<string>($"SELECT type FROM tasks WHERE id = '{id}';"));
        Assert.Null(await ReadUpdatedAtAsync(id));
    }

    /// <summary>
    /// The case the old every-open setup was kept for: the file deleted and
    /// created again underneath a running repository. The new file has no stamp,
    /// so the next operation sets it up and goes on working, rather than failing
    /// on a table a cached "already prepared" said was there.
    /// </summary>
    [Fact]
    public async Task A_database_deleted_under_a_running_repository_is_set_up_again()
    {
        await _repository.SaveAsync(new TaskItem("Before", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_repository.DatabasePath + suffix);
        }

        Assert.Empty(await _repository.ListAsync(TestContext.Current.CancellationToken));

        var after = new TaskItem("After", string.Empty, EntryType.Task);
        await _repository.SaveAsync(after, TestContext.Current.CancellationToken);

        Assert.Equal("After", Assert.Single(await _repository.ListAsync(TestContext.Current.CancellationToken)).Title);
        Assert.Equal(SqliteTaskRepository.Schema.Fingerprint, await ScalarAsync<string>("SELECT fingerprint FROM schema_stamps WHERE owner = 'tasks';"));
    }

    // --- Saving several -----------------------------------------------------

    [Fact]
    public async Task Saving_several_writes_every_one_of_them()
    {
        var first = new TaskItem("First", string.Empty, EntryType.Task);
        var second = new TaskItem("Second", string.Empty, EntryType.Task);
        await _repository.SaveAsync(first, TestContext.Current.CancellationToken);

        first.SetOrder(1);
        second.SetOrder(0);
        await _repository.SaveManyAsync([first, second], TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Second", "First"],
            (await _repository.ListAsync(TestContext.Current.CancellationToken)).Select(task => task.Title));
    }

    /// <summary>One transaction: a batch that fails part-way leaves none of it
    /// behind, rather than half a drag's new ranks.</summary>
    [Fact]
    public async Task Saving_several_writes_none_of_them_when_one_fails()
    {
        var first = new TaskItem("First", string.Empty, EntryType.Task);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => _repository.SaveManyAsync([first, null!], TestContext.Current.CancellationToken));

        Assert.Empty(await _repository.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Saving_none_does_not_touch_the_file()
    {
        await _repository.SaveManyAsync([], TestContext.Current.CancellationToken);

        Assert.False(File.Exists(_repository.DatabasePath));
    }

    /// <summary>Removes the schema stamp, so the file reads as one last opened by a
    /// build from before the stamp — the next operation sets it up again.</summary>
    private async Task ForgetSchemaStampAsync()
    {
        await ExecuteAsync("DELETE FROM schema_stamps;");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Reads the tombstone straight out of the file. Every read through
    /// the port hides it, so raw SQL is the only way to assert the row is still
    /// there.</summary>
    private async Task<(int Rows, string? DeletedAt)> ReadTombstoneAsync(Guid id)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*), MAX(deleted_at) FROM tasks WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());

        return (reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1));
    }

    private async Task<string?> ReadUpdatedAtAsync(Guid id)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _repository.DatabasePath }.ToString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM tasks WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : (string)value;
    }

    /// <summary>A task carrying the stamps a test names, loaded the way storage
    /// loads them. Not <c>MarkDeleted</c>, which stamps the wall clock: where a
    /// stamp sits relative to a watermark is what the sync read is asserted
    /// on, and a value nothing chose cannot be placed either side of one.</summary>
    private static TaskItem Stamped(string title, DateTimeOffset updatedAt, DateTimeOffset? deletedAt = null)
    {
        var task = Rehydrate(title, updatedAt);
        task.LoadStamps(updatedAt, deletedAt);

        return task;
    }

    private static TaskItem Rehydrate(string title, DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            title,
            string.Empty,
            EntryType.Task,
            EntryStatus.Draft,
            Priority.Medium,
            repoIds: null,
            tags: null,
            sourceInboxId: null,
            createdAt: createdAt);

    public void Dispose()
    {
        // The connection pool can still hold the file open the instant a test
        // ends, and a temp folder that will not delete is not a failure worth
        // failing a green suite over.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
