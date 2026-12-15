using System.Globalization;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.Features.SyncLinkedTasks;
using Backlog.Modules.Work.UI.Tasks;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks;

/// <summary>
/// A failed sync seen end to end: the sync use case against a source that does not
/// answer, then the target's card on the Connectors settings page drawn from what
/// the sync left on the target. Requirement "A failed sync writes nothing and says
/// why", .devbook/domain/work/requirements.task.md.
/// </summary>
public sealed class LinkedTaskSyncFailureCardTests
{
    private const string Repo = "JSdotNet/Backlog";
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_source_cannot_be_reached()
    {
        // Given a connected target with one linked task, whose source does not answer
        var connector = new StubTaskConnector();
        var tasks = new InMemoryTaskRepository();
        var targets = new InMemoryConnectedTargets(new ConnectedTarget(StubTaskConnector.Id, Repo));
        var time = new ManualTimeProvider(Now);
        var handler = new SyncLinkedTasksCommandHandler([connector], tasks, targets, time, null);
        connector.Items.Add(new SourceItem(
            "I_1", "#I_1", "Item I_1", "https://example.test/I_1", "Body of I_1",
            NormalisedSourceState.Open, "open", Assignee: null, UpdatedAt: Now.AddDays(-1),
            Labels: [], Effort: null, DueOn: null));
        await handler.Handle(new SyncLinkedTasksCommand(StubTaskConnector.Id, Repo), TestContext.Current.CancellationToken);
        var task = Assert.Single(tasks.Entries.Values);
        var writes = tasks.Writes;
        connector.Items[0] = connector.Items[0] with { Title = "Renamed at the source", UpdatedAt = Now };
        connector.Failure = new TaskConnectorFetchException(TaskConnectorFetchFailure.Unreachable, "timed out");
        time.Now = Now.AddMinutes(20);

        // When its sync runs
        await handler.Handle(new SyncLinkedTasksCommand(StubTaskConnector.Id, Repo), TestContext.Current.CancellationToken);

        // Then no task changes, and the card says why the sync failed and when
        Assert.Equal(writes, tasks.Writes);
        Assert.Equal(("Item I_1", EntryStatus.Ready), (task.Title, task.Status));
        using var context = new BunitContext();
        context.Services.AddSingleton(new LinkedTaskSources([connector], targets));
        var page = context.Render<TaskConnectorSettings>();
        var when = Now.AddMinutes(20).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        Assert.Equal(
            $"Last sync failed {when}: Stub could not be reached for {Repo}.",
            Assert.Single(page.FindAll("[data-testid='task-connector-target-card-error']")).TextContent.Trim());
    }
}
