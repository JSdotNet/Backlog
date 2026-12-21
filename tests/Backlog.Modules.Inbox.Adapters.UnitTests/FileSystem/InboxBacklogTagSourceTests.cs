using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem;

/// <summary>
/// The backlog's tag vocabulary as the Inbox's picker may offer it. What these
/// pin is the one translation the adapter makes: a backlog entry's stored tags
/// carry a sigil for a person or a roadmap item and none for a general tag, and
/// only the general ones are words the Inbox can write back on to an entry.
/// </summary>
public sealed class InboxBacklogTagSourceTests
{
    [Fact]
    public async Task Offers_the_general_tags_every_entry_uses_once_each_in_first_seen_order()
    {
        var tasks = new ListingTaskItems(
            Entry("First", ["infra", "Deploy"]),
            Entry("Second", ["deploy", "sync"]),
            Entry("Third", []));

        var tags = await new InboxBacklogTagSource(tasks).TagsInUseAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["infra", "Deploy", "sync"], tags);
    }

    [Fact]
    public async Task Leaves_out_people_and_roadmap_items()
    {
        var tasks = new ListingTaskItems(Entry("One", ["@bob", "+release-q4", "infra"]));

        var tags = await new InboxBacklogTagSource(tasks).TagsInUseAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["infra"], tags);
    }

    [Fact]
    public async Task An_empty_backlog_offers_nothing()
    {
        var tags = await new InboxBacklogTagSource(new ListingTaskItems()).TagsInUseAsync(TestContext.Current.CancellationToken);

        Assert.Empty(tags);
    }

    private static TaskView Entry(string title, IReadOnlyList<string> tags) =>
        new(Guid.NewGuid(), title, string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Draft, null, tags, 0, 0, 0, []);

    /// <summary>The Tasks facade with a fixed list and nothing else: the
    /// adapter only ever reads.</summary>
    // Differs from RecordingTaskItems: answers a fixed list and refuses every write.
    private sealed class ListingTaskItems(params TaskView[] entries) : TaskHandlersDouble
    {
        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskView>>(entries);

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
