using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The band's writes name the person (local ADR 0071 §3), read back from the journal the
/// real store's triggers write into this test's own <c>backlog.db</c>: a drag is one
/// <c>person</c> change set and leaves no unknown-writer one, and the keep-up the band
/// runs when it opens is the system's own pass.
/// </summary>
public sealed class RoadmapBandChangeSetTests : RoadmapBandHarness
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_drag_is_one_person_change_set_and_no_unknown_writer_one()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: Ct)).Value);

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();
        var bar = timeline.Instance.Bars.Single();
        var before = (await ReadAsync()).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

        await band.InvokeAsync(() => timeline.Instance.OnBarChanged.InvokeAsync(
            new RoadmapChange(bar.Id, bar.RowId, new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 6), RoadmapDrag.Move)));

        var rows = (await ReadAsync()).Where(row => row.Sequence > before).ToList();
        var row = Assert.Single(rows);
        Assert.Equal("work-plan", row.DocumentKind);
        Assert.Equal("person", row.Actor);
        Assert.Equal("moving a roadmap item", row.Label);
    }

    [Fact]
    public async Task Opening_the_band_files_its_keep_up_under_the_system_never_an_unknown_writer()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: Ct)).Value);
        var before = (await ReadAsync()).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

        using var context = Context();
        Drawn(context);

        var rows = (await ReadAsync()).Where(row => row.Sequence > before).ToList();
        Assert.DoesNotContain(rows, row => row.Actor == "unknown");
        Assert.All(rows, row => Assert.Equal("system", row.Actor));
    }

    /// <summary>
    /// A task written inside a person's change set raises the work change on that flow.
    /// The keep-up it triggers is still the system's own pass, in a set of its own: the
    /// person's set holds the task, never the plan the projection moved, so restoring the
    /// person's gesture does not take back the roadmap's keeping up.
    /// </summary>
    [Fact]
    public async Task A_keep_up_a_persons_task_write_triggers_files_the_plan_under_its_own_system_set()
    {
        Configure("JSdotNet/Backlog");
        var entries = TasksTestHost.EntriesFor(Settings);
        Assert.IsNotType<Error>((await entries.ImportPlanAsync(
            "# One\n`task` `+plan-a` `effort:7`\n\n# Two\n`task` `+plan-a` `effort:7`\n", cancellationToken: Ct)).Value);
        Assert.IsNotType<Error>((await Planning.ImportPlanItemsAsync(
            [new PlanImportEntryDto("Plan A", "plan-a", RepositoryAliases: ["backlog"])], cancellationToken: Ct)).Value);

        var item = Assert.Single((await Planning.GetPlanAsync(Ct)).Items);

        using var context = Context();
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(component => component.Today, new DateOnly(2026, 10, 12)));
        band.WaitForAssertion(() => Assert.Equal(new DateOnly(2026, 10, 23), DrawnEnd(band, item.Id)));
        var before = (await ReadAsync()).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

        var person = ChangeSet.Start(ChangeActor.Person, "marking One done");
        using (ChangeContext.Enter(person))
        {
            var one = Assert.Single(await entries.ListAsync(Ct), task => task.Title == "One");
            Assert.IsNotType<Error>((await entries.SaveFromTextAsync(
                one.Id, "# One\n`task` `+plan-a` `effort:7` `!done` `completed:2026-10-12`\n", one.Order, cancellationToken: Ct)).Value);
            WorkChanges.Raise();
        }

        // The band stores before it reads the plan it draws, so a drawn window is a stored one.
        band.WaitForAssertion(() => Assert.Equal(new DateOnly(2026, 10, 16), DrawnEnd(band, item.Id)));
        var rows = (await ReadAsync()).Where(row => row.Sequence > before).ToList();
        var plan = Assert.Single(rows, row => row.DocumentKind == "work-plan");
        Assert.Equal("system", plan.Actor);
        Assert.Equal("keeping the roadmap up with the work", plan.Label);
        Assert.All(rows.Where(row => row.Label == "marking One done"), row => Assert.Equal("task", row.DocumentKind));
    }

    private static DateOnly DrawnEnd(IRenderedComponent<RoadmapBand> band, Guid itemId) =>
        band.FindComponent<RoadmapTimeline>().Instance.Bars
            .Where(bar => RoadmapPlanView.NodeIdOf(bar.Id) == itemId)
            .Select(bar => bar.End)
            .DefaultIfEmpty(DateOnly.MinValue)
            .Max();

    private sealed record JournalRow(long Sequence, string Actor, string? Label, string DocumentKind);

    /// <summary>The journal's revisions with the change set each belongs to, straight
    /// from the database the band's store writes.</summary>
    private async Task<IReadOnlyList<JournalRow>> ReadAsync()
    {
        var path = SqliteTaskRepository.DatabasePathFor(Settings.RootDirectory);
        if (!File.Exists(path)) return [];

        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(Ct);

        await using var exists = connection.CreateCommand();
        exists.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'revisions';";
        if (Convert.ToInt64(await exists.ExecuteScalarAsync(Ct)) == 0) return [];

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT r.sequence, c.actor_kind, c.label, r.document_kind
            FROM revisions r JOIN change_sets c ON c.id = r.change_set_id
            ORDER BY r.sequence;
            """;

        var rows = new List<JournalRow>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(new JournalRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3)));
        }

        return rows;
    }
}
