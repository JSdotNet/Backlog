using System.Text.Json;

using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.UnitTests.Storage;
using Backlog.Tests;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.UnitTests.Goals.Storage;

/// <summary>
/// The impediments' read port answers what the impediment queries answered when they loaded the
/// aggregate: for the same rows, each read of <see cref="SqliteImpedimentReads"/> equals the
/// impediments the repository loads, projected — every field, in the order they were raised, and
/// each value the impediment works out on the way in, rows written by hand included
/// (local ADR 0085 §6).
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteImpedimentReadsTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly DateOnly Wed14 = new(2026, 10, 14);

    private readonly TemporaryDirectory _temp = new("impediment-reads-tests");
    private readonly SqliteImpedimentRepository _repository;
    private readonly SqliteImpedimentReads _reads;

    public SqliteImpedimentReadsTests()
    {
        _repository = new SqliteImpedimentRepository(_temp.Path);
        _reads = new SqliteImpedimentReads(() => _temp.Path);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_store_reads_as_empty()
    {
        Assert.Empty(await _reads.ListAsync(Cancellation));
        Assert.Null(await _reads.GetAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task The_list_is_the_impediments_projected_in_the_order_they_were_raised()
    {
        var ids = await SeedAsync();

        var expected = await ProjectedAsync();

        Assert.Equal(ids.Count, expected.Count);
        Assert.Equal(Serialize(expected), Serialize(await _reads.ListAsync(Cancellation)));
    }

    [Fact]
    public async Task One_impediment_is_what_the_aggregate_holds()
    {
        foreach (var id in await SeedAsync())
        {
            Assert.Equal(
                Serialize((await _repository.GetAsync(id, Cancellation))!.ToDto()),
                Serialize(await _reads.GetAsync(id, Cancellation)));
        }
    }

    /// <summary>Rows written by hand, as an older build or another device left them: a version 1
    /// document holding back tasks alone, blank and padded names and notes, an item twice, a
    /// held-back item that does not read, no title, no history, and text that is not an
    /// impediment. Each reads as the impediment the aggregate loads from it, or is left out where
    /// the aggregate leaves it out.</summary>
    [Fact]
    public async Task Hand_written_rows_read_as_the_aggregate_reads_them()
    {
        await SeedAsync();
        var task = Guid.NewGuid();
        var old = Guid.NewGuid();
        var padded = Guid.NewGuid();
        await InsertAsync(old, $$"""
            {"version":1,"id":"{{old}}","title":"From before plans","history":[{"state":"New","on":"2026-10-01"},{"state":"Reported","on":"2026-10-02","with":"bank"}],"holdsBack":["{{task}}","{{task}}"]}
            """, "2026-10-01T08:00:00.0000000+00:00");
        await InsertAsync(padded, $$"""
            {"version":2,"id":"{{padded}}","title":"Padded","reportedTo":"  bank support  ","handledBy":"   ","note":" ","checkAgain":"2026-10-20",
             "history":[{"state":"New","on":"2026-10-03"}],
             "heldBack":[{"kind":"Plan","plan":"+bank"},{"kind":"Plan","plan":"+bank"},{"kind":"PullRequest","number":3},null,{"kind":"Task","taskId":"{{task}}"}]}
            """, "2026-10-03T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), $$"""{"version":2,"id":"{{Guid.NewGuid()}}","title":" ","history":[{"state":"New","on":"2026-10-03"}]}""", "2026-10-04T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), $$"""{"version":2,"id":"{{Guid.NewGuid()}}","title":"No history","history":[]}""", "2026-10-04T08:00:00.0000000+00:00");
        await InsertAsync(Guid.NewGuid(), "{not json", "2026-10-04T08:00:00.0000000+00:00");

        var expected = await ProjectedAsync();
        var actual = await _reads.ListAsync(Cancellation);

        Assert.Equal(Serialize(expected), Serialize(actual));
        var read = Assert.Single(actual, impediment => impediment.Id == padded);
        Assert.Equal("bank support", read.ReportedTo);
        Assert.Null(read.HandledBy);
        Assert.Null(read.Note);
        Assert.Equal(ImpedimentState.Reported, Assert.Single(actual, impediment => impediment.Id == old).State);
        foreach (var id in new[] { old, padded })
        {
            Assert.Equal(Serialize((await _repository.GetAsync(id, Cancellation))!.ToDto()), Serialize(await _reads.GetAsync(id, Cancellation)));
        }
    }

    [Fact]
    public async Task The_reads_follow_the_root_as_it_moves()
    {
        using var other = new TemporaryDirectory("impediment-reads-moved");
        var root = _temp.Path;
        var reads = new SqliteImpedimentReads(() => root);
        var elsewhere = Raised("Elsewhere");
        await new SqliteImpedimentRepository(other.Path).SaveAsync(elsewhere, Cancellation);

        Assert.Empty(await reads.ListAsync(Cancellation));

        root = other.Path;

        Assert.Equal("Elsewhere", Assert.Single(await reads.ListAsync(Cancellation)).Title);
        Assert.Equal("Elsewhere", (await reads.GetAsync(elsewhere.Id, Cancellation))!.Title);
    }

    /// <summary>Three impediments that between them fill every field an <see cref="ImpedimentDto"/>
    /// holds: moved, handled, noted, with a check-again day and every kind of held-back item.</summary>
    private async Task<List<Guid>> SeedAsync()
    {
        var escalated = Raised("Bank sample files missing", new DateTimeOffset(2026, 10, 14, 8, 0, 0, TimeSpan.Zero));
        Assert.IsType<Ok>(escalated.MoveTo(Moves.To(ImpedimentState.Reported, "bank support"), Wed14).Value);
        Assert.IsType<Ok>(escalated.MoveTo(Moves.To(ImpedimentState.Escalated, "account manager"), Wed14.AddDays(1)).Value);
        Assert.IsType<Ok>(escalated.SetCheckAgain(Wed14.AddDays(5)).Value);
        Assert.IsType<Ok>(escalated.EditNote("Asked twice").Value);
        Assert.IsType<Ok>(escalated.HoldBack(Held(HeldBackItemDto.ForTask(Guid.NewGuid()))).Value);
        Assert.IsType<Ok>(escalated.HoldBack(Held(HeldBackItemDto.ForPullRequest("Acme/Payments", 412))).Value);
        Assert.IsType<Ok>(escalated.HoldBack(Held(HeldBackItemDto.ForPlan("+bank-integration"))).Value);

        var handled = Raised("Sandbox down", new DateTimeOffset(2026, 10, 15, 8, 0, 0, TimeSpan.Zero));
        Assert.IsType<Ok>(handled.MoveTo(Moves.To(ImpedimentState.Reported, "ops"), Wed14.AddDays(1)).Value);
        Assert.IsType<Ok>(handled.MoveTo(Moves.To(ImpedimentState.BeingHandled, "  ops desk "), Wed14.AddDays(2)).Value);

        var resolved = Raised("Licence key", new DateTimeOffset(2026, 10, 13, 8, 0, 0, TimeSpan.Zero));
        Assert.IsType<Ok>(resolved.MoveTo(Moves.To(ImpedimentState.Resolved), Wed14.AddDays(2)).Value);

        List<Impediment> all = [escalated, handled, resolved];
        foreach (var impediment in all) await _repository.SaveAsync(impediment, Cancellation);
        return [.. all.Select(impediment => impediment.Id)];
    }

    private static Impediment Raised(string title, DateTimeOffset? createdAt = null) =>
        Assert.IsType<Ok<Impediment>>(Impediment.Raise(Guid.NewGuid(), title, Wed14, createdAt).Value).Value;

    private static HeldBackItem Held(HeldBackItemDto item) =>
        Assert.IsType<Ok<HeldBackItem>>(ImpedimentChanges.ItemOf(item).Value).Value;

    private async Task<IReadOnlyList<ImpedimentDto>> ProjectedAsync() =>
        [.. (await _repository.ListAsync(Cancellation)).Select(impediment => impediment.ToDto())];

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    private async Task InsertAsync(Guid id, string document, string createdAt)
    {
        await _repository.ListAsync(Cancellation);
        await using var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO work_impediment (id, document, created_at, updated_at) VALUES ($id, $document, $created, $created);";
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
