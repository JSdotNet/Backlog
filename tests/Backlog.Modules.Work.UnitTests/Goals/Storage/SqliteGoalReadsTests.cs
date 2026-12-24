using System.Text.Json;

using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.UnitTests.Storage;

using Backlog.Tests;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.UnitTests.Goals.Storage;

/// <summary>
/// The goals' read port answers what the Goals queries answered when they loaded the aggregate:
/// for the same rows, each read of <see cref="SqliteGoalReads"/> equals the goals the repository
/// loads, projected — every field, in the person's order, and each value the goal works out on the
/// way in, rows written by hand included (local ADR 0085 §6).
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteGoalReadsTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly DateOnly Today = new(2026, 10, 17);

    private readonly TemporaryDirectory _temp = new("goal-reads-tests");
    private readonly SqliteGoalRepository _repository;
    private readonly SqliteGoalReads _reads;

    public SqliteGoalReadsTests()
    {
        _repository = new SqliteGoalRepository(_temp.Path);
        _reads = new SqliteGoalReads(() => _temp.Path);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_store_reads_as_empty()
    {
        Assert.Empty(await _reads.ListAsync(Cancellation));
        Assert.Null(await _reads.GetAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task The_list_is_the_goals_projected_in_the_persons_order()
    {
        var ids = await SeedAsync();

        var expected = await ProjectedAsync();
        var actual = await _reads.ListAsync(Cancellation);

        Assert.Equal(ids.Count, expected.Count);
        Assert.Equal(Serialize(expected), Serialize(actual));
    }

    [Fact]
    public async Task One_goal_is_what_the_aggregate_holds()
    {
        foreach (var id in await SeedAsync())
        {
            var expected = (await _repository.GetAsync(new GoalId(id), Cancellation))!.ToDto();

            Assert.Equal(Serialize(expected), Serialize(await _reads.GetAsync(id, Cancellation)));
        }
    }

    [Fact]
    public async Task A_deleted_goal_is_neither_listed_nor_read()
    {
        var ids = await SeedAsync();
        await _repository.DeleteAsync(new GoalId(ids[0]), Cancellation);

        Assert.DoesNotContain(ids[0], (await _reads.ListAsync(Cancellation)).Select(goal => goal.Id));
        Assert.Null(await _reads.GetAsync(ids[0], Cancellation));
        Assert.Equal(Serialize(await ProjectedAsync()), Serialize(await _reads.ListAsync(Cancellation)));
    }

    /// <summary>Rows written by hand, as an older build or another device left them: a blank
    /// outcome, an attachment twice, <c>0001-01-01</c> for no due date, no set moment of its own,
    /// a rank, a blank title, an attachment of no kind, and text that is not a goal. Each reads as
    /// the goal the aggregate loads from it, or is left out where the aggregate leaves it out.</summary>
    [Fact]
    public async Task Hand_written_rows_read_as_the_aggregate_reads_them()
    {
        await SeedAsync();
        var task = Guid.NewGuid();
        var odd = Guid.NewGuid();
        var unplaced = Guid.NewGuid();
        var ranked = Guid.NewGuid();
        await InsertAsync(odd, $$"""
            {"version":1,"id":"{{odd}}","title":" Odd one ","outcome":"   ","dueDate":"0001-01-01","createdAt":"2026-10-01T08:00:00+00:00","attachments":[
              {"kind":"Task","taskId":"{{task}}","attachedOn":"2026-10-02"},
              {"kind":"Task","taskId":"{{task}}","attachedOn":"2026-10-05"},
              {"kind":"Plan","plan":"+Bank-Integration","attachedOn":"2026-10-03"}]}
            """, "2026-10-01T08:00:00.0000000+00:00");
        await InsertAsync(unplaced, $$"""{"version":1,"id":"{{unplaced}}","title":"Set long ago"}""", "2026-09-01T08:00:00.0000000+00:00");
        await InsertAsync(ranked, $$"""{"version":1,"id":"{{ranked}}","title":"Placed first","rank":1}""", "2026-10-20T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), $$"""{"version":1,"id":"{{Guid.NewGuid()}}","title":"  "}""", "2026-10-02T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), $$"""{"version":1,"id":"{{Guid.NewGuid()}}","title":"No kind","attachments":[{"kind":"PullRequest","attachedOn":"2026-10-02"}]}""", "2026-10-02T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), "{not json", "2026-10-02T08:00:00.0000000+00:00");

        var expected = await ProjectedAsync();
        var actual = await _reads.ListAsync(Cancellation);

        Assert.Equal(Serialize(expected), Serialize(actual));
        Assert.Equal(ranked, actual[0].Id);
        Assert.Contains(actual, goal => goal.Id == unplaced);
        var read = Assert.Single(actual, goal => goal.Id == odd);
        Assert.Null(read.Outcome);
        Assert.Null(read.DueDate);
        Assert.Equal(2, read.Attachments.Count);
        foreach (var id in new[] { odd, unplaced, ranked })
        {
            Assert.Equal(Serialize((await _repository.GetAsync(new GoalId(id), Cancellation))!.ToDto()), Serialize(await _reads.GetAsync(id, Cancellation)));
        }
    }

    [Fact]
    public async Task The_reads_follow_the_root_as_it_moves()
    {
        using var other = new TemporaryDirectory("goal-reads-moved");
        var root = _temp.Path;
        var reads = new SqliteGoalReads(() => root);
        var elsewhere = Goal("Elsewhere", rank: null);
        await new SqliteGoalRepository(other.Path).SaveAsync(elsewhere, elsewhere.Version, Cancellation);

        Assert.Empty(await reads.ListAsync(Cancellation));

        root = other.Path;

        Assert.Equal("Elsewhere", Assert.Single(await reads.ListAsync(Cancellation)).Title);
        Assert.Equal("Elsewhere", (await reads.GetAsync(elsewhere.Id.Value, Cancellation))!.Title);
    }

    /// <summary>Four goals that between them fill every field a <see cref="GoalDto"/> holds, set
    /// in one order and placed in another.</summary>
    private async Task<List<Guid>> SeedAsync()
    {
        List<Goal> goals =
        [
            Goal("Customers get paid faster", rank: null, createdAt: new DateTimeOffset(2026, 10, 10, 8, 0, 0, TimeSpan.Zero)),
            Goal("Local development", rank: new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks, createdAt: new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero)),
            Goal("Sync", rank: null, createdAt: new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero), outcome: null, due: null),
            Goal("Phone", rank: null, createdAt: new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero)),
        ];
        foreach (var goal in goals) await _repository.SaveAsync(goal, goal.Version, Cancellation);
        return [.. goals.Select(goal => goal.Id.Value)];
    }

    private static Goal Goal(string title, long? rank, DateTimeOffset? createdAt = null, string? outcome = "Invoices settle in a day", DateOnly? due = null) =>
        Modules.Work.Goals.Domain.Goal.Restore(
            new GoalId(Guid.NewGuid()),
            title,
            outcome,
            due ?? (outcome is null ? null : new DateOnly(2026, 10, 31)),
            [
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan("+bank-integration", Today).Value).Value,
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForTask(Guid.NewGuid(), Today).Value).Value,
                Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("JSdotNet/Backlog", 1352, Today.AddDays(1)).Value).Value,
            ],
            createdAt,
            rank);

    private async Task<IReadOnlyList<GoalDto>> ProjectedAsync() =>
        [.. (await _repository.ListAsync(Cancellation)).Select(goal => goal.ToDto())];

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    private async Task InsertAsync(Guid id, string document, string createdAt)
    {
        await _repository.ListAsync(Cancellation);
        await using var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO work_goal (id, document, created_at, updated_at) VALUES ($id, $document, $created, $created);";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$created", createdAt);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
