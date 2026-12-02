extern alias DesktopHarness;

using Backlog.Modules.Work.Adapters.Goals.Sqlite;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;
using Backlog.Tests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// An import is one change set (local ADR 0071 §2), in the desktop harness's own
/// composition: the tasks it creates and the roadmap plan document it lays out land in
/// the journal under the one change set labelled "Import of +tag", so a restore takes
/// them back together.
/// </summary>
[Collection(RoadmapImportCollection.Name)]
public sealed class ImportPlanChangeSetTests
{
    private const string Document =
        "# Imported plans on the roadmap\n`plan` `+journalplan` `id:the-item` `repo:backlog`\n\n"
        + "What the plan is about.\n\n"
        + "# First prompt\n`prompt` `+journalplan` `id:first` `effort:3`\n\n"
        + "# Second prompt\n`prompt` `+journalplan` `id:second` `after:first` `effort:2`\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_import_yields_one_change_set_holding_the_tasks_and_the_roadmap_plan()
    {
        using var harness = new Harness();
        using var scope = harness.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskItems>();
        var databasePath = scope.ServiceProvider.GetRequiredService<RootedSqliteGoalRepository>().DatabasePath;

        var before = (await JournalRows.ReadAsync(databasePath, Ct)).Select(row => row.Sequence).DefaultIfEmpty(0).Max();

        var result = await tasks.ImportPlanAsync(Document, cancellationToken: Ct);
        var imported = Assert.IsType<Ok<ImportPlanResultDto>>(result.Value).Value;
        Assert.Equal(2, imported.Created);
        Assert.Equal(1, imported.Roadmap?.Created);

        // The harness's own background passes write beside the import, so the rows after the
        // snapshot are not all the import's: its set is the one the revisions of the entries
        // it created name, and a background pass's task write under a set of its own is not it.
        var after = (await JournalRows.ReadAsync(databasePath, Ct)).Where(row => row.Sequence > before).ToList();
        var created = imported.Entries.Select(entry => entry.Id.ToString("D")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var createdRows = after.Where(row => row.DocumentKind == "task" && created.Contains(row.DocumentId)).ToList();
        Assert.Equal(created.Count, createdRows.Count);
        var changeSet = Assert.Single(createdRows.Select(row => row.ChangeSetId).Distinct());
        var rows = after.Where(row => row.ChangeSetId == changeSet).ToList();

        Assert.All(rows, row => Assert.Equal("Import of +journalplan", row.Label));
        Assert.Equal(2, rows.Count(row => row.DocumentKind == "task"));
        Assert.Single(rows, row => row.DocumentKind == "work-plan");
        Assert.Equal(3, rows.Count);
        Assert.All(rows.Where(row => row.DocumentKind == "task"), row => Assert.Null(row.Before));
        // No other set carries the import's label: it is one change set, not one per write.
        Assert.All(after.Where(row => row.Label == "Import of +journalplan"), row => Assert.Equal(changeSet, row.ChangeSetId));
    }

    private sealed class Harness : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureServices(services => services.AddSingleton<IAppFeatureSettings>(new AllFeaturesOn()));
    }
}
