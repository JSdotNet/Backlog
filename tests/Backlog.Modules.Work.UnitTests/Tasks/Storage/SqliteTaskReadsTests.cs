using System.Text.Json;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.Modules.Work.Tasks.Storage;

using Microsoft.Data.Sqlite;

using Backlog.Tests;

namespace Backlog.Modules.Work.UnitTests.Tasks.Storage;

/// <summary>
/// The read port answers what the Tasks queries answered when they loaded the aggregate: for the
/// same rows, each read of <see cref="SqliteTaskReads"/> equals the aggregate the repository loads,
/// projected — every field, the sub-item counts and each value the aggregate works out on the way
/// in, rows written by hand included (local ADR 0085 §6).
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteTaskReadsTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-reads-tests");
    private readonly SqliteTaskRepository _repository;
    private readonly SqliteTaskReads _reads;

    public SqliteTaskReadsTests()
    {
        _repository = new SqliteTaskRepository(_temp.Path);
        _reads = new SqliteTaskReads(() => _temp.Path);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_store_reads_as_empty()
    {
        Assert.Empty(await _reads.ListAsync(Cancellation));
        Assert.Equal(0, await _reads.CountAsync(Cancellation));
        Assert.Null(await _reads.GetAsync(Guid.NewGuid(), Cancellation));
        Assert.Null(await _reads.GetVersionAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task The_list_is_the_aggregates_projected_in_rank_order()
    {
        await SeedAsync();

        var expected = (await _repository.ListAsync(Cancellation)).Select(task => task.ToView()).ToList();
        var actual = await _reads.ListAsync(Cancellation);

        Assert.True(expected.Count >= 4);
        Assert.Equal(Serialize(expected), Serialize(actual));
        Assert.Equal(expected.Count, await _reads.CountAsync(Cancellation));
    }

    [Fact]
    public async Task One_task_and_its_version_are_what_the_aggregate_holds()
    {
        var ids = await SeedAsync();

        foreach (var id in ids)
        {
            var task = await _repository.GetAsync(id, Cancellation);

            Assert.Equal(Serialize(task?.ToView()), Serialize(await _reads.GetAsync(id, Cancellation)));
            Assert.Equal(task?.LoadedUpdatedAt, await _reads.GetVersionAsync(id, Cancellation));
        }
    }

    [Fact]
    public async Task The_columns_the_aggregate_works_out_read_as_it_works_them_out()
    {
        await SeedAsync();
        var raw = await InsertHandWrittenRowAsync();

        var task = Assert.IsType<TaskItem>(await _repository.GetAsync(raw, Cancellation));
        var view = Assert.IsType<TaskView>(await _reads.GetAsync(raw, Cancellation));

        Assert.Equal(Serialize(task.ToView()), Serialize(view));

        // What the aggregate makes of each hand-written column.
        Assert.Equal("ops", view.Area);
        Assert.Equal(["a", "b"], view.DependsOn);
        Assert.Equal([".devbook/arc42/x.md#y"], view.DevbookReferences);
        Assert.Equal([new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 2)], view.PlannedHours.Select(block => block.On));
        Assert.Equal(2.5m, view.PlannedHours[0].Hours);
        Assert.Null(view.AgendaTime);
        Assert.Equal("+plan", view.ImportPlanId);
        Assert.Null(view.ImportItemId);
        Assert.Equal(DateTimeKind.Unspecified, view.RemindAt!.Value.Kind);
        Assert.Equal((3, 2), (view.TotalSubItems, view.CompletedSubItems));
        Assert.Equal("inbox-7", view.SourceInboxId);
        Assert.Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"), view.SourceNotificationId);
    }

    [Fact]
    public async Task A_row_from_before_updated_at_has_its_creation_as_its_version()
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            "INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at) VALUES ($id, 'Old', 'task', 'ready', 'medium', '2026-01-02T03:04:05.0000000+00:00', NULL);",
            ("$id", id.ToString()));

        var task = await _repository.GetAsync(id, Cancellation);

        Assert.NotNull(task?.LoadedUpdatedAt);
        Assert.Equal(task.LoadedUpdatedAt, await _reads.GetVersionAsync(id, Cancellation));
    }

    [Fact]
    public async Task A_stamp_that_would_not_write_back_the_same_is_no_version()
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            "INSERT INTO tasks (id, title, type, status, priority, created_at, updated_at) VALUES ($id, 'Hand', 'task', 'ready', 'medium', '2026-01-02T03:04:05.0000000+00:00', '2026-01-02 03:04:05Z');",
            ("$id", id.ToString()));

        Assert.Null((await _repository.GetAsync(id, Cancellation))?.LoadedUpdatedAt);
        Assert.Null(await _reads.GetVersionAsync(id, Cancellation));
    }

    [Fact]
    public async Task A_tombstone_is_neither_listed_counted_nor_read()
    {
        var ids = await SeedAsync();
        var deleted = await _repository.GetAsync(ids[0], Cancellation);
        deleted!.MarkDeleted();
        await _repository.SaveAsync(deleted, Cancellation);

        Assert.DoesNotContain(await _reads.ListAsync(Cancellation), view => view.Id == ids[0]);
        Assert.Equal((await _repository.ListAsync(Cancellation)).Count, await _reads.CountAsync(Cancellation));
        Assert.Null(await _reads.GetAsync(ids[0], Cancellation));
        Assert.Null(await _reads.GetVersionAsync(ids[0], Cancellation));
    }

    [Fact]
    public async Task The_linked_rows_are_every_live_task_as_the_aggregate_holds_it()
    {
        await SeedAsync();
        await InsertHandWrittenRowAsync();

        var expected = (await _repository.ListAsync(Cancellation))
            .Select(task => new ListDisconnectedSources.Row(task.Id, task.Status, task.SourceRef, task.UpdatedAt, [.. task.DependsOn]));

        Assert.Equal(Serialize(expected), Serialize(await _reads.ListLinkedAsync(Cancellation)));
    }

    [Fact]
    public async Task The_deleted_linked_rows_are_the_tombstones_that_name_a_source_oldest_deletion_first()
    {
        var ids = await SeedAsync();
        foreach (var id in ids)
        {
            var task = await _repository.GetAsync(id, Cancellation);
            task!.MarkDeleted();
            await _repository.SaveAsync(task, Cancellation);
        }

        var expected = (await _repository.ListDeletedAsync(Cancellation))
            .Where(task => task.SourceRef is not null)
            .Select(task => new ListDeletedLinkedSources.Row(task.SourceRef!, task.UpdatedAt))
            .ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(Serialize(expected), Serialize(await _reads.ListDeletedLinkedAsync(Cancellation)));
    }

    [Theory]
    [InlineData("UPDATE tasks SET title = '  ' WHERE id = $id;")]
    [InlineData("UPDATE tasks SET sub_items = '[{\"Id\":\"not-a-guid\",\"Title\":\"a\",\"Status\":\"done\",\"Order\":0}]' WHERE id = $id;")]
    [InlineData("UPDATE tasks SET sub_items = '[{\"Id\":\"00000000-0000-0000-0000-000000000001\",\"Title\":\" \",\"Status\":\"done\",\"Order\":0}]' WHERE id = $id;")]
    [InlineData("UPDATE tasks SET effort = -1 WHERE id = $id;")]
    public async Task A_row_the_aggregate_refuses_fails_the_full_reads_as_it_fails_the_repository(string edit)
    {
        var ids = await SeedAsync();
        await ExecuteAsync(edit, ("$id", ids[2].ToString()));

        await Assert.ThrowsAnyAsync<Exception>(() => _repository.GetAsync(ids[2], Cancellation));
        await Assert.ThrowsAnyAsync<Exception>(() => _reads.GetAsync(ids[2], Cancellation));
        await Assert.ThrowsAnyAsync<Exception>(() => _repository.ListAsync(Cancellation));
        await Assert.ThrowsAnyAsync<Exception>(() => _reads.ListAsync(Cancellation));
    }

    [Fact]
    public async Task The_reads_follow_the_root_as_it_moves()
    {
        using var other = new TemporaryDirectory("backlog-sqlite-reads-moved");
        var root = _temp.Path;
        var reads = new SqliteTaskReads(() => root);
        await new SqliteTaskRepository(other.Path).SaveAsync(new TaskItem("Elsewhere", string.Empty, EntryType.Task), Cancellation);

        Assert.Empty(await reads.ListAsync(Cancellation));

        root = other.Path;

        Assert.Equal("Elsewhere", Assert.Single(await reads.ListAsync(Cancellation)).Title);
    }

    /// <summary>Four tasks that between them fill every column a <see cref="TaskView"/> holds but the
    /// two sources a capture stamps, which <see cref="InsertHandWrittenRowAsync"/> fills.</summary>
    private async Task<List<Guid>> SeedAsync()
    {
        var full = new TaskItem("Ship it", "# Ship it\n\nBody.\n", EntryType.Task, Priority.High, ["JSdotNet/Backlog"], ["ship", "q3"]);
        full.SetArea("repos");
        full.SetOrder(2);
        full.OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 9, 1));
        full.SetEffort(5);
        var step = full.AddSubItem("First", "notes");
        full.AddSubItem("Second");
        full.SetSubItemStatus(step.Id, SubItemStatus.Done);
        full.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));
        full.SetDueOn(new DateOnly(2026, 9, 30));
        full.SetReminder(new DateTime(2026, 9, 29, 9, 0, 0, DateTimeKind.Unspecified));
        full.SetInMyDayOn(new DateOnly(2026, 9, 7));
        full.SetAgendaTime(AgendaTime.FromWire("09:30", 45));
        full.SetCompletedOn(new DateOnly(2026, 9, 8));
        full.SetBlockedSince(new DateOnly(2026, 9, 3));
        full.SetWaitingFor(WaitingFor.From("Sam", new DateOnly(2026, 9, 10)));
        full.SetView(EntryView.Notes);
        full.SetAttachment(Attachment.From(@"C:\work\notes.md"));
        full.SetImportPlanId("+plan");
        full.SetImportItemId("step-1");
        full.SetDevbookReferences([".devbook/arc42/adr/0085.md#6", ".devbook/domain/work/context.md"]);
        full.SetPlannedHours([PlannedHoursBlock.Create(new DateOnly(2026, 9, 7), 1.5m), PlannedHoursBlock.Create(new DateOnly(2026, 9, 8), 2m)]);
        full.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_1", "https://example.test/1", "#1", "sam", "OPEN", new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), ["bug"]));

        var waiting = new TaskItem("Waits", string.Empty, EntryType.Prompt);
        waiting.SetDependsOn([full.Id.ToString()]);
        waiting.SetRecurrence(EntryTextParser.ParseRepeat("weekly"));
        waiting.SetSourceRef(new SourceRef("jira", "OPS", "OPS-1", "https://example.test/2", "OPS-1", null, "To Do", new DateTimeOffset(2026, 9, 2, 0, 0, 0, TimeSpan.Zero), null));

        var plain = new TaskItem("Plain", string.Empty, EntryType.Idea);
        var ranked = new TaskItem("Ranked first", string.Empty, EntryType.Task);
        ranked.SetOrder(-1);

        await _repository.SaveManyAsync([full, waiting, plain, ranked], Cancellation);

        return [full.Id, waiting.Id, plain.Id, ranked.Id];
    }

    /// <summary>A row written by hand, with every value the aggregate normalises as it loads one.</summary>
    private async Task<Guid> InsertHandWrittenRowAsync()
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            """
            INSERT INTO tasks (id, title, content_md, type, status, priority, sort_order, area, created_at, updated_at,
                remind_at, in_my_day_on, agenda_at, agenda_minutes, depends_on, devbook_refs, planned_hours,
                import_plan_id, import_item_id, sub_items, source_inbox_id, source_notification_id)
            VALUES ($id, 'By hand', '', 'task', 'ready', 'low', 7, '  ops  ', '2026-01-02T03:04:05.0000000+00:00',
                '2026-02-03T04:05:06.0000000+00:00', '2026-09-29T09:00:00Z', NULL, '10:00', 30,
                '[" a ", "", "a", "b"]', '[".devbook/arc42/x.md#y", "not a reference", ".devbook/arc42/x.md#y"]',
                '[{"On":"2026-09-02","Hours":1},{"On":"2026-09-01","Hours":9},{"On":"2026-09-01","Hours":2.4},{"On":"2026-09-03","Hours":0}]',
                ' +plan ', '   ',
                '[{"Id":"00000000-0000-0000-0000-000000000001","Title":"a","Status":"done","Order":0},{"Id":"00000000-0000-0000-0000-000000000002","Title":"b","Status":"Done","Order":1},{"Id":"00000000-0000-0000-0000-000000000003","Title":"c","Status":"pending","Order":2}]',
                'inbox-7', '11111111-2222-3333-4444-555555555555');
            """,
            ("$id", id.ToString()));
        return id;
    }

    private async Task ExecuteAsync(string sql, params (string Name, string Value)[] parameters)
    {
        // Through the repository first, so the table exists on a fresh file.
        _ = await _repository.CountAsync(Cancellation);

        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(_repository.DatabasePath));
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
