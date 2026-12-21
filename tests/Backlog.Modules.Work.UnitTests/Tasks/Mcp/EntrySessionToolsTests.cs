using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using ModelContextProtocol;
using Backlog.Modules.Work.UnitTests.Plans.Mcp;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Tasks.Mcp;

/// <summary>
/// <c>start_session</c>, the herdr mods' Start session action (local ADR 0093 §11): it queues a
/// request on the Tasks pane's terms — a saved prompt, outside every plan, in a repository the
/// entry names whose clone folder this machine has — and refuses everything else, queueing
/// nothing.
/// </summary>
public sealed class EntrySessionToolsTests
{
    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");
    private static readonly TasksRepositoryRef Other = new("other", "JSdotNet", "Other");
    private static readonly TasksRepositoryRef Old = new("old", "JSdotNet", "Old") { IsArchived = true };

    private const string BacklogClone = @"D:\Repos\Backlog";
    private const string OtherClone = @"D:\Repos\Other";

    private readonly RecordingEntrySessionRequests _requests = new();

    [Fact]
    public async Task A_saved_prompt_naming_one_repository_with_a_clone_folder_is_queued_there()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"]);

        var answer = await Tools(entry).StartSessionAsync(entry.Id, cancellationToken: TestContext.Current.CancellationToken);

        var asked = Assert.Single(_requests.Asked);
        Assert.Equal((entry.Id, "JSdotNet/Backlog", BacklogClone), asked);
        Assert.Equal("requested", answer.State);
        Assert.Equal("JSdotNet/Backlog", answer.Repository);
        Assert.Equal(0, answer.Position);
        Assert.Equal(_requests.Answered!.Id, answer.Id);
    }

    [Fact]
    public async Task A_prompt_naming_several_is_queued_in_the_repository_the_call_names()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog", "JSdotNet/Other"]);

        var answer = await Tools(entry).StartSessionAsync(entry.Id, repository: "jsdotnet/other", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((entry.Id, "JSdotNet/Other", OtherClone), Assert.Single(_requests.Asked));
        Assert.Equal("JSdotNet/Other", answer.Repository);
    }

    [Fact]
    public async Task An_archived_repository_is_left_out_so_the_one_left_needs_no_choice()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Old", "JSdotNet/Backlog"]);

        await Tools(entry).StartSessionAsync(entry.Id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("JSdotNet/Backlog", Assert.Single(_requests.Asked).Repository);
    }

    [Fact]
    public async Task An_entry_that_is_not_a_prompt_is_refused()
    {
        var entry = Entries.Entry("A task", repoIds: ["JSdotNet/Backlog"]);

        await AssertRefusedAsync(entry, "session_start.not_a_prompt");
    }

    [Fact]
    public async Task An_entry_of_a_roadmap_plan_is_refused_because_a_plan_is_queued_as_a_whole()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"], tags: ["+Herdr-Mods"]);

        var failure = await AssertRefusedAsync(entry, "session_start.plan_member");

        Assert.Contains("+Herdr-Mods", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A <c>+tag</c> no roadmap item carries names no plan: the Tasks pane offers Start
    /// session enabled for it, and so does the tool.</summary>
    [Fact]
    public async Task A_plan_tag_no_roadmap_item_carries_starts_on_its_own()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"], tags: ["+spike"]);

        await Tools(entry).StartSessionAsync(entry.Id, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((entry.Id, "JSdotNet/Backlog", BacklogClone), Assert.Single(_requests.Asked));
    }

    [Fact]
    public async Task A_prompt_naming_no_repository_is_refused()
    {
        var entry = Prompt(repoIds: []);

        await AssertRefusedAsync(entry, "session_start.no_repository");
    }

    [Fact]
    public async Task A_prompt_whose_repository_has_no_clone_folder_is_refused_naming_it()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"]);

        var failure = await AssertRefusedAsync(entry, "session_start.no_clone_folder", clones: []);

        Assert.Contains("JSdotNet/Backlog", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_prompt_naming_several_without_a_choice_is_refused_naming_them()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog", "JSdotNet/Other"]);

        var failure = await AssertRefusedAsync(entry, "session_start.choose_repository");

        Assert.Contains("JSdotNet/Backlog", failure.Message, StringComparison.Ordinal);
        Assert.Contains("JSdotNet/Other", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repository_the_entry_does_not_name_is_refused()
    {
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"]);

        await AssertRefusedAsync(entry, "session_start.repository_not_named", repository: "JSdotNet/Other");
    }

    [Fact]
    public async Task A_host_whose_queue_is_not_offered_refuses_as_not_available()
    {
        _requests.IsOffered = false;
        var entry = Prompt(repoIds: ["JSdotNet/Backlog"]);

        await AssertRefusedAsync(entry, "session_start.not_available");
    }

    [Fact]
    public async Task An_unknown_entry_is_refused_as_not_found()
    {
        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools().StartSessionAsync(Guid.NewGuid(), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("item.not_found", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_requests.Asked);
    }

    private async Task<McpException> AssertRefusedAsync(
        TaskItemDto entry,
        string code,
        string? repository = null,
        IReadOnlyList<RegisteredClone>? clones = null)
    {
        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(clones, entry).StartSessionAsync(entry.Id, repository, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains(code, failure.Message, StringComparison.Ordinal);
        Assert.Empty(_requests.Asked);
        return failure;
    }

    private static TaskItemDto Prompt(IReadOnlyList<string> repoIds, IReadOnlyList<string>? tags = null) =>
        Entries.Entry("Run it", repoIds: repoIds, tags: tags) with { Type = EntryType.Prompt };

    private EntrySessionTools Tools(params TaskItemDto[] entries) => Tools(null, entries);

    private EntrySessionTools Tools(IReadOnlyList<RegisteredClone>? clones, params TaskItemDto[] entries) =>
        new(
            new FakeTaskItems(entries),
            new FakeRepositoryDirectory([Backlog, Other, Old]),
            _requests,
            new FixedRoadmapTags("+herdr-mods", "+other-plan"),
            new FixedClones(clones ?? [new("JSdotNet/Backlog", BacklogClone), new("JSdotNet/Other", OtherClone), new("JSdotNet/Old", @"D:\Repos\Old")]));

    private sealed class FixedRoadmapTags(params string[] tags) : IRoadmapTagSource
    {
        public event Action? Changed { add { } remove { } }

        public Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(tags);
    }

    private sealed class FixedClones(IReadOnlyList<RegisteredClone> clones) : IRegisteredClones
    {
        public IReadOnlyList<RegisteredClone> List() => clones;
    }

    /// <summary>The Start session port, recording every request and answering a Requested one
    /// at the head of the queue.</summary>
    private sealed class RecordingEntrySessionRequests : IEntrySessionRequests
    {
        public bool IsOffered { get; set; } = true;

        public List<(Guid EntryId, string Repository, string CloneFolder)> Asked { get; } = [];

        public EntrySessionRequest? Answered { get; private set; }

        public DispatcherContactReading DispatcherContact => DispatcherContactReading.Unknown;

        public Task<EntrySessionRequest> RequestAsync(Guid entryId, string repository, string cloneFolder, CancellationToken cancellationToken = default)
        {
            Asked.Add((entryId, repository, cloneFolder));
            Answered = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, repository, DateTimeOffset.UnixEpoch, 0);
            return Task.FromResult(Answered);
        }

        public Task<bool> IsPausedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, EntrySessionRequest>> OpenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> CancelAsync(Guid requestId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
