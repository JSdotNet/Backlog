using System.Globalization;

using Backlog.Modules.Work.Plans.Storage;

using Backlog.Modules.Work.Storage;

using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.Domain;

using Microsoft.Data.Sqlite;
using Backlog.Modules.Work.UnitTests.Storage;
using Backlog.Modules.Work.UnitTests.Tasks.Storage;

namespace Backlog.Modules.Work.UnitTests.Plans.Storage;

/// <summary>
/// The plan's row as the document that travels between devices (local ADR 0088
/// §1): read as its stored text and stamp, written back verbatim at the
/// stamp it arrived with, and never overwritten with something that is not a plan.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteRoadmapPlanReplicaTests : IDisposable
{
    private static readonly DateTimeOffset Morning = new(2026, 9, 29, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("roadmap-replica-tests");
    private string _root => _temp.Path;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Device(string name) => Path.Combine(_root, name);

    [Fact]
    public void The_row_holds_the_plan_document()
    {
        Assert.Equal(RoadmapReplicaDocument.Plan, new SqliteRoadmapPlanRepository(Device("a")).Document);
    }

    /// <summary>ADR 0088 §2: no row means no plan document, so a device
    /// that never planned sends nothing.</summary>
    [Fact]
    public async Task A_workspace_that_never_saved_a_plan_has_no_document()
    {
        Assert.Null(await new SqliteRoadmapPlanRepository(Device("a")).ReadAsync(Cancellation));
    }

    [Fact]
    public async Task The_document_is_the_stored_column_and_its_stamp()
    {
        var plans = new SqliteRoadmapPlanRepository(Device("a"));
        var plan = RoadmapPlan.Empty();
        plan.AddItem("Ship sync", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
        await plans.SaveAsync(plan, Cancellation);

        var copy = await plans.ReadAsync(Cancellation);

        Assert.NotNull(copy);
        Assert.Equal(await ScalarAsync(plans.DatabasePath, "SELECT document FROM work_plan;"), copy.Content);
        Assert.Equal(
            DateTimeOffset.Parse(
                (await ScalarAsync(plans.DatabasePath, "SELECT updated_at FROM work_plan;"))!,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind),
            copy.UpdatedAt);
    }

    /// <summary>ADR 0088 §4, at the store: what one device wrote, another
    /// takes whole — the same items, milestones and band colours, at the same
    /// <c>updated_at</c>.</summary>
    [Fact]
    public async Task A_copy_written_on_another_device_loads_as_the_same_plan_at_the_same_stamp()
    {
        var a = new SqliteRoadmapPlanRepository(Device("a"));
        var b = new SqliteRoadmapPlanRepository(Device("b"));

        var plan = RoadmapPlan.Rehydrate([], [], BandColours.Of([new KeyValuePair<string, int>("backlog", 4)]));
        plan.AddItem("Ship sync", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
        plan.AddMilestone("1.0", new DateOnly(2026, 10, 31), MilestoneKind.Release);
        await a.SaveAsync(plan, Cancellation);

        var sent = (await a.ReadAsync(Cancellation))!;
        Assert.True(await b.TryWriteAsync(sent, Cancellation));

        var loaded = await b.LoadAsync(Cancellation);
        Assert.Equal("Ship sync", Assert.Single(loaded.Items).Title);
        Assert.Equal("1.0", Assert.Single(loaded.Milestones).Title);
        Assert.Equal(4, loaded.BandColours.For("backlog"));
        Assert.Equal(sent, await b.ReadAsync(Cancellation));
    }

    /// <summary>A pinned end travels inside the plan document: the copy one device sent
    /// is the plan, pin included, on the device that took it.</summary>
    [Fact]
    public async Task A_pinned_end_travels_with_the_copy_and_a_copy_without_it_reads_as_unpinned()
    {
        var a = new SqliteRoadmapPlanRepository(Device("a"));
        var b = new SqliteRoadmapPlanRepository(Device("b"));
        var plan = RoadmapPlan.Empty();
        var id = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("Move devbook", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9))).Value).Value.Id;
        plan.PinEnd(id, new DateOnly(2026, 10, 30));
        await a.SaveAsync(plan, Cancellation);

        Assert.True(await b.TryWriteAsync((await a.ReadAsync(Cancellation))!, Cancellation));

        var taken = Assert.Single((await b.LoadAsync(Cancellation)).Items);
        Assert.True(taken.EndPinned);
        Assert.Equal(new DateOnly(2026, 10, 30), taken.Window.End);

        var older = """{"version":1,"items":[{"id":"7f3c0a52-0d0b-4a07-9d55-2f4a6b1c1111","title":"Old","start":"2026-10-01","end":"2026-10-09"}],"milestones":[],"bands":{}}""";
        Assert.True(await b.TryWriteAsync(new RoadmapReplicaCopyDto(older, Morning), Cancellation));
        Assert.False(Assert.Single((await b.LoadAsync(Cancellation)).Items).EndPinned);
    }

    /// <summary>A completion day travels inside the plan document: the copy one device sent
    /// carries it to the device that took it, and a copy without it reads as open.</summary>
    [Fact]
    public async Task A_completion_day_travels_with_the_copy_and_a_copy_without_it_reads_as_open()
    {
        var a = new SqliteRoadmapPlanRepository(Device("a"));
        var b = new SqliteRoadmapPlanRepository(Device("b"));
        var plan = RoadmapPlan.Empty();
        var id = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("Write the launch post", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9))).Value).Value.Id;
        plan.CompleteItem(id, new DateOnly(2026, 10, 7));
        await a.SaveAsync(plan, Cancellation);

        Assert.True(await b.TryWriteAsync((await a.ReadAsync(Cancellation))!, Cancellation));

        Assert.Equal(new DateOnly(2026, 10, 7), Assert.Single((await b.LoadAsync(Cancellation)).Items).CompletedOn);

        var older = """{"version":1,"items":[{"id":"7f3c0a52-0d0b-4a07-9d55-2f4a6b1c1111","title":"Old","start":"2026-10-01","end":"2026-10-09"}],"milestones":[],"bands":{}}""";
        Assert.True(await b.TryWriteAsync(new RoadmapReplicaCopyDto(older, Morning), Cancellation));
        Assert.Null(Assert.Single((await b.LoadAsync(Cancellation)).Items).CompletedOn);
    }

    /// <summary>A plan's My Day date travels inside the plan document on the task feed
    /// (local ADRs 0097 §15 and 0088 §4): the copy one device sent carries it to the device that
    /// took it, taking it off travels the same way, and a copy written before the field
    /// existed reads as on no My Day.</summary>
    [Fact]
    public async Task A_plans_my_day_date_travels_with_the_copy_and_a_copy_without_it_reads_as_on_none()
    {
        var a = new SqliteRoadmapPlanRepository(Device("a"));
        var b = new SqliteRoadmapPlanRepository(Device("b"));
        var plan = RoadmapPlan.Empty();
        plan.AddItem("Zero trust auth", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)), tag: PlanningTag.Of("zero-trust-auth"));
        Assert.IsType<Ok<IReadOnlyList<RoadmapItem>>>(plan.PutPlanOnMyDay(PlanningTag.Of("zero-trust-auth"), new DateOnly(2026, 10, 6)).Value);
        await a.SaveAsync(plan, Cancellation);

        var sent = (await a.ReadAsync(Cancellation))!;
        Assert.Contains("\"myDayOn\":\"2026-10-06\"", sent.Content, StringComparison.Ordinal);
        Assert.True(await b.TryWriteAsync(sent, Cancellation));

        Assert.Equal(new DateOnly(2026, 10, 6), Assert.Single((await b.LoadAsync(Cancellation)).Items).MyDayOn);

        plan.PutPlanOnMyDay(PlanningTag.Of("zero-trust-auth"), null);
        await a.SaveAsync(plan, Cancellation);
        var later = (await a.ReadAsync(Cancellation))! with { UpdatedAt = Morning.AddDays(30) };
        Assert.DoesNotContain("myDayOn", later.Content, StringComparison.Ordinal);
        Assert.True(await b.TryWriteAsync(later, Cancellation));
        Assert.Null(Assert.Single((await b.LoadAsync(Cancellation)).Items).MyDayOn);

        var older = """{"version":1,"items":[{"id":"7f3c0a52-0d0b-4a07-9d55-2f4a6b1c1111","title":"Old","start":"2026-10-01","end":"2026-10-09"}],"milestones":[],"bands":{}}""";
        Assert.True(await b.TryWriteAsync(new RoadmapReplicaCopyDto(older, Morning), Cancellation));
        Assert.Null(Assert.Single((await b.LoadAsync(Cancellation)).Items).MyDayOn);
    }

    /// <summary>Verbatim, never re-serialised: a newer build's field survives on disk
    /// even though this build does not know it (ADR 0088 §2).</summary>
    [Fact]
    public async Task A_copy_is_stored_verbatim_with_fields_this_build_does_not_know()
    {
        var plans = new SqliteRoadmapPlanRepository(Device("a"));
        var content = """{"version":2,"items":[],"milestones":[],"bands":{},"swimlanes":["later"]}""";

        Assert.True(await plans.TryWriteAsync(new RoadmapReplicaCopyDto(content, Morning), Cancellation));

        Assert.Equal(content, await ScalarAsync(plans.DatabasePath, "SELECT document FROM work_plan;"));
        Assert.Equal(
            Morning.ToString("O", CultureInfo.InvariantCulture),
            await ScalarAsync(plans.DatabasePath, "SELECT updated_at FROM work_plan;"));
    }

    /// <summary>ADR 0088 §2, at the store: a payload that is not a plan is
    /// refused and the row stays as it is.</summary>
    [Theory]
    [InlineData("not json at all")]
    [InlineData("[1,2,3]")]
    [InlineData("""{"storyPointsPerWeek":5}""")]
    [InlineData("""{"version":1,"items":"many"}""")]
    [InlineData("")]
    public async Task A_payload_that_is_not_a_plan_is_refused_and_the_row_is_untouched(string content)
    {
        var plans = new SqliteRoadmapPlanRepository(Device("a"));
        var plan = RoadmapPlan.Empty();
        plan.AddItem("Keep me", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
        await plans.SaveAsync(plan, Cancellation);
        var before = await plans.ReadAsync(Cancellation);

        Assert.False(await plans.TryWriteAsync(new RoadmapReplicaCopyDto(content, Morning.AddYears(1)), Cancellation));

        Assert.Equal(before, await plans.ReadAsync(Cancellation));
    }

    /// <summary>
    /// A save after a copy was taken stamps past it, whatever this machine's clock
    /// says. A copy from a PC whose clock runs ahead would otherwise outrank every edit
    /// made here until this clock caught up, and the edit would lose to the plan it was
    /// made on — the rule the task aggregate keeps for its own stamps.
    /// </summary>
    [Fact]
    public async Task A_save_after_taking_a_copy_from_the_future_stamps_past_it()
    {
        var plans = new SqliteRoadmapPlanRepository(Device("a"));
        var ahead = DateTimeOffset.UtcNow.AddHours(3);
        await plans.TryWriteAsync(new RoadmapReplicaCopyDto("""{"version":1}""", ahead), Cancellation);

        var plan = await plans.LoadAsync(Cancellation);
        plan.AddItem("Edited here", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
        await plans.SaveAsync(plan, Cancellation);

        Assert.True((await plans.ReadAsync(Cancellation))!.UpdatedAt > ahead);
    }

    /// <summary>
    /// A repository-alias backstop move (local ADR 0102 §4) is the same re-key every
    /// device makes to its own copy, so it is stored at the copy's own stamp: stamped
    /// now, a stale copy would outrank the relabelling device's plan.
    /// </summary>
    [Fact]
    public async Task A_save_keeping_the_stamp_stores_the_plan_at_the_stamp_it_already_had()
    {
        IRoadmapPlanRepository plans = new RootedSqliteRoadmapPlanRepository(() => Device("a"));
        var replica = new SqliteRoadmapPlanRepository(Device("a"));
        await replica.TryWriteAsync(new RoadmapReplicaCopyDto("""{"version":1}""", Morning), Cancellation);

        var plan = await plans.LoadAsync(Cancellation);
        plan.AddItem("Filed under the old alias", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
        await plans.SaveKeepingStampAsync(plan, Cancellation);

        Assert.Equal(Morning, (await replica.ReadAsync(Cancellation))!.UpdatedAt);
        Assert.Equal("Filed under the old alias", (await plans.LoadAsync(Cancellation)).Items.Single().Title);
    }

    [Fact]
    public async Task A_save_keeping_the_stamp_with_no_plan_stored_yet_stores_it_as_a_new_one()
    {
        var plans = new SqliteRoadmapPlanRepository(Device("a"));
        var plan = RoadmapPlan.Empty();
        plan.AddItem("First", PlannedWindow.Of(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));

        await plans.SaveKeepingStampAsync(plan, Cancellation);

        Assert.NotNull(await plans.ReadAsync(Cancellation));
        Assert.Single((await plans.LoadAsync(Cancellation)).Items);
    }

    [Fact]
    public async Task The_rooted_repository_answers_for_the_folder_it_points_at()
    {
        var root = Device("a");
        IRoadmapReplicaStore rooted = new RootedSqliteRoadmapPlanRepository(() => root);

        Assert.Equal(RoadmapReplicaDocument.Plan, rooted.Document);
        Assert.True(await rooted.TryWriteAsync(new RoadmapReplicaCopyDto("""{"version":1}""", Morning), Cancellation));
        Assert.Equal(Morning, (await new SqliteRoadmapPlanRepository(root).ReadAsync(Cancellation))!.UpdatedAt);
    }

    private static async Task<string?> ScalarAsync(string databasePath, string sql)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync() as string;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
