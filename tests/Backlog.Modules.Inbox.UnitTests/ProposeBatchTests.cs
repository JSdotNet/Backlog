using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.ProposeBatch;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// The "Before you route" question: what a batch would do, asked before it is
/// done. The items are sorted as the route sorts them, the tag is minted as the
/// route mints it, and the dependencies are the Dependency Proposal's — read
/// against the backlog's open tasks when the host has them.
/// </summary>
public sealed class ProposeBatchTests
{
    private const string TagShape = @"^\+[a-z0-9-]+-[0-9a-f]{8}$";

    [Fact]
    public async Task A_selection_is_proposed_with_a_fresh_tag_its_routable_items_and_their_dependencies()
    {
        var store = new InMemoryInboxStore();
        var first = new InboxItem(Guid.CreateVersion7(), "Set up the pipeline", string.Empty, null, Items.Noon, Items.Noon,
            ContentKind.Text, new InboxSource(InboxEnumMap.ManualChannel, null), replicaBacked: false);
        first.SetRepoIds(["a/one"]);
        var second = new InboxItem(Guid.CreateVersion7(), "Deploy the preview", "Once we set up the pipeline.", null, Items.Noon, Items.Noon,
            ContentKind.Text, new InboxSource(InboxEnumMap.ManualChannel, null), replicaBacked: false);
        var routed = Items.Manual("Already routed");
        routed.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        store.Seed(first);
        store.Seed(second);
        store.Seed(routed);

        var result = await Propose(store, [first.Id, routed.Id, second.Id]);

        var ok = Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value);
        Assert.Matches(TagShape, ok.Value.PlanTag);
        Assert.StartsWith("+inbox-batch-", ok.Value.PlanTag, StringComparison.Ordinal);
        Assert.Equal([first.Id, second.Id], ok.Value.Items.Select(item => item.Id));
        Assert.Equal(["a/one"], ok.Value.Items[0].RepoIds);
        Assert.Equal("Deploy the preview", ok.Value.Items[1].Title);

        var dependency = Assert.Single(ok.Value.Dependencies);
        Assert.Equal((second.Id, first.Id), (dependency.From, dependency.To.Id));
        Assert.Equal("set up the pipeline", dependency.Reason);

