using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.Features.SyncLinkedTasks;

namespace Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks;

/// <summary>
/// Where the sync files a linked task when its target has no repository set (local
/// ADR 0096 §18): under the target itself when the target is a repository, under
/// none otherwise. Requirement "Without a repository the target decides",
/// .devbook/domain/work/requirements.task.md. Kept apart from
/// <see cref="SyncLinkedTasksTests"/>, whose "A GitHub repository with another
/// repository set" would otherwise share a name's start with "A GitHub repository".
/// </summary>
public sealed class LinkedTaskFilingByTargetTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 9, 0, 0, TimeSpan.Zero);

    private readonly StubTaskConnector _connector = new();
    private readonly InMemoryTaskRepository _tasks = new();
    private readonly ManualTimeProvider _time = new(Now);

    /// <summary>The task is filed under its repository spelled the way the registry
    /// spells it, so the row does not read "No repo".</summary>
    [Fact]
    public async Task A_GitHub_repository()
    {
        // Given the connected GitHub repository JSdotNet/Backlog with no repository set
        // (typed in lower case; the registry spells it), and a new issue in it
        _connector.Capabilities = new(TargetIsRepository: true);
        var targets = new InMemoryConnectedTargets(new ConnectedTarget(StubTaskConnector.Id, "jsdotnet/backlog"));
        var registry = new FakeRepositoryDirectory([new TasksRepositoryRef("backlog", "JSdotNet", "Backlog")]);
        _connector.Items.Add(Item("I_1"));

        // When the sync runs
        await SyncAsync(targets, registry, "jsdotnet/backlog");

        // Then the issue's task is filed under JSdotNet/Backlog
        Assert.Equal(["JSdotNet/Backlog"], Assert.Single(_tasks.Entries.Values).RepoIds);
    }

    [Fact]
    public async Task A_spec_manager_product()
    {
        // Given a connected spec-manager product with no repository set — while the
        // registry knows JSdotNet/Backlog — and a new item in it
        var targets = new InMemoryConnectedTargets(new ConnectedTarget(StubTaskConnector.Id, "JSdotNet/Backlog"));
        var registry = new FakeRepositoryDirectory([new TasksRepositoryRef("backlog", "JSdotNet", "Backlog")]);
        _connector.Items.Add(Item("I_1"));

        // When the sync runs
        await SyncAsync(targets, registry, "JSdotNet/Backlog");

        // Then the item's task is filed under no repository
        Assert.Empty(Assert.Single(_tasks.Entries.Values).RepoIds);
    }

    private async Task SyncAsync(InMemoryConnectedTargets targets, FakeRepositoryDirectory registry, string target)
    {
        var result = await new SyncLinkedTasksCommandHandler([_connector], _tasks, targets, _time, registry)
            .Handle(new SyncLinkedTasksCommand(StubTaskConnector.Id, target), TestContext.Current.CancellationToken);
        Assert.IsType<Ok<LinkedTaskSyncSummary>>(result.Value);
    }

    private static SourceItem Item(string externalId) =>
        new(
            externalId,
            $"#{externalId}",
            $"Item {externalId}",
            $"https://example.test/{externalId}",
            $"Body of {externalId}",
            NormalisedSourceState.Open,
            "open",
            Assignee: null,
            UpdatedAt: Now.AddDays(-1),
            Labels: [],
            Effort: null,
            DueOn: null);
}
