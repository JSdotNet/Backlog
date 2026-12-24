using System.Text.Json;

using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.UnitTests.Storage;

using Backlog.Tests;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.UnitTests.Plans.Storage;

/// <summary>
/// The plan's read port answers what the Plans queries answered when they loaded the aggregate:
/// for the same row, <see cref="SqlitePlanReads"/> equals the plan the repository loads, mapped —
/// every field, in stored order, with the contradictions and each value the plan works out on the
/// way in, documents written by hand included (local ADR 0085 §6).
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqlitePlanReadsTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static DateOnly Day(int day) => new(2026, 3, day);

    private readonly TemporaryDirectory _temp = new("plan-reads-tests");
    private readonly SqliteRoadmapPlanRepository _repository;
    private readonly SqlitePlanReads _reads;

    public SqlitePlanReadsTests()
    {
        _repository = new SqliteRoadmapPlanRepository(_temp.Path);
        _reads = new SqlitePlanReads(() => _temp.Path);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_store_reads_as_the_empty_plan()
    {
        var read = await _reads.ReadAsync(Cancellation);

        Assert.True(read.IsEmpty);
        Assert.Equal(await ProjectedAsync(), Serialize(read));
    }

    [Fact]
    public async Task The_plan_is_what_the_aggregate_holds()
    {
        await _repository.SaveAsync(Seeded(), Cancellation);

        var read = await _reads.ReadAsync(Cancellation);

        Assert.Equal(await ProjectedAsync(), Serialize(read));
        Assert.Equal(3, read.Items.Count);
        Assert.NotEmpty(read.Contradictions);
        Assert.Equal(2, read.Bands["backlog"]);
    }

    /// <summary>A document written by hand, as an older build or another device left it: a block
    /// with no id, one with a blank title, an id twice, a dependency on nothing in the plan, a
    /// window that ends before it starts, untrimmed titles, aliases in another case, no tag, the
    /// default lane named, an unknown priority and kind, and a band colour outside the sanctioned
    /// set. Each reads as the plan the aggregate loads from it.</summary>
    [Fact]
    public async Task A_hand_written_document_reads_as_the_aggregate_reads_it()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var milestone = Guid.NewGuid();
        var nowhere = Guid.NewGuid();
        await WriteAsync($$"""
            {"version":1,
             "items":[
               {"id":"{{first}}","title":"  Ship sync ","start":"2026-03-10","end":"2026-03-02","priority":"Urgent","repositories":[" Backlog","backlog","TOOLS"],"lane":"","dependsOn":["{{nowhere}}","{{milestone}}","{{milestone}}",""],"knowledge":[" a.md ","a.md",""]},
               {"id":"{{first}}","title":"The same id again","start":"2026-03-01","end":"2026-03-02"},
               {"id":"not-a-guid","title":"No id","start":"2026-03-01","end":"2026-03-02"},
               {"id":"{{Guid.NewGuid()}}","title":"   ","start":"2026-03-01","end":"2026-03-02"},
               {"id":"{{second}}","title":"Plan B","start":"2026-03-01","end":"2026-03-05","tag":"Plan-B","lane":"Later","dependsOn":["{{first}}"],"placedByImport":"Effort","endPinned":true,"completedOn":"2026-03-04","myDayOn":"2026-03-03","backlogEntryId":"{{Guid.NewGuid()}}","notes":"kept"}
             ],
             "milestones":[
               {"id":"{{milestone}}","title":" Release ","on":"2026-03-04","kind":"Unheard-of","repositories":["Backlog"],"dependsOn":["{{second}}","{{nowhere}}"],"planWide":true},
               {"id":"{{milestone}}","title":"Twice","on":"2026-03-09"},
               {"id":"{{Guid.NewGuid()}}","title":"","on":"2026-03-09"}
             ],
             "bands":{"Backlog":3,"tools":9,"":1}
            }
            """);

        var read = await _reads.ReadAsync(Cancellation);

        Assert.Equal(await ProjectedAsync(), Serialize(read));
        Assert.Equal(["Ship sync", "Plan B"], read.Items.Select(item => item.Title));
        Assert.Equal([milestone], read.Items[0].DependsOn);
        Assert.Equal("Release", Assert.Single(read.Milestones).Title);
        Assert.Equal(["backlog"], read.Bands.Keys);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not json")]
    public async Task A_document_that_does_not_read_is_the_empty_plan(string document)
    {
        await WriteAsync(document);

        var read = await _reads.ReadAsync(Cancellation);

        Assert.True(read.IsEmpty);
        Assert.Equal(await ProjectedAsync(), Serialize(read));
    }

    [Fact]
    public async Task The_reads_follow_the_root_as_it_moves()
    {
        using var other = new TemporaryDirectory("plan-reads-moved");
        var root = _temp.Path;
        var reads = new SqlitePlanReads(() => root);
        var elsewhere = RoadmapPlan.Empty();
        elsewhere.AddItem("Elsewhere", PlannedWindow.Of(Day(2), Day(3)));
        await new SqliteRoadmapPlanRepository(other.Path).SaveAsync(elsewhere, Cancellation);

        Assert.True((await reads.ReadAsync(Cancellation)).IsEmpty);

        root = other.Path;

        Assert.Equal("Elsewhere", Assert.Single((await reads.ReadAsync(Cancellation)).Items).Title);
    }

    /// <summary>A plan that between them fills every field a <see cref="RoadmapPlanDto"/> holds: lanes,
    /// repositories, a linked entry, notes, a tag of its own, knowledge, an import placement, a pinned
    /// end, a completion, a My Day, dependencies with a contradiction among them, a plan-wide
    /// milestone and a band colour.</summary>
    private static RoadmapPlan Seeded()
    {
        var plan = RoadmapPlan.Rehydrate([], [], BandColours.Of([new KeyValuePair<string, int>("backlog", 2)]));
        var first = Item(plan.AddItem(new AddItem.Command(
            "Sync", Day(2), Day(10), PlanningPriority.High, ["backlog", "tools"], "Now", Guid.NewGuid(), "Notes", "sync-tag", ["#brain:projects/sync.md"])));
        var second = Item(plan.AddImportedItem("Imported", PlanningTag.Of("imported"), PlannedWindow.Of(Day(5), Day(12)), ImportPlacement.Effort));
        var third = Item(plan.AddItem(new AddItem.Command("Phone", Day(3), Day(6))));
        plan.AddDependency(second.Id, first.Id);
        plan.PinEnd(third.Id, Day(8));
        plan.CompleteItem(third.Id, Day(7));
        plan.PutPlanOnMyDay(new PutPlanOnMyDay.Command("sync-tag", Day(4)));
        var release = Assert.IsType<Ok<Milestone>>(plan.AddMilestone(new AddMilestone.Command("Release", Day(14), MilestoneKind.Release, ["backlog"], IsPlanWide: true)).Value).Value;
        plan.AddDependency(release.Id, second.Id);
        return plan;
    }

    private static RoadmapItem Item(Result<RoadmapItem> added) => Assert.IsType<Ok<RoadmapItem>>(added.Value).Value;

    private async Task<string> ProjectedAsync() => Serialize((await _repository.LoadAsync(Cancellation)).ToDto());

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    private async Task WriteAsync(string document)
    {
        // A load first creates the schema, as any first read does.
        await _repository.LoadAsync(Cancellation);
        await using var connection = new SqliteConnection($"Data Source={_repository.DatabasePath}");
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO work_plan (id, document, updated_at) VALUES ($id, $document, $updated_at)
            ON CONFLICT(id) DO UPDATE SET document = excluded.document;
            """;
        command.Parameters.AddWithValue("$id", SqliteRoadmapPlanRepository.PlanRowId);
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$updated_at", "2026-03-01T08:00:00.0000000+00:00");
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }
}