        Assert.Equal(routed.Id, Assert.Single(ok.Value.Refused).Id);
        Assert.Null(ok.Value.Deferred);
        Assert.Empty(store.ItemWrites);
    }

    [Fact]
    public async Task The_backlogs_open_tasks_are_read_so_an_item_can_wait_on_one()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual("Follow up on https://github.com/a/one/pull/9");
        store.Seed(item);
        var task = new InboxTaskReferenceDto(Guid.CreateVersion7(), null, "Ship the parser", ["a/one"], [], ["https://github.com/a/one/pull/9"]);
        var references = new FakeTaskReferences(task);

        var result = await Propose(store, [item.Id], references: references);

        var dependency = Assert.Single(Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value).Value.Dependencies);
        Assert.Equal(DependencyTargetKind.Task, dependency.To.Kind);
        Assert.Equal(task.Id.ToString("D"), dependency.To.After);
        Assert.Equal(1, references.Calls);
    }

    [Fact]
    public async Task A_link_and_a_title_both_match_and_the_one_dependency_quotes_the_link()
    {
        var store = new InMemoryInboxStore();
        var article = new InboxItem(Guid.CreateVersion7(), "Read the design doc", string.Empty, "https://example.com/design", Items.Noon, Items.Noon,
            ContentKind.Text, new InboxSource(InboxEnumMap.ManualChannel, null), replicaBacked: false);
        var follow = new InboxItem(Guid.CreateVersion7(), "Summarise it", "Read the design doc at https://example.com/design.", null, Items.Noon, Items.Noon,
            ContentKind.Text, new InboxSource(InboxEnumMap.ManualChannel, null), replicaBacked: false);
        store.Seed(article);
        store.Seed(follow);

        var result = await Propose(store, [article.Id, follow.Id]);

        var dependency = Assert.Single(Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value).Value.Dependencies);
        Assert.Equal((follow.Id, article.Id), (dependency.From, dependency.To.Id));
        Assert.Equal("https://example.com/design", dependency.Reason);
    }

    [Fact]
    public async Task An_issue_number_in_another_repository_proposes_no_dependency()
    {
        var store = new InMemoryInboxStore();
        var item = new InboxItem(Guid.CreateVersion7(), "Follow up", "Do this after #123.", null, Items.Noon, Items.Noon,
            ContentKind.Text, new InboxSource(InboxEnumMap.ManualChannel, null), replicaBacked: false);
        item.SetRepoIds(["a/backlog"]);
        store.Seed(item);
        var task = new InboxTaskReferenceDto(Guid.CreateVersion7(), null, "Fix the login flow", ["a/website"], [new("a/website", 123)], []);

        var result = await Propose(store, [item.Id], references: new FakeTaskReferences(task));

        Assert.Empty(Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value).Value.Dependencies);
    }

    [Fact]
    public async Task Without_the_task_port_only_the_batchs_own_dependencies_are_proposed()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual("Follow up on https://github.com/a/one/pull/9");
        store.Seed(item);

        var result = await Propose(store, [item.Id]);

        var ok = Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value);
        Assert.Empty(ok.Value.Dependencies);
    }

    [Fact]
    public async Task A_list_is_proposed_under_its_name_with_the_count_of_deferred_items_that_stay()
    {
        var store = new InMemoryInboxStore();
        var list = InboxList.Create("Reading List", null, 0, Items.Noon);
        store.Seed(list);
        var open = Items.Manual("An article");
        open.MoveToList(list.Id);
        var later = Items.Manual("Later");
        later.MoveToList(list.Id);
        later.Defer(null, Items.Noon);
        var elsewhere = Items.Manual("Elsewhere");
        elsewhere.Defer(null, Items.Noon);
        store.Seed(open);
        store.Seed(later);
        store.Seed(elsewhere);

        var result = await Propose(store, [open.Id], list.Id);

        var ok = Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value);
        Assert.StartsWith("+reading-list-", ok.Value.PlanTag, StringComparison.Ordinal);
        Assert.Equal(1, ok.Value.Deferred);
    }

    /// <summary>A plan the caller names is the tag's stem, ahead of a list's
    /// name.</summary>
    [Fact]
    public async Task A_plan_title_names_the_tag_ahead_of_the_list()
    {
        var store = new InMemoryInboxStore();
        var list = InboxList.Create("Reading List", null, 0, Items.Noon);
        store.Seed(list);
        var item = Items.Manual("An article");
        item.MoveToList(list.Id);
        store.Seed(item);

        var titled = await Propose(store, [item.Id], planTitle: "Tasks sync polish");
        var titledInList = await Propose(store, [item.Id], list.Id, planTitle: "Tasks sync polish");

        Assert.Matches(@"^\+tasks-sync-polish-[0-9a-f]{8}$", Assert.IsType<Ok<InboxBatchProposalDto>>(titled.Value).Value.PlanTag);
        Assert.Matches(@"^\+tasks-sync-polish-[0-9a-f]{8}$", Assert.IsType<Ok<InboxBatchProposalDto>>(titledInList.Value).Value.PlanTag);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Without_a_plan_title_a_selection_keeps_the_batch_stem(string? planTitle)
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual();
        store.Seed(item);

        var result = await Propose(store, [item.Id], planTitle: planTitle);

        Assert.StartsWith("+inbox-batch-", Assert.IsType<Ok<InboxBatchProposalDto>>(result.Value).Value.PlanTag, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_that_is_gone_is_not_found()
    {
        var result = await Propose(new InMemoryInboxStore(), [Guid.CreateVersion7()], Guid.CreateVersion7());

        Assert.Equal(InboxErrors.ListNotFound, Assert.IsType<Failure>(result.Value).Error);
    }

    [Fact]
    public async Task Every_proposal_mints_a_new_tag()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual();
        store.Seed(item);

        var first = await Propose(store, [item.Id]);
        var second = await Propose(store, [item.Id]);

        Assert.NotEqual(Assert.IsType<Ok<InboxBatchProposalDto>>(first.Value).Value.PlanTag, Assert.IsType<Ok<InboxBatchProposalDto>>(second.Value).Value.PlanTag);
    }

    private static Task<Result<InboxBatchProposalDto>> Propose(
        InMemoryInboxStore store,
        IReadOnlyList<Guid> ids,
        Guid? listId = null,
        FakeTaskReferences? references = null,
        string? planTitle = null) =>
        new ProposeBatchQueryHandler(store, store, references)
            .Handle(new ProposeBatchQuery(ids, listId, planTitle), TestContext.Current.CancellationToken);
}
