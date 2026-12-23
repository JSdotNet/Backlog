using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Brain.UnitTests;

/// <summary>
/// Picking work up from a Brain note
/// (<c>.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</c>) against
/// real note files and the real link writer: Create task files a draft task in the
/// Brain scope or the note's repositories, pointing back at the note, and lists it in
/// the note's <c>tasks</c>. A note whose <c>meta</c> block does not parse keeps the
/// work and says the link was not written.
/// </summary>
[Collection(BrainRootCollection.Name)]
public sealed class BrainPickupTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-pickup-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Note(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Read(string relativePath) => File.ReadAllText(_temp.Combine(relativePath.Split('/')));

    private BrainPickup Pickup(PickupRecordingTaskItems? tasks, string? brainFolder = "<default>")
    {
        var source = new BrainFolderSource(() => brainFolder == "<default>" ? _temp.Path : brainFolder);
        return new BrainPickup(tasks, tasks, tasks, tasks, source, new BrainNoteLinkWriter(source), new KnownRepositories());
    }

    private const string Plain = """
        # Fix the gutter

        ```meta
        type: note
        tasks: []
        ```

        Ask about the ladder.

        - [ ] Buy a ladder
        """;

    [Fact]
    public async Task Create_task_files_a_draft_in_the_brain_scope_pointing_at_the_note_and_lists_it()
    {
        Note("areas/home.md", Plain);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTaskAsync("areas/home.md", cancellationToken: Ct);

        Assert.Equal(BrainPickupOutcome.Linked, result.Outcome);
        var save = Assert.Single(tasks.Saves);
        Assert.Equal("# Fix the gutter\n`task` `!draft`\n", save.RawText);
        var id = Assert.Single(result.TaskIds);
        Assert.Equal(["#brain:areas/home.md"], tasks.References[id]);
        Assert.Contains($"tasks: [{id:D}]", Read("areas/home.md"));
        Assert.Contains("Ask about the ladder.", Read("areas/home.md"));
    }

    /// <summary>The clarify queue's Create n tasks: a draft per ticked line, in the
    /// note's life, every id listed in the note's tasks.</summary>
    [Fact]
    public async Task Create_tasks_makes_one_draft_per_line_tagged_with_the_life_and_lists_them_all()
    {
        Note("_inbox/meeting.md", Plain);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTasksAsync("_inbox/meeting.md", ["- [ ] Buy a ladder", "Call the roofer!"], "Work", Ct);

        Assert.Equal(BrainPickupOutcome.Linked, result.Outcome);
        Assert.Equal(
            ["# Buy a ladder\n`task` `!draft` `#work`\n", "# Call the roofer!\n`task` `!draft` `#work`\n"],
            tasks.Saves.Select(save => save.RawText));
        Assert.Equal(2, result.TaskIds.Count);
        var note = Read("_inbox/meeting.md");
        Assert.All(result.TaskIds, id => Assert.Contains(id.ToString("D"), note, StringComparison.Ordinal));
        Assert.Equal("2 tasks created, and the note lists them.", result.Message);
    }

    [Fact]
    public async Task Create_tasks_with_no_line_makes_nothing()
    {
        Note("_inbox/meeting.md", Plain);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTasksAsync("_inbox/meeting.md", [], null, Ct);

        Assert.Equal(BrainPickupOutcome.Failed, result.Outcome);
        Assert.Empty(tasks.Saves);
    }

    [Fact]
    public async Task Create_task_from_a_selected_line_takes_the_line_as_its_title()
    {
        Note("areas/home.md", Plain);
        var tasks = new PickupRecordingTaskItems();

        await Pickup(tasks).CreateTaskAsync("areas/home.md", "  - [ ] Buy a   ladder\nand more", Ct);

        Assert.StartsWith("# Buy a ladder\n", Assert.Single(tasks.Saves).RawText);
    }

    [Fact]
    public async Task Create_task_on_a_note_naming_repositories_files_one_task_in_each()
    {
        Note("projects/sync.md", """
            # Sync rewrite

            ```meta
            repos: [JSdotNet/Backlog, JSdotNet/Sync]
            ```
            """);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTaskAsync("projects/sync.md", cancellationToken: Ct);

        Assert.Equal(BrainPickupOutcome.Linked, result.Outcome);
        Assert.Collection(tasks.Saves,
            save => Assert.Contains("`repo:JSdotNet/Backlog`", save.RawText),
            save => Assert.Contains("`repo:JSdotNet/Sync`", save.RawText));
        var note = Read("projects/sync.md");
        Assert.Contains($"tasks: [{result.TaskIds[0]:D}, {result.TaskIds[1]:D}]", note);
    }

    [Fact]
    public async Task A_note_whose_meta_block_does_not_parse_keeps_the_task_and_says_the_link_was_not_written()
    {
        const string broken = "# Broken\n\n```meta\ntasks: [a\n```\n";
        Note("areas/broken.md", broken);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTaskAsync("areas/broken.md", cancellationToken: Ct);

        Assert.Equal(BrainPickupOutcome.NotLinked, result.Outcome);
        Assert.Single(tasks.Saves);
        Assert.Single(result.TaskIds);
        Assert.Contains("The link was not written into the note", result.Message);
        Assert.Equal(broken, Read("areas/broken.md"));
    }

    [Fact]
    public async Task Without_a_brain_or_a_backlog_create_task_is_unavailable_with_a_reason()
    {
        var noBrain = Pickup(new PickupRecordingTaskItems(), brainFolder: null);
        Assert.Equal(BrainPickup.NoBrain, noBrain.CreateTaskUnavailableReason);

        var noBacklog = Pickup(tasks: null);
        Assert.Equal(BrainPickup.NoBacklog, noBacklog.CreateTaskUnavailableReason);

        var refused = await noBrain.CreateTaskAsync("areas/home.md", cancellationToken: Ct);
        Assert.Equal(BrainPickupOutcome.Failed, refused.Outcome);
    }

    [Fact]
    public async Task A_note_naming_a_repository_the_workspace_does_not_have_makes_nothing()
    {
        Note("projects/typo.md", "# Typo\n\n```meta\nrepos: [JSdotNet/Backlgo]\n```\n");
        var tasks = new PickupRecordingTaskItems();

        var task = await Pickup(tasks).CreateTaskAsync("projects/typo.md", cancellationToken: Ct);

        Assert.Equal(BrainPickupOutcome.Failed, task.Outcome);
        Assert.Contains("JSdotNet/Backlgo", task.Message);
        Assert.Empty(tasks.Saves);
    }

    [Theory]
    [InlineData("../outside.md")]
    [InlineData("projects/../areas/home.md")]
    [InlineData("areas/./home.md")]
    public async Task A_path_that_is_not_one_plain_note_path_is_not_a_note(string path)
    {
        Note("areas/home.md", Plain);
        var tasks = new PickupRecordingTaskItems();

        var result = await Pickup(tasks).CreateTaskAsync(path, cancellationToken: Ct);

        Assert.Equal(BrainPickupOutcome.Failed, result.Outcome);
        Assert.Equal(BrainNoteLinkWriter.NotANote, result.Message);
        Assert.Empty(tasks.Saves);
    }

    [Theory]
    [InlineData("- [ ] Buy a ladder", "Buy a ladder")]
    [InlineData("* [x] Done thing", "Done thing")]
    [InlineData("## Heading line", "Heading line")]
    [InlineData("3. Third   step", "Third step")]
    [InlineData("\n\n  > quoted\nnext", "quoted")]
    [InlineData("   ", null)]
    public void A_selected_line_is_read_as_a_title(string selection, string? expected) =>
        Assert.Equal(expected, BrainPickupText.TitleFromLine(selection));

    /// <summary>The two repositories this workspace has, matched as the registry
    /// matches an id: without regard to case.</summary>
    private sealed class KnownRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories { get; } =
            [new("backlog", "JSdotNet", "Backlog"), new("sync", "JSdotNet", "Sync")];

        public TasksRepositoryRef? Resolve(string name) =>
            Repositories.FirstOrDefault(repo => string.Equals(repo.Id, name, StringComparison.OrdinalIgnoreCase) || repo.Alias == name);

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException("A pickup never registers a repository.");
    }

    /// <summary>Create n tasks, then File it: each task's <c>#brain:</c> reference
    /// to the inbox path the note left becomes one to the filed copy, its heading
    /// kept; a reference to another note, and an id that names no task, stay as
    /// they are.</summary>
    [Fact]
    public async Task Repoint_moves_the_tasks_reference_from_the_inbox_path_to_the_filed_copy()
    {
        Note("_inbox/meeting.md", Plain);
        var tasks = new PickupRecordingTaskItems();
        var pickup = Pickup(tasks);
        var made = await pickup.CreateTasksAsync("_inbox/meeting.md", ["Buy a ladder", "Call the roofer"], life: null, Ct);
        var (first, second) = (made.TaskIds[0], made.TaskIds[1]);
        await tasks.SetDevbookReferencesAsync(second, ["#brain:_inbox/meeting.md#raw-notes", "#brain:areas/other.md", ".devbook/domain/brain/features.md"], Ct);

        var repointed = await pickup.RepointTasksAsync(
            [first.ToString("D").ToUpperInvariant(), second.ToString("D"), Guid.NewGuid().ToString("D"), "not an id"],
            "_inbox/meeting.md",
            "areas/home/meeting.md",
            Ct);

        Assert.Equal(2, repointed);
        Assert.Equal(["#brain:areas/home/meeting.md"], tasks.References[first]);
        Assert.Equal(["#brain:areas/home/meeting.md#raw-notes", "#brain:areas/other.md", ".devbook/domain/brain/features.md"], tasks.References[second]);
    }

    [Fact]
    public async Task Repoint_without_a_backlog_repoints_nothing()
    {
        Assert.Equal(0, await Pickup(tasks: null).RepointTasksAsync([Guid.NewGuid().ToString("D")], "_inbox/a.md", "areas/a.md", Ct));
    }

    // Differs from RecordingTaskItems: records devbook references.
    private sealed class PickupRecordingTaskItems : TaskHandlersDouble
    {
        public List<(Guid Id, string RawText)> Saves { get; } = [];

        public Dictionary<Guid, IReadOnlyList<string>> References { get; } = [];

        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskView>>(
                [.. Saves.Select(save => Entry(save.Id, "x") with { DevbookReferences = References.GetValueOrDefault(save.Id) ?? [] })]);

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default)
        {
            var created = Guid.NewGuid();
            Saves.Add((created, rawText));
            return Task.FromResult(Result.Success(new SaveTaskFromText.Response(Entry(created, EntryTextParser.Parse(rawText).Title))));
        }

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("A pickup imports no plan.");

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default)
        {
            References[id] = references;
            return Task.FromResult(Result.Success(Entry(id, "x")));
        }

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(0));

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(0));

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(0));

        private static TaskView Entry(Guid id, string title) =>
            new(id, title, string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Draft, null, [], 0, 0, 0, []);
    }
}
