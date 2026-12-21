using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.UnitTests.Plans.Storage;
using Backlog.Modules.Work.UnitTests.Storage;
using Backlog.Modules.Work.UnitTests.Tasks.Storage;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals.Storage;

/// <summary>
/// The stored impediments: one row per impediment in <c>work_impediment</c>, the
/// whole impediment as one document, which is also the <c>impediment</c> document that
/// travels. What goes in comes back out unchanged, a copy from another device is kept
/// verbatim at its stamp, and a row that will not parse is skipped rather than failing
/// the read.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteImpedimentRepositoryTests : IDisposable
{
    private static readonly DateOnly Wed14 = new(2026, 10, 14);

    private readonly TemporaryDirectory _temp = new("impediment-tests");
    private readonly TemporaryDirectory _otherTemp = new("impediment-tests");
    private readonly string _dir;
    private readonly string _other;
    private readonly SqliteImpedimentRepository _repository;

    public SqliteImpedimentRepositoryTests()
    {
        _dir = _temp.Path;
        _other = _otherTemp.Path;
        _repository = new SqliteImpedimentRepository(_dir);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Impediment Escalated(string title = "Bank sample files missing", DateTimeOffset? createdAt = null)
    {
        var impediment = Assert.IsType<Ok<Impediment>>(Impediment.Raise(Guid.NewGuid(), title, Wed14, createdAt).Value).Value;
        Assert.IsType<Ok>(impediment.MoveTo(Moves.To(ImpedimentState.Reported, "bank support"), Wed14.AddDays(1)).Value);
        Assert.IsType<Ok>(impediment.MoveTo(Moves.To(ImpedimentState.Escalated, "account manager"), Wed14.AddDays(2)).Value);
        impediment.SetCheckAgain(new DateOnly(2026, 10, 20));
        impediment.EditNote("Asked for the sample twice.\nNo answer yet.");
        impediment.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(Guid.NewGuid()).Value).Value);
        impediment.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPullRequest("acme/payments", 412).Value).Value);
        impediment.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(Guid.NewGuid()).Value).Value);
        impediment.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPlan("goals-standup").Value).Value);
        return impediment;
    }

    /// <summary>An impediment as a version 1 build writes it: the tasks in <c>holdsBack</c>
    /// and nothing else held back.</summary>
    private static string Version1(Guid id, string title, string history, params Guid[] tasks) =>
        $$"""{"version":1,"id":"{{id}}","title":"{{title}}","history":[{{history}}],"holdsBack":[{{string.Join(",", tasks.Select(task => $"\"{task}\""))}}]}""";

    private static string Stored(Impediment impediment) =>
        System.Text.Json.JsonSerializer.Serialize(ImpedimentDocument.From(impediment), ImpedimentDocument.JsonOptions);

    private static void AssertSame(Impediment expected, Impediment? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Title, actual.Title);
        Assert.Equal(expected.State, actual.State);
        Assert.Equal(expected.ReportedTo, actual.ReportedTo);
        Assert.Equal(expected.HandledBy, actual.HandledBy);
        Assert.Equal(expected.CheckAgain, actual.CheckAgain);
        Assert.Equal(expected.Note, actual.Note);
        Assert.Equal(expected.History, actual.History);
        Assert.Equal(expected.HoldsBack, actual.HoldsBack);
        Assert.Equal(expected.CreatedAt, actual.CreatedAt);
    }

    /// <summary>The phone reads the document this store writes with
    /// <c>GoalsDocuments.ReadImpediment</c> (local ADR 0097 §7), and what it reads is the
    /// impediment the desktop holds, history and all.</summary>
    [Fact]
    public async Task The_stored_document_reads_on_the_phone_as_the_impediment_the_desktop_holds()
    {
        var impediment = Escalated(createdAt: new DateTimeOffset(2026, 10, 14, 8, 0, 0, TimeSpan.Zero));
        await _repository.SaveAsync(impediment, Cancellation);

        var stored = Assert.Single(await _repository.ReadAllAsync(Cancellation));
        var read = Modules.Work.Contracts.Goals.GoalsDocuments.ReadImpediment(stored.Content, impediment.Id);

        Assert.NotNull(read);
        Assert.Equivalent(Modules.Work.Goals.Services.ImpedimentMapper.ToDto(impediment), read.Impediment, strict: true);
        Assert.Equal(impediment.CreatedAt, read.CreatedAt);
    }

    [Fact]
    public async Task A_first_run_has_no_impediment()
    {
        Assert.Empty(await _repository.ListAsync(Cancellation));
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), Cancellation));
        Assert.Empty(await _repository.ReadAllAsync(Cancellation));
    }

    [Fact]
    public async Task An_impediment_with_its_history_and_tasks_round_trips_unchanged()
    {
        var impediment = Escalated(createdAt: new DateTimeOffset(2026, 10, 14, 8, 0, 0, TimeSpan.Zero));

        await _repository.SaveAsync(impediment, Cancellation);

        AssertSame(impediment, await _repository.GetAsync(impediment.Id, Cancellation));
        AssertSame(impediment, Assert.Single(await _repository.ListAsync(Cancellation)));
    }

    [Fact]
    public async Task A_resolved_impediment_reads_back_resolved_on_its_day()
    {
        var impediment = Assert.IsType<Ok<Impediment>>(Impediment.Raise(Guid.NewGuid(), "Credit note numbering unclear", Wed14).Value).Value;
        Assert.IsType<Ok>(impediment.MoveTo(Moves.To(ImpedimentState.Resolved), Wed14.AddDays(1)).Value);

        await _repository.SaveAsync(impediment, Cancellation);

        var read = await _repository.GetAsync(impediment.Id, Cancellation);
        Assert.Equal(ImpedimentState.Resolved, read!.State);
        Assert.Equal(Wed14.AddDays(1), read.ResolvedOn);
    }

    /// <summary>A save is stamped from the injected clock (app-defaults ADR 0006).</summary>
    [Fact]
    public async Task A_save_stamps_the_impediment_from_the_injected_clock()
    {
        var saved = new DateTimeOffset(2026, 10, 14, 9, 30, 0, TimeSpan.Zero);
        var repository = new SqliteImpedimentRepository(_dir, new FakeTimeProvider(saved));
        var impediment = Escalated();

        await repository.SaveAsync(impediment, Cancellation);

        Assert.Equal(saved, (await repository.ReadAsync(impediment.Id, Cancellation))!.UpdatedAt);
    }

    [Fact]
    public async Task Saving_again_replaces_the_row_and_moves_its_stamp_forward()
    {
        var impediment = Escalated();
        await _repository.SaveAsync(impediment, Cancellation);
        var first = (await _repository.ReadAsync(impediment.Id, Cancellation))!.UpdatedAt;

        Assert.IsType<Ok>(impediment.MoveTo(Moves.To(ImpedimentState.BeingHandled, "bank"), Wed14.AddDays(3)).Value);
        await _repository.SaveAsync(impediment, Cancellation);

        Assert.Equal(1, await CountRowsAsync());
        Assert.Equal(ImpedimentState.BeingHandled, (await _repository.GetAsync(impediment.Id, Cancellation))!.State);
        Assert.True((await _repository.ReadAsync(impediment.Id, Cancellation))!.UpdatedAt > first);
    }

    [Fact]
    public async Task The_stored_document_names_the_state_by_name_and_days_as_dates()
    {
        await _repository.SaveAsync(Escalated(), Cancellation);

        var document = await ScalarAsync("SELECT document FROM work_impediment;");

        Assert.Contains("\"state\":\"Escalated\"", document, StringComparison.Ordinal);
        Assert.Contains("\"on\":\"2026-10-16\"", document, StringComparison.Ordinal);
        Assert.Contains("\"checkAgain\":\"2026-10-20\"", document, StringComparison.Ordinal);
    }

    /// <summary>Version 2 (local ADR 0097 §8): every item in link order under
    /// <c>heldBack</c>, and the task ids still under <c>holdsBack</c>, so a version 1 build —
    /// which ignores a member it does not know — still reads the tasks.</summary>
    [Fact]
    public async Task The_stored_document_is_version_2_and_a_version_1_reader_still_gets_the_tasks()
    {
        var impediment = Escalated();
        await _repository.SaveAsync(impediment, Cancellation);

        var document = await ScalarAsync("SELECT document FROM work_impediment;");
        var asVersion1 = System.Text.Json.JsonSerializer.Deserialize<Version1Shape>(document, ImpedimentDocument.JsonOptions)!;

        Assert.Equal(2, asVersion1.Version);
        Assert.Equal(impediment.HoldsBack.Where(item => item.Kind == HeldBackKind.Task).Select(item => item.TaskId!.Value), asVersion1.HoldsBack);
        Assert.Contains("\"heldBack\":[{\"kind\":\"Task\"", document, StringComparison.Ordinal);
        Assert.Contains("{\"kind\":\"PullRequest\",\"repository\":\"acme/payments\",\"number\":412}", document, StringComparison.Ordinal);
        Assert.Contains("{\"kind\":\"Plan\",\"plan\":\"goals-standup\"}", document, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_version_1_document_reads_its_tasks()
    {
        var id = Guid.NewGuid();
        var task = Guid.NewGuid();
        var copy = new ImpedimentReplicaCopyDto(id, "Bank", Version1(id, "Bank sample files missing", """{"state":"New","on":"2026-10-14"}""", task), DateTimeOffset.UtcNow);

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        Assert.Equal([Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(task).Value).Value], (await _repository.GetAsync(id, Cancellation))!.HoldsBack);
    }

    [Fact]
    public async Task A_held_back_item_without_its_identity_or_of_an_unknown_kind_is_left_out_and_the_impediment_still_reads()
    {
        var id = Guid.NewGuid();
        var content = $$"""
            {"version":2,"id":"{{id}}","title":"Bank sample files missing","history":[{"state":"New","on":"2026-10-14"}],
             "heldBack":[{"kind":"Session","sessionId":"abc"},{"kind":"PullRequest","number":412},{"kind":"Plan","plan":"+goals-standup"}]}
            """;

        Assert.True(await _repository.TryWriteAsync(new ImpedimentReplicaCopyDto(id, "Bank", content, DateTimeOffset.UtcNow), Cancellation));

        Assert.Equal([Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPlan("goals-standup").Value).Value], (await _repository.GetAsync(id, Cancellation))!.HoldsBack);
    }

    /// <summary>The carry-over rule (local ADR 0097 §8, Verification 11): a version 1 write
    /// over a version 2 copy takes the inbound fields and tasks, and keeps the local pull
    /// requests and plans where they were linked.</summary>
    [Fact]
    public void A_version_1_copy_over_a_version_2_one_keeps_the_local_pull_requests_and_plans()
    {
        var kept = Guid.NewGuid();
        var dropped = Guid.NewGuid();
        var added = Guid.NewGuid();
        var local = Escalated();
        foreach (var item in local.HoldsBack.Where(item => item.Kind == HeldBackKind.Task).ToList()) local.Release(item);
        local.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(dropped).Value).Value);
        local.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(kept).Value).Value);
        var inbound = Version1(
            local.Id,
            "Bank sample files still missing",
            """{"state":"New","on":"2026-10-14"},{"state":"Resolved","on":"2026-10-19"}""",
            added,
            kept);

        var merged = ImpedimentDocument.CarryOver(Stored(local), inbound);
        var read = System.Text.Json.JsonSerializer.Deserialize<ImpedimentDocument>(merged, ImpedimentDocument.JsonOptions)!.ToImpediment();

        Assert.Equal("Bank sample files still missing", read.Title);
        Assert.Equal(ImpedimentState.Resolved, read.State);
        Assert.Equal(
            [
                Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPullRequest("acme/payments", 412).Value).Value,
                Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPlan("goals-standup").Value).Value,
                Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(kept).Value).Value,
                Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(added).Value).Value,
            ],
            read.HoldsBack);
    }

    [Fact]
    public void A_version_2_copy_or_one_over_nothing_but_tasks_is_taken_verbatim()
    {
        var local = Escalated();
        var inbound = Stored(Escalated());
        var tasksOnly = Assert.IsType<Ok<Impediment>>(Impediment.Raise(local.Id, "Bank sample files missing", Wed14).Value).Value;
        tasksOnly.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(Guid.NewGuid()).Value).Value);
        var version1 = Version1(local.Id, "Bank", """{"state":"New","on":"2026-10-14"}""", Guid.NewGuid());

        Assert.Equal(inbound, ImpedimentDocument.CarryOver(Stored(local), inbound));
        Assert.Equal(version1, ImpedimentDocument.CarryOver(Stored(tasksOnly), version1));
        Assert.Equal(version1, ImpedimentDocument.CarryOver(null, version1));
    }

    [Fact]
    public async Task A_version_1_copy_is_stored_with_the_carried_over_items_at_the_stamp_it_arrived_with()
    {
        var local = Escalated();
        await _repository.SaveAsync(local, Cancellation);
        var task = Guid.NewGuid();
        var copy = new ImpedimentReplicaCopyDto(
            local.Id,
            local.Title,
            Version1(local.Id, local.Title, """{"state":"New","on":"2026-10-14"}""", task),
            DateTimeOffset.UtcNow.AddMinutes(5));

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        Assert.Equal(copy.UpdatedAt, (await _repository.ReadAsync(local.Id, Cancellation))!.UpdatedAt);
        Assert.Equal(
            [Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPullRequest("acme/payments", 412).Value).Value, Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForPlan("goals-standup").Value).Value, Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(task).Value).Value],
            (await _repository.GetAsync(local.Id, Cancellation))!.HoldsBack);
    }

    [Fact]
    public async Task Impediments_list_in_the_order_they_were_raised()
    {
        var later = Escalated("Later", new DateTimeOffset(2026, 10, 15, 8, 0, 0, TimeSpan.Zero));
        var earlier = Escalated("Earlier", new DateTimeOffset(2026, 10, 14, 8, 0, 0, TimeSpan.Zero));

        await _repository.SaveAsync(later, Cancellation);
        await _repository.SaveAsync(earlier, Cancellation);

        Assert.Equal(["Earlier", "Later"], (await _repository.ListAsync(Cancellation)).Select(impediment => impediment.Title));
    }

    [Fact]
    public async Task A_row_that_will_not_parse_is_skipped()
    {
        await _repository.SaveAsync(Escalated(), Cancellation);
        await ExecuteAsync("INSERT INTO work_impediment (id, document, created_at, updated_at) VALUES ('broken', '{not json', '2026-10-01', '2026-10-01');");

        Assert.Single(await _repository.ListAsync(Cancellation));
    }

    [Fact]
    public async Task A_copy_from_another_device_is_kept_verbatim_at_its_stamp()
    {
        var there = new SqliteImpedimentRepository(_other);
        var impediment = Escalated();
        await there.SaveAsync(impediment, Cancellation);
        var copy = (await there.ReadAsync(impediment.Id, Cancellation))!;

        Assert.True(await _repository.TryWriteAsync(copy, Cancellation));

        Assert.Equal(copy, await _repository.ReadAsync(impediment.Id, Cancellation));
        AssertSame(impediment, await _repository.GetAsync(impediment.Id, Cancellation));
        Assert.Equal(impediment.Title, copy.Title);
    }

    [Fact]
    public async Task A_copy_that_does_not_read_as_that_impediment_is_refused()
    {
        var there = new SqliteImpedimentRepository(_other);
        var impediment = Escalated();
        await there.SaveAsync(impediment, Cancellation);
        var copy = (await there.ReadAsync(impediment.Id, Cancellation))!;

        Assert.False(await _repository.TryWriteAsync(copy with { Id = Guid.NewGuid() }, Cancellation));
        Assert.False(await _repository.TryWriteAsync(copy with { Content = "{not json" }, Cancellation));
        Assert.False(await _repository.TryWriteAsync(copy with { Content = "{\"id\":\"" + copy.Id + "\",\"title\":\"x\",\"history\":[]}" }, Cancellation));
        Assert.Empty(await _repository.ReadAllAsync(Cancellation));
    }

    [Fact]
    public async Task A_save_after_a_copy_stamped_ahead_still_moves_the_stamp_forward()
    {
        var impediment = Escalated();
        var ahead = new ImpedimentReplicaCopyDto(
            impediment.Id,
            impediment.Title,
            System.Text.Json.JsonSerializer.Serialize(ImpedimentDocument.From(impediment), ImpedimentDocument.JsonOptions),
            DateTimeOffset.UtcNow.AddHours(1));
        Assert.True(await _repository.TryWriteAsync(ahead, Cancellation));

        await _repository.SaveAsync(impediment, Cancellation);

        Assert.True((await _repository.ReadAsync(impediment.Id, Cancellation))!.UpdatedAt > ahead.UpdatedAt);
    }

    /// <summary>The migration: the table is created on first open under a stamp of its own,
    /// beside the goals', and a file the goals already set up gains it.</summary>
    [Fact]
    public async Task The_table_is_set_up_beside_the_goals_under_its_own_stamp()
    {
        await new SqliteGoalRepository(_dir).ListAsync(Cancellation);
        await _repository.ListAsync(Cancellation);

        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'work_impediment';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'work_impediment';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'work_goal';"));
    }

    /// <summary>A file a build before the rename wrote keeps its impediments in
    /// <c>progress_impediments</c> (local ADR 0085 §4): the first open copies them into
    /// <c>work_impediment</c> as they were, and the old table stays in the file unread.</summary>
    [Fact]
    public async Task Impediments_a_build_before_the_rename_kept_in_progress_impediments_are_carried_over()
    {
        var impediment = Escalated();
        var document = System.Text.Json.JsonSerializer.Serialize(ImpedimentDocument.From(impediment), ImpedimentDocument.JsonOptions);

        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync($"""
            CREATE TABLE progress_impediments (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            INSERT INTO progress_impediments VALUES ('{impediment.Id:D}', '{document.Replace("'", "''", StringComparison.Ordinal)}', '2026-10-12T00:00:00.0000000+00:00', '2026-10-12T00:00:00.0000000+00:00');
            """);

        var carried = await _repository.GetAsync(impediment.Id, Cancellation);

        Assert.NotNull(carried);
        Assert.Equal(impediment.Title, carried.Title);
        Assert.Equal(impediment.State, carried.State);
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM work_impediment;"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM progress_impediments;"));
    }

    /// <summary>A file a build before Goals merged into Work wrote keeps its impediments in
    /// <c>goals_impediments</c>, stamped under that owner (local ADR 0097 §12): the first open
    /// copies every one into <c>work_impediment</c> as it was, and the old table stays in the
    /// file unread.</summary>
    [Fact]
    public async Task Impediments_a_build_before_the_merge_kept_in_goals_impediments_are_all_carried_over()
    {
        var impediments = new[] { Escalated(), Escalated() };
        var inserts = new System.Text.StringBuilder();
        foreach (var impediment in impediments)
        {
            var document = System.Text.Json.JsonSerializer.Serialize(ImpedimentDocument.From(impediment), ImpedimentDocument.JsonOptions);
            inserts.Append(System.Globalization.CultureInfo.InvariantCulture, $"INSERT INTO goals_impediments VALUES ('{impediment.Id:D}', '{document.Replace("'", "''", StringComparison.Ordinal)}', '2026-11-12T00:00:00.0000000+00:00', '2026-11-12T00:00:00.0000000+00:00');\n");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_repository.DatabasePath)!);
        await ExecuteAsync("""
            CREATE TABLE goals_impediments (id TEXT PRIMARY KEY NOT NULL, document TEXT NOT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE schema_stamps (owner TEXT PRIMARY KEY NOT NULL, fingerprint TEXT NOT NULL);
            INSERT INTO schema_stamps VALUES ('goals_impediments', 'a build before the merge');
            INSERT INTO schema_stamps VALUES ('journal:goals_impediments', 'a build before the merge');
            """);
        await ExecuteAsync(inserts.ToString());

        var carried = await _repository.ListAsync(Cancellation);

        Assert.Equal(impediments.Select(impediment => impediment.Id).Order(), carried.Select(impediment => impediment.Id).Order());
        Assert.All(carried, impediment => Assert.Equal(impediments[0].State, impediment.State));
        Assert.Equal(2, await CountRowsAsync());
        Assert.Equal("2", await ScalarAsync("SELECT COUNT(*) FROM goals_impediments;"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'work_impediment';"));
        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM schema_stamps WHERE owner = 'journal:work_impediment';"));
    }

    [Fact]
    public async Task The_rooted_repository_follows_its_folder()
    {
        var root = _dir;
        var rooted = new RootedSqliteImpedimentRepository(() => root);
        var impediment = Escalated();
        await rooted.SaveAsync(impediment, Cancellation);

        root = _other;

        Assert.Empty(await rooted.ListAsync(Cancellation));
        Assert.NotNull(await new SqliteImpedimentRepository(_dir).GetAsync(impediment.Id, Cancellation));
    }

    /// <summary>What a version 1 build reads of an impediment document's held-back tasks.</summary>
    private sealed record Version1Shape(int Version, List<Guid> HoldsBack);

    private async Task<long> CountRowsAsync() =>
        long.Parse(await ScalarAsync("SELECT COUNT(*) FROM work_impediment;"), System.Globalization.CultureInfo.InvariantCulture);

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

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
        _otherTemp.Dispose();
    }
}
