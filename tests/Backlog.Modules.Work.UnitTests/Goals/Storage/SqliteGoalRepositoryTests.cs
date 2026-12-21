using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.UnitTests.Plans.Storage;
using Backlog.Modules.Work.UnitTests.Storage;
using Backlog.Modules.Work.UnitTests.Tasks.Storage;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals.Storage;

/// <summary>
/// The stored goals: one row per goal in <c>work_goal</c>, the whole goal as one
/// document, which is also the <c>goal</c> document that travels. What goes in comes back
/// out unchanged, a deleted goal leaves a tombstone that travels, and a row that will not
/// parse is skipped rather than failing the read.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteGoalRepositoryTests : IDisposable
{
    private static readonly DateOnly Due = new(2026, 10, 31);
    private static readonly DateOnly Today = new(2026, 10, 17);

    private readonly TemporaryDirectory _temp = new("goal-tests");
    private readonly TemporaryDirectory _otherTemp = new("goal-tests");
    private readonly string _dir;
    private readonly string _other;
    private readonly SqliteGoalRepository _repository;

    public SqliteGoalRepositoryTests()
    {
        _dir = _temp.Path;
        _other = _otherTemp.Path;
        _repository = new SqliteGoalRepository(_dir);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Goal Goal(string title = "Customers get paid faster", DateTimeOffset? createdAt = null)
    {
        return Modules.Work.Goals.Domain.Goal.Restore(
            new GoalId(Guid.NewGuid()),
            title,
            "Invoices settle in a day",
            Due,
            [
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan("+bank-integration", Today).Value).Value,
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForTask(Guid.NewGuid(), Today).Value).Value,
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("JSdotNet/Backlog", 1352, Today.AddDays(1)).Value).Value,
            ],
            createdAt);
    }

    [Fact]
    public async Task A_first_run_has_no_goal()
    {
        Assert.Empty(await _repository.ListAsync(Cancellation));
        Assert.Null(await _repository.GetAsync(new GoalId(Guid.NewGuid()), Cancellation));
        Assert.Empty(await _repository.ReadAllAsync(Cancellation));
    }

    /// <summary>A save is stamped from the injected clock (app-defaults ADR 0006).</summary>
    [Fact]
    public async Task A_save_stamps_the_goal_from_the_injected_clock()
    {
        var saved = new DateTimeOffset(2026, 10, 17, 9, 30, 0, TimeSpan.Zero);
        var repository = new SqliteGoalRepository(_dir, new FakeTimeProvider(saved));
        var goal = Goal();

        await repository.SaveAsync(goal, goal.Version, Cancellation);

        Assert.Equal(saved, (await repository.ReadAsync(goal.Id.Value, Cancellation))!.UpdatedAt);
    }

    [Fact]
    public async Task A_goal_with_its_attachments_round_trips_unchanged()
    {
        var goal = Goal(createdAt: new DateTimeOffset(2026, 10, 17, 8, 0, 0, TimeSpan.Zero));

        await _repository.SaveAsync(goal, goal.Version, Cancellation);
        var loaded = await _repository.GetAsync(goal.Id, Cancellation);

        Assert.NotNull(loaded);
        Assert.Equal(goal.Title, loaded.Title);
        Assert.Equal(goal.Outcome, loaded.Outcome);
        Assert.Equal(goal.DueDate, loaded.DueDate);
        Assert.Equal(goal.CreatedAt, loaded.CreatedAt);
        Assert.Equal(goal.Attachments, loaded.Attachments);
        Assert.Equal(goal.Attachments.Select(a => a.AttachedOn), loaded.Attachments.Select(a => a.AttachedOn));
    }

    [Fact]
    public async Task Goals_list_in_the_order_they_were_set_and_a_save_replaces_the_row()
    {
        var first = Goal("First");
        var second = Goal("Second");

        await _repository.SaveAsync(first, first.Version, Cancellation);
        await _repository.SaveAsync(second, second.Version, Cancellation);
        first = Renamed(first, "First, renamed");
        await _repository.SaveAsync(first, first.Version, Cancellation);

        var all = await _repository.ListAsync(Cancellation);

        Assert.Equal([first.Id, second.Id], all.Select(goal => goal.Id));
        Assert.Equal("First, renamed", all[0].Title);
        Assert.Equal(2, await CountRowsAsync());
    }

    private static Goal Placed(string title, DateTimeOffset createdAt, long? rank) =>
        Modules.Work.Goals.Domain.Goal.Restore(new GoalId(Guid.NewGuid()), title, null, null, [], createdAt, rank);

    private static readonly DateTimeOffset Eight = new(2026, 10, 17, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A goal placed by hand keeps its rank, written as <c>rank</c>; one never
    /// placed is written without one, in the v1 shape.</summary>
    [Fact]
    public async Task A_rank_round_trips_and_a_goal_never_placed_is_written_without_one()
    {
        var placed = Placed("Placed", Eight, 1234);
        var unplaced = Placed("Unplaced", Eight.AddHours(1), null);
        await _repository.SaveAsync(placed, placed.Version, Cancellation);
        await _repository.SaveAsync(unplaced, unplaced.Version, Cancellation);

        Assert.Equal(1234, (await _repository.GetAsync(placed.Id, Cancellation))!.Rank);
        Assert.Null((await _repository.GetAsync(unplaced.Id, Cancellation))!.Rank);
        var placedContent = (await _repository.ReadAsync(placed.Id.Value, Cancellation))!.Content;
        Assert.Contains("\"rank\":1234", placedContent, StringComparison.Ordinal);
        Assert.DoesNotContain("rank", (await _repository.ReadAsync(unplaced.Id.Value, Cancellation))!.Content, StringComparison.Ordinal);

        // And the phone, which reads the same document, reads the same rank.
        Assert.Equal(1234, Modules.Work.Abstractions.Goals.GoalsDocuments.ReadGoal(placedContent, placed.Id.Value)!.Rank);
    }

    /// <summary>Goals list in the person's order: by rank where placed, by when they were set
    /// otherwise — on this device and in the copies that travel.</summary>
    [Fact]
    public async Task Goals_list_in_the_persons_order_and_the_copies_too()
    {
        var first = Placed("First", Eight, null);
        var second = Placed("Second", Eight.AddHours(1), null);
        var third = Placed("Third", Eight.AddHours(2), Eight.UtcTicks - 1);
        foreach (var goal in new[] { first, second, third }) await _repository.SaveAsync(goal, goal.Version, Cancellation);

        Assert.Equal(["Third", "First", "Second"], (await _repository.ListAsync(Cancellation)).Select(goal => goal.Title));
        Assert.Equal(["Third", "First", "Second"], (await _repository.ReadAllAsync(Cancellation)).Select(copy => copy.Title));
    }

    /// <summary>A goal whose document does not say when it was set reads as set at its row's
    /// first save, so the order the store lists and the order a move counts in are one:
    /// "Move B up" from U, A, B moves B, not nothing.</summary>
    [Fact]
    public async Task A_goal_without_a_date_is_keyed_alike_by_the_list_and_by_a_move()
    {
        var undated = Modules.Work.Goals.Domain.Goal.Restore(new GoalId(Guid.NewGuid()), "U", null, null, []);
        await _repository.SaveAsync(undated, undated.Version, Cancellation);
        var a = Placed("A", DateTimeOffset.UtcNow.AddHours(1), null);
        var b = Placed("B", DateTimeOffset.UtcNow.AddHours(2), null);
        await _repository.SaveAsync(a, a.Version, Cancellation);
        await _repository.SaveAsync(b, b.Version, Cancellation);

        var listed = await _repository.ListAsync(Cancellation);
        Assert.Equal(["U", "A", "B"], listed.Select(goal => goal.Title));
        Assert.NotNull(listed[0].CreatedAt);

        var moved = Assert.Single(Modules.Work.Goals.Services.GoalOrdering.MoveTo(listed, listed[2], 1));

        Assert.Equal(
            ["U", "B", "A"],
            Modules.Work.Abstractions.Goals.GoalOrder.Sort(
                listed.Select(goal => goal.Id == moved.Id ? moved : goal),
                goal => goal.Rank,
                goal => goal.CreatedAt,
                goal => goal.Id.Value).Select(goal => goal.Title));
    }

    /// <summary>A pulled copy carrying a rank reorders the goals here as it did there.</summary>
    [Fact]
    public async Task A_pulled_copy_with_a_rank_reorders_the_goals_here()
    {
        var first = Placed("First", Eight, null);
        var second = Placed("Second", Eight.AddHours(1), null);
        await _repository.SaveAsync(first, first.Version, Cancellation);
        await _repository.SaveAsync(second, second.Version, Cancellation);

        var there = new SqliteGoalRepository(_other);
        // Moved to the top there: the same goal, now ranked before the first.
        await there.SaveAsync(
            Modules.Work.Goals.Domain.Goal.Restore(second.Id, "Second", null, null, [], second.CreatedAt, Eight.UtcTicks - 1),
            expectedVersion: 0, Cancellation);
        var copy = (await there.ReadAsync(second.Id.Value, Cancellation))! with { UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(1) };

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        Assert.Equal(["Second", "First"], (await _repository.ListAsync(Cancellation)).Select(goal => goal.Title));
    }

    /// <summary>A field a newer build wrote survives a save here, so that build's goal is not
    /// stripped of it by an edit on this one.</summary>
    [Fact]
    public async Task A_field_this_build_does_not_know_survives_a_save()
    {
        var id = Guid.NewGuid();
        var copy = new GoalReplicaCopyDto(
            id,
            "T",
            $$$"""{"version":1,"id":"{{{id}}}","title":"T","createdAt":"2026-10-17T08:00:00+00:00","laterField":{"x":1}}""",
            DateTimeOffset.UtcNow);
        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        var goal = Renamed((await _repository.GetAsync(new GoalId(id), Cancellation))!, "Edited here");
        await _repository.SaveAsync(goal, goal.Version, Cancellation);

        var stored = (await _repository.ReadAsync(id, Cancellation))!.Content;
        Assert.Contains("\"laterField\":{\"x\":1}", stored, StringComparison.Ordinal);
        Assert.Contains("Edited here", stored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_document_writes_dates_as_days_and_kinds_by_name()
    {
        await _repository.SaveAsync(Goal(), expectedVersion: 0, Cancellation);

        var document = await ScalarAsync("SELECT document FROM work_goal;");

        Assert.Contains("\"dueDate\":\"2026-10-31\"", document, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"Plan\"", document, StringComparison.Ordinal);
        Assert.Contains("\"plan\":\"bank-integration\"", document, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"PullRequest\"", document, StringComparison.Ordinal);
        Assert.Contains("\"version\":1", document, StringComparison.Ordinal);
    }

    /// <summary>A goal without a due date is written with no <c>dueDate</c>, so a build that
    /// reads one finds none rather than a null it cannot hold, and it reads back without one.</summary>
    [Fact]
    public async Task A_goal_without_a_due_date_is_written_without_one_and_reads_back_without_one()
    {
        var goal = Assert.IsType<Ok<Goal>>(Goal().ChangeDueDate(null).Value).Value;

        await _repository.SaveAsync(goal, goal.Version, Cancellation);

        Assert.DoesNotContain("dueDate", await ScalarAsync("SELECT document FROM work_goal;"), StringComparison.Ordinal);
        Assert.Null((await _repository.GetAsync(goal.Id, Cancellation))!.DueDate);
    }

    /// <summary>An older build that required a date reads a missing one as <c>0001-01-01</c>
    /// and writes that back on its next edit; it reads here as no date.</summary>
    [Fact]
    public async Task A_copy_holding_the_first_day_of_year_one_reads_as_a_goal_without_a_due_date()
    {
        var id = Guid.NewGuid();
        var copy = new GoalReplicaCopyDto(id, "x", $$"""{"version":1,"id":"{{id}}","title":"T","dueDate":"0001-01-01"}""", DateTimeOffset.UtcNow);

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        Assert.Null((await _repository.GetAsync(new GoalId(id), Cancellation))!.DueDate);
    }

    [Fact]
    public async Task A_row_that_will_not_parse_is_skipped_and_left_as_it_is()
    {
        var good = Goal();
        await _repository.SaveAsync(good, good.Version, Cancellation);
        await ExecuteAsync("INSERT INTO work_goal (id, document, created_at, updated_at) VALUES ('broken', '{not json', '2026-10-01', '2026-10-01');");

        var all = await _repository.ListAsync(Cancellation);

        Assert.Equal([good.Id], all.Select(goal => goal.Id));
        Assert.Equal(2, await CountRowsAsync());
    }

    /// <summary>Deleting leaves a tombstone, stamped later than the goal was, so the
    /// deletion is what travels and an older copy is refused on its stamp.</summary>
    [Fact]
    public async Task A_deleted_goal_is_gone_but_its_tombstone_travels()
    {
        var goal = Goal();
        await _repository.SaveAsync(goal, goal.Version, Cancellation);
        var saved = Assert.Single(await _repository.ReadAllAsync(Cancellation));

        await _repository.DeleteAsync(goal.Id, Cancellation);

        Assert.Empty(await _repository.ListAsync(Cancellation));
        Assert.Null(await _repository.GetAsync(goal.Id, Cancellation));

        var tombstone = Assert.Single(await _repository.ReadAllAsync(Cancellation));
        Assert.True(tombstone.UpdatedAt > saved.UpdatedAt);
        Assert.Contains("\"deletedAt\"", tombstone.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("bank-integration", tombstone.Content, StringComparison.Ordinal);
        Assert.Equal(goal.Title, tombstone.Title);
    }

    [Fact]
    public async Task Deleting_an_id_it_does_not_hold_writes_nothing()
    {
        await _repository.DeleteAsync(new GoalId(Guid.NewGuid()), Cancellation);

        Assert.Equal(0, await CountRowsAsync());
    }

    /// <summary>A copy from another device is kept verbatim at the stamp it arrived with,
    /// and reads back as the goal it is.</summary>
    [Fact]
    public async Task A_copy_from_another_device_is_written_verbatim_at_its_stamp()
    {
        var there = new SqliteGoalRepository(_other);
        var goal = Goal();
        await there.SaveAsync(goal, goal.Version, Cancellation);
        var copy = Assert.Single(await there.ReadAllAsync(Cancellation));

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        var here = await _repository.ReadAsync(goal.Id.Value, Cancellation);
        Assert.Equal(copy, here);
        Assert.Equal(goal.Attachments, (await _repository.GetAsync(goal.Id, Cancellation))!.Attachments);
    }

    /// <summary>A sets G1, then G2, then edits G1. B, pulling both for the first time,
    /// lists them in the order they were set, as A does — not by the stamp of the last edit.</summary>
    [Fact]
    public async Task Goals_pulled_for_the_first_time_list_in_the_order_they_were_set()
    {
        var there = new SqliteGoalRepository(_other);
        var first = Goal("First", createdAt: new DateTimeOffset(2026, 10, 17, 8, 0, 0, TimeSpan.Zero));
        var second = Goal("Second", createdAt: new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero));
        await there.SaveAsync(first, first.Version, Cancellation);
        await there.SaveAsync(second, second.Version, Cancellation);
        first = Renamed(first, "First, edited later");
        await there.SaveAsync(first, first.Version, Cancellation);

        var copies = await there.ReadAllAsync(Cancellation);
        foreach (var copy in copies.OrderByDescending(copy => copy.UpdatedAt))
        {
            Assert.True(await _repository.TryWriteAsync(copy, Cancellation));
        }

        Assert.Equal([first.Id, second.Id], (await there.ListAsync(Cancellation)).Select(goal => goal.Id));
        Assert.Equal([first.Id, second.Id], (await _repository.ListAsync(Cancellation)).Select(goal => goal.Id));
    }

    [Fact]
    public async Task A_copy_that_is_not_a_goal_or_names_another_is_refused_and_nothing_is_written()
    {
        var goal = Goal();
        await _repository.SaveAsync(goal, goal.Version, Cancellation);
        var held = await _repository.ReadAsync(goal.Id.Value, Cancellation);

        var garbage = new GoalReplicaCopyDto(goal.Id.Value, "x", "{not json", DateTimeOffset.UtcNow.AddDays(1));
        var untitled = new GoalReplicaCopyDto(goal.Id.Value, "x", $$"""{"version":1,"id":"{{goal.Id}}","title":"","dueDate":"2026-10-31"}""", DateTimeOffset.UtcNow.AddDays(1));
        var unknownKind = new GoalReplicaCopyDto(goal.Id.Value, "x", $$"""{"version":1,"id":"{{goal.Id}}","title":"T","dueDate":"2026-10-31","attachments":[{"kind":"Epic"}]}""", DateTimeOffset.UtcNow.AddDays(1));
        var another = new GoalReplicaCopyDto(goal.Id.Value, "x", $$"""{"version":1,"id":"{{Guid.NewGuid()}}","title":"T","dueDate":"2026-10-31"}""", DateTimeOffset.UtcNow.AddDays(1));

        Assert.False(await _repository.TryWriteAsync(garbage, Cancellation));
        Assert.False(await _repository.TryWriteAsync(untitled, Cancellation));
        Assert.False(await _repository.TryWriteAsync(unknownKind, Cancellation));
        Assert.False(await _repository.TryWriteAsync(another, Cancellation));

        Assert.Equal(held, await _repository.ReadAsync(goal.Id.Value, Cancellation));
    }

    /// <summary>A save after a copy whose stamp runs ahead of this clock is still later
    /// than it, so the edit made here is never read as older.</summary>
    [Fact]
    public async Task A_save_after_a_copy_from_the_future_stamps_later_than_it()
    {
        var goal = Goal();
        await _repository.SaveAsync(goal, goal.Version, Cancellation);
        var ahead = (await _repository.ReadAsync(goal.Id.Value, Cancellation))! with { UpdatedAt = DateTimeOffset.UtcNow.AddHours(3) };
        Assert.True(await _repository.TryWriteAsync(ahead, Cancellation));

        goal = Renamed((await _repository.GetAsync(goal.Id, Cancellation))!, "Edited here");
        Assert.True(await _repository.SaveAsync(goal, goal.Version, Cancellation));

        Assert.True((await _repository.ReadAsync(goal.Id.Value, Cancellation))!.UpdatedAt > ahead.UpdatedAt);
    }

    /// <summary>A goal is saved over the version it was loaded at (inherited ADR 0015, rule 8):
    /// every write moves the row's version on, a pulled copy and a deletion too, so a save of
    /// the goal as read before one of them is refused and writes nothing.</summary>
    [Fact]
    public async Task A_save_over_a_version_another_write_moved_on_is_refused_and_writes_nothing()
    {
        var created = Goal();
        Assert.True(await _repository.SaveAsync(created, expectedVersion: 0, Cancellation));
        var loaded = (await _repository.GetAsync(created.Id, Cancellation))!;
        Assert.Equal(0u, loaded.Version);

        var pulled = (await _repository.ReadAsync(created.Id.Value, Cancellation))! with { UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(1) };
        Assert.True(await _repository.TryWriteAsync(pulled, Cancellation));
        Assert.False(await _repository.SaveAsync(Renamed(loaded, "Edited on what was read"), loaded.Version, Cancellation));
        Assert.Equal(created.Title, (await _repository.GetAsync(created.Id, Cancellation))!.Title);

        var reloaded = (await _repository.GetAsync(created.Id, Cancellation))!;
        Assert.Equal(1u, reloaded.Version);
        Assert.True(await _repository.SaveAsync(Renamed(reloaded, "Edited on what is there"), reloaded.Version, Cancellation));
        Assert.Equal(2u, (await _repository.GetAsync(created.Id, Cancellation))!.Version);

        await _repository.DeleteAsync(created.Id, Cancellation);
        Assert.False(await _repository.SaveAsync(Renamed(reloaded, "Brought back"), 2, Cancellation));
        Assert.Null(await _repository.GetAsync(created.Id, Cancellation));
    }

    /// <summary>A file whose <c>work_goal</c> was made before rows had a version gains the
    /// column; its rows read at version 0, and save over it.</summary>
    [Fact]
    public async Task A_goal_stored_before_rows_had_a_version_reads_at_version_0()
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(
            $$$"""
            CREATE TABLE work_goal (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            INSERT INTO work_goal VALUES ('{{{id}}}', '{"version":1,"id":"{{{id}}}","title":"Stored long ago"}', '2026-10-17T08:00:00.0000000+00:00', '2026-10-17T08:00:00.0000000+00:00');
            """);

        var loaded = (await _repository.GetAsync(new GoalId(id), Cancellation))!;

        Assert.Equal(("Stored long ago", 0u), (loaded.Title, loaded.Version));
        Assert.True(await _repository.SaveAsync(Renamed(loaded, "Saved over it"), loaded.Version, Cancellation));
        Assert.Equal(1u, (await _repository.GetAsync(loaded.Id, Cancellation))!.Version);
    }

    /// <summary>The goals' setup runs under a stamp of its own, and a file an older build
    /// gave the retired <c>progress_series</c> table gains the goals' table and keeps that
    /// one as it was: local ADR 0086 §4 adds and never drops (ADR 0097, Consequences).</summary>
    [Fact]
    public async Task The_table_is_set_up_under_its_own_stamp_and_the_retired_table_is_kept()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync("""
            CREATE TABLE progress_series (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            INSERT INTO progress_series VALUES ('5a0c7a51-6f4e-4f2b-8d7e-1c2b3a4d5e60', '{}', '2026-10-12', '2026-10-12');
            """);

        await _repository.ListAsync(Cancellation);

        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'work_goal';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'work_goal';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM progress_series;"));
    }

    /// <summary>A file a build before the rename wrote keeps its goals in
    /// <c>progress_goals</c> (local ADR 0085 §4): the first open copies them into
    /// <c>work_goal</c> as they were, and the old table stays in the file unread.</summary>
    [Fact]
    public async Task Goals_a_build_before_the_rename_kept_in_progress_goals_are_carried_over()
    {
        var goal = Goal();
        await new SqliteGoalRepository(_other).SaveAsync(goal, goal.Version, Cancellation);
        var stored = await new SqliteGoalRepository(_other).ReadAsync(goal.Id.Value, Cancellation);

        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync("""
            CREATE TABLE progress_goals (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE schema_stamps (owner TEXT PRIMARY KEY NOT NULL, fingerprint TEXT NOT NULL);
            INSERT INTO schema_stamps VALUES ('progress_goals', 'a build before the rename');
            """);
        await ExecuteAsync($"""
            INSERT INTO progress_goals VALUES ('{goal.Id:D}', '{stored!.Content.Replace("'", "''", StringComparison.Ordinal)}', '2026-10-12T00:00:00.0000000+00:00', '2026-10-12T00:00:00.0000000+00:00');
            """);

        var carried = await _repository.GetAsync(goal.Id, Cancellation);

        Assert.NotNull(carried);
        Assert.Equal(goal.Title, carried.Title);
        Assert.Equal(1, await CountRowsAsync());
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM progress_goals;"));
    }

    /// <summary>A file a build before Goals merged into Work wrote keeps its goals in
    /// <c>goals_goals</c>, stamped under that owner (local ADR 0097 §12): the first open
    /// copies every one into <c>work_goal</c> as it was, and the old table stays in the file
    /// unread.</summary>
    [Fact]
    public async Task Goals_a_build_before_the_merge_kept_in_goals_goals_are_all_carried_over()
    {
        var goals = new[] { Goal("Customers get paid faster"), Goal("The phone reads the stand-up") };
        var source = new SqliteGoalRepository(_other);
        var inserts = new System.Text.StringBuilder();
        foreach (var goal in goals)
        {
            await source.SaveAsync(goal, goal.Version, Cancellation);
            var stored = await source.ReadAsync(goal.Id.Value, Cancellation);
            inserts.Append(System.Globalization.CultureInfo.InvariantCulture, $"INSERT INTO goals_goals VALUES ('{goal.Id:D}', '{stored!.Content.Replace("'", "''", StringComparison.Ordinal)}', '2026-11-12T00:00:00.0000000+00:00', '2026-11-12T00:00:00.0000000+00:00');\n");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync("""
            CREATE TABLE goals_goals (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE schema_stamps (owner TEXT PRIMARY KEY NOT NULL, fingerprint TEXT NOT NULL);
            INSERT INTO schema_stamps VALUES ('goals_goals', 'a build before the merge');
            INSERT INTO schema_stamps VALUES ('journal:goals_goals', 'a build before the merge');
            """);
        await ExecuteAsync(inserts.ToString());

        var carried = await _repository.ListAsync(Cancellation);

        Assert.Equal(goals.Select(goal => goal.Id).Order(), carried.Select(goal => goal.Id).Order());
        Assert.Equal(goals.Select(goal => goal.Title).Order(), carried.Select(goal => goal.Title).Order());
        Assert.Equal(2, await CountRowsAsync());
        Assert.Equal("2", await ScalarAsync("SELECT COUNT(*) FROM goals_goals;"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'work_goal';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'journal:work_goal';"));
    }

    /// <summary>A file holding both old names keeps a goal's <c>goals_goals</c> row, the
    /// newer of the two, over its <c>progress_goals</c> one (local ADR 0097 §12), and
    /// still carries a goal only the older table holds.</summary>
    [Fact]
    public async Task A_goal_in_both_old_tables_comes_over_as_goals_goals_held_it()
    {
        var shared = Goal("As goals_goals held it");
        var older = Goal("Only in progress_goals");
        var source = new SqliteGoalRepository(_other);
        await source.SaveAsync(shared, shared.Version, Cancellation);
        await source.SaveAsync(older, older.Version, Cancellation);
        var newer = (await source.ReadAsync(shared.Id.Value, Cancellation))!.Content;
        var olderRow = (await source.ReadAsync(older.Id.Value, Cancellation))!.Content;
        shared = Renamed(shared, "As progress_goals held it");
        await source.SaveAsync(shared, shared.Version, Cancellation);
        var stale = (await source.ReadAsync(shared.Id.Value, Cancellation))!.Content;

        static string Quote(string text) => text.Replace("'", "''", StringComparison.Ordinal);
        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync($"""
            CREATE TABLE progress_goals (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE goals_goals (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            INSERT INTO progress_goals VALUES ('{shared.Id:D}', '{Quote(stale)}', '2026-10-12T00:00:00.0000000+00:00', '2026-10-12T00:00:00.0000000+00:00');
            INSERT INTO progress_goals VALUES ('{older.Id:D}', '{Quote(olderRow)}', '2026-10-12T00:00:00.0000000+00:00', '2026-10-12T00:00:00.0000000+00:00');
            INSERT INTO goals_goals VALUES ('{shared.Id:D}', '{Quote(newer)}', '2026-11-12T00:00:00.0000000+00:00', '2026-11-12T00:00:00.0000000+00:00');
            """);

        Assert.Equal("As goals_goals held it", (await _repository.GetAsync(shared.Id, Cancellation))?.Title);
        Assert.Equal("Only in progress_goals", (await _repository.GetAsync(older.Id, Cancellation))?.Title);
        Assert.Equal(2, await CountRowsAsync());
    }

    [Fact]
    public async Task The_rooted_repository_follows_its_folder()
    {
        var root = _dir;
        var rooted = new RootedSqliteGoalRepository(() => root);
        var goal = Goal();
        await rooted.SaveAsync(goal, goal.Version, Cancellation);

        root = _other;

        Assert.Empty(await rooted.ListAsync(Cancellation));
        Assert.NotNull(await new SqliteGoalRepository(_dir).GetAsync(goal.Id, Cancellation));
    }

    private static Goal Renamed(Goal goal, string title) => Assert.IsType<Ok<Goal>>(goal.Rename(title).Value).Value;

    private async Task<long> CountRowsAsync() =>
        long.Parse(await ScalarAsync("SELECT COUNT(*) FROM work_goal;"), System.Globalization.CultureInfo.InvariantCulture);

    private async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync(Cancellation), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    /// <summary>The phone reads the document this store writes with
    /// <c>GoalsDocuments.ReadGoal</c>, in the published surface (local ADR 0097 §7): what
    /// it reads is the goal the desktop holds, and a deleted goal reads as deleted.</summary>
    [Fact]
    public async Task The_stored_document_reads_on_the_phone_as_the_goal_the_desktop_holds()
    {
        var goal = Goal(createdAt: new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero));
        await _repository.SaveAsync(goal, goal.Version, Cancellation);

        var stored = Assert.Single(await _repository.ReadAllAsync(Cancellation));
        var read = Modules.Work.Abstractions.Goals.GoalsDocuments.ReadGoal(stored.Content, goal.Id.Value);

        Assert.NotNull(read);
        Assert.False(read.Deleted);
        Assert.Equal(goal.CreatedAt, read.CreatedAt);
        Assert.Equal(Modules.Work.Goals.Services.GoalMapper.ToDto(goal).Title, read.Goal.Title);
        Assert.Equal(
            Modules.Work.Goals.Services.GoalMapper.ToDto(goal).Attachments,
            read.Goal.Attachments);

        await _repository.DeleteAsync(goal.Id, Cancellation);

        var tombstone = Assert.Single(await _repository.ReadAllAsync(Cancellation));
        Assert.True(Modules.Work.Abstractions.Goals.GoalsDocuments.ReadGoal(tombstone.Content, goal.Id.Value)!.Deleted);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
        _otherTemp.Dispose();
    }
}
