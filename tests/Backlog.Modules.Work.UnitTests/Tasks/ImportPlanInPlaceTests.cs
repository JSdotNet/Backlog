using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// An import that updates a plan's unstarted steps in place
/// (<see cref="ImportPlan.UnstartedSteps.UpdateInPlace"/>), as an agent's does. The Import dialog's
/// replacement is <see cref="ImportPlanTests"/>'.
/// </summary>
public sealed class ImportPlanInPlaceTests
{
    private static readonly DateOnly Day = new(2026, 1, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-updates-a-matched-step-in-place</remarks>
    [Fact]
    public async Task A_ready_step_rewritten_by_an_agent()
    {
        // Given a plan imported once with a step at ready
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# Draft title\n`prompt` `!ready` `+myplan` `id:one`\n\nOriginal body.\n");

        // When an agent imports a version with a new title and body for that step
        var second = await Import(store, "# Revised title\n`prompt` `+myplan` `id:one`\n\nRevised body.\n");

        // Then the same task, under the same id, has the new title and body, still at ready
        var task = Assert.Single(store.Entries).Value;
        Assert.Equal(
            (id, "Revised title", "Revised body.", EntryStatus.Ready, (DateTimeOffset?)null),
            (task.Id, task.Title, task.ContentMd.Trim(), task.Status, task.DeletedAt));
        Assert.Equal((0, 0, 1, 0, 0), Counts(second));
        Assert.Equal([id], second.UpdatedEntries!.Select(entry => entry.Id));
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-updates-a-matched-step-in-place</remarks>
    [Fact]
    public async Task The_same_plan_sent_twice()
    {
        // Given a plan an agent imported, in a version that dropped a step another still names
        var store = new InMemoryTaskRepository();
        await Import(store, "# One\n`prompt` `+myplan` `id:one`\n\n# Dropped\n`prompt` `+myplan` `id:gone`\n");
        const string plan =
            "# One\n`prompt` `+myplan` `id:one`\n\n"
            + "# Two\n`prompt` `+myplan` `id:two` `after:one` `after:gone`\n";
        await Import(store, plan);
        var before = Snapshot(store);

        // When the agent imports the same document again
        var again = await Import(store, plan);

        // Then the plan has the same tasks under the same ids, and none is archived
        Assert.Equal(before, Snapshot(store));
        Assert.Equal((0, 0, 2, 0, 0), Counts(again));
        Assert.Null(again.ArchivedEntries);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-archives-the-steps-it-drops</remarks>
    [Fact]
    public async Task A_step_the_new_version_drops()
    {
        // Given a plan imported once with a ready step
        var store = new InMemoryTaskRepository();
        var first = await Import(store, "# One\n`prompt` `+myplan` `id:one`\n\n# Two\n`prompt` `!ready` `+myplan` `id:two`\n");
        var dropped = Assert.Single(first.Entries, entry => entry.Title == "Two").Id;

        // When an agent imports a version that no longer lists that step
        var second = await Import(store, "# One\n`prompt` `+myplan` `id:one`\n");

        // Then its task is archived, and nothing is deleted
        Assert.Equal(EntryStatus.Archived, store.Entries[dropped].Status);
        Assert.All(store.Entries.Values, entry => Assert.Null(entry.DeletedAt));
        Assert.Equal(1, second.Removed);
        var listed = Assert.Single(second.ArchivedEntries!);
        Assert.Equal((dropped, EntryStatus.Archived), (listed.Id, listed.Status));
    }

    [Fact]
    public async Task A_stored_step_without_an_id_counts_as_dropped()
    {
        var store = new InMemoryTaskRepository();
        var nameless = await ImportOne(store, "# Nameless\n`prompt` `+myplan`\n", ImportPlan.UnstartedSteps.Replace);

        await Import(store, "# Nameless\n`prompt` `+myplan` `id:one`\n");

        Assert.Equal(EntryStatus.Archived, store.Entries[nameless].Status);
    }

    [Theory]
    [InlineData("", EntryStatus.Draft)]
    [InlineData("`!ready` ", EntryStatus.Ready)]
    public async Task A_held_step_stays_held_until_the_plan_releases_it(string status, EntryStatus expected)
    {
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# One\n`prompt` `!draft` `+myplan` `id:one`\n");

        await Import(store, $"# One\n`prompt` {status}`+myplan` `id:one`\n");

        Assert.Equal(expected, store.Entries[id].Status);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-re-import-leaves-settled-tasks-alone</remarks>
    [Theory]
    [InlineData(EntryStatus.Done, false)]
    [InlineData(EntryStatus.Archived, false)]
    [InlineData(EntryStatus.Ready, true)]
    public async Task A_settled_step_is_left_alone_and_listed_as_skipped(EntryStatus status, bool ticked)
    {
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# Original\n`prompt` `+myplan` `id:one`\n");
        store.Entries[id].OverrideStatus(status, Day);
        if (ticked) store.Entries[id].SetCompletedOn(Day);

        var second = await Import(store, "# Revised\n`prompt` `!ready` `+myplan` `id:one`\n");

        Assert.Equal(("Original", status), (store.Entries[id].Title, store.Entries[id].Status));
        Assert.Equal((0, 0, 0, 1, 0), Counts(second));
        var skipped = Assert.Single(second.SkippedEntries!);
        Assert.Equal((id, status), (skipped.Id, skipped.Status));
    }

    [Fact]
    public async Task A_settled_step_the_plan_no_longer_lists_is_not_archived()
    {
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# One\n`prompt` `+myplan` `id:one`\n");
        store.Entries[id].OverrideStatus(EntryStatus.Done, Day);

        await Import(store, "# Two\n`prompt` `+myplan` `id:two`\n");

        Assert.Equal(EntryStatus.Done, store.Entries[id].Status);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-re-import-updates-a-task-under-way</remarks>
    [Fact]
    public async Task A_step_under_way_is_updated_and_stays_under_way()
    {
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# Original\n`prompt` `+myplan` `id:one`\n");
        store.Entries[id].OverrideStatus(EntryStatus.InProgress, Day);

        await Import(store, "# Revised\n`prompt` `+myplan` `id:one`\n");

        Assert.Equal(("Revised", EntryStatus.InProgress), (store.Entries[id].Title, store.Entries[id].Status));
    }

    [Theory]
    [InlineData(EntryStatus.Ready)]
    [InlineData(EntryStatus.InProgress)]
    public async Task What_a_person_set_by_hand_survives_a_version_that_does_not_write_it(EntryStatus status)
    {
        var store = new InMemoryTaskRepository();
        var id = await ImportOne(store, "# One\n`prompt` `+myplan` `id:one`\n");
        var held = store.Entries[id];
        held.OverrideStatus(status, Day);
        held.SetBlockedSince(Day);
        held.SetWaitingFor(new WaitingFor("ann"));
        held.SetDevbookReferences([".devbook/domain/work/domain.md"]);

        await Import(store, "# One, revised\n`prompt` `+myplan` `id:one`\n");

        var after = store.Entries[id];
        Assert.Equal("One, revised", after.Title);
        Assert.Equal(Day, after.BlockedSince);
        Assert.Equal(new WaitingFor("ann"), after.WaitingFor);
        Assert.Single(after.DevbookReferences);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-re-import-touches-only-the-plans-own-tasks</remarks>
    [Fact]
    public async Task Other_plans_and_hand_tagged_tasks_are_untouched()
    {
        var store = new InMemoryTaskRepository();
        var other = await ImportOne(store, "# Other\n`prompt` `+other` `id:one`\n");
        var tagged = new TaskItem("By hand", "", EntryType.Task, Priority.Medium, tags: ["+myplan"]);
        await store.SaveAsync(tagged, Ct);
        var before = Snapshot(store);

        await Import(store, "# Mine\n`prompt` `+myplan` `id:one`\n");

        Assert.Equal(before, Snapshot(store).Where(row => row.Id == other || row.Id == tagged.Id));
    }

    /// <summary>The sync files a GitHub issue labelled <c>+myplan</c> under the plan, though no plan wrote it.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-archives-the-steps-it-drops</remarks>
    [Fact]
    public async Task A_linked_task_carrying_the_plan_tag()
    {
        // Given a ready linked task whose source gave it the plan's tag
        var linked = Linked("From GitHub");
        var store = new InMemoryTaskRepository(linked);

        // When an agent imports a version of the plan
        var answer = await Import(store, "# One\n`prompt` `+myplan` `id:one`\n");

        // Then the linked task is unchanged
        Assert.Equal(EntryStatus.Ready, store.Entries[linked.Id].Status);
        Assert.Null(answer.ArchivedEntries);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-held-outside-an-import</remarks>
    [Theory]
    [InlineData(EntryStatus.Ready)]
    [InlineData(EntryStatus.Done)]
    public async Task A_step_already_filed_by_hand(EntryStatus status)
    {
        // Given a task filed by hand under a plan's tag, with an id
        var filed = Filed("Filed earlier", status);

        // When an agent imports a version of the plan that lists a step with that id
        // Then the import is refused, and names the task
        await RefusesWhole(PlanWithTwo, "import.step_not_imported", "Filed earlier", filed);
        await RefusesWhole(PlanWithTwo, "import.step_not_imported", filed.Id.ToString(), filed);
    }

    /// <summary>The dialog files by the tag every step shares, an agent's import by each step's own.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-held-outside-an-import</remarks>
    [Theory]
    [InlineData(SharedGeneralTag, SharedGeneralTag, "'ui'")]
    [InlineData(
        "# A\n`prompt` `+parent` `+child` `id:a`\n\n# B\n`prompt` `+parent` `+child` `id:b`\n",
        "# A\n`prompt` `+child` `id:a`\n\n# B\n`prompt` `+child` `id:b`\n",
        "'+parent'")]
    public async Task A_step_the_dialog_filed_under_a_shared_tag(string filed, string sent, string filedUnder)
    {
        // Given a plan the Import dialog filed under a tag its steps share
        var store = new InMemoryTaskRepository();
        var id = (await Import(store, filed, ImportPlan.UnstartedSteps.Replace)).Entries[0].Id;
        var writes = store.Writes;

        // When an agent imports it by the steps' own plan tag
        var result = await new ImportPlanHandler(store, new FakeRepositoryDirectory())
            .Handle(new ImportPlan.Command(sent, Unstarted: ImportPlan.UnstartedSteps.UpdateInPlace), Ct);

        // Then no task is written or archived, and the refusal names the task and the plan it is filed under
        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("import.step_under_another_plan", error.Code);
        Assert.Contains(id.ToString(), error.Message, StringComparison.Ordinal);
        Assert.Contains(filedUnder, error.Message, StringComparison.Ordinal);
        Assert.Equal(writes, store.Writes);
    }

    [Fact]
    public async Task A_copy_under_another_plan_beside_the_steps_own_does_not_refuse_the_document()
    {
        var store = new InMemoryTaskRepository();
        await Import(store, "# A\n`prompt` `+child` `id:a`\n");
        var other = (await Import(store, "# A\n`prompt` `+parent` `+child` `id:a`\n", ImportPlan.UnstartedSteps.Replace)).Entries[0].Id;

        var answer = await Import(store, "# A, revised\n`prompt` `+child` `id:a`\n");

        Assert.Equal((0, 0, 1, 0, 0), Counts(answer));
        Assert.Equal(("A", EntryStatus.Ready), (store.Entries[other].Title, store.Entries[other].Status));
    }

    [Fact]
    public Task A_linked_task_with_a_steps_id_refuses_the_document()
    {
        var linked = Linked("From GitHub");
        linked.SetImportItemId("two");

        return RefusesWhole(PlanWithTwo, "import.step_not_imported", "From GitHub", linked);
    }

    [Fact]
    public async Task An_archived_hand_filed_task_does_not_refuse_the_document()
    {
        var store = new InMemoryTaskRepository(Filed("Filed earlier", EntryStatus.Archived));

        var answer = await Import(store, PlanWithTwo);

        Assert.Equal(2, answer.Created);
    }

    [Fact]
    public async Task A_hand_filed_task_beside_the_imported_step_does_not_refuse_the_document()
    {
        var store = new InMemoryTaskRepository();
        await Import(store, PlanWithTwo);
        var filed = Filed("Filed later", EntryStatus.Ready);
        await store.SaveAsync(filed, Ct);

        var answer = await Import(store, PlanWithTwo);

        Assert.Equal((0, 0, 2, 0, 0), Counts(answer));
        Assert.Equal("Filed later", store.Entries[filed.Id].Title);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    [Fact]
    public async Task Steps_that_share_only_a_general_tag()
    {
        // Given a document whose steps share a general tag and carry no plan tag
        // When an agent imports it, then it is refused and names the step
        await RefusesWhole(
            "# One\n`prompt` `#ui` `id:one`\n\n# Two\n`prompt` `#ui` `id:two`\n",
            "import.missing_plan_tag",
            "One");
    }

    /// <summary>Taking the first tag they share would file the plan under another id once one step drops a tag.</summary>
    [Theory]
    [InlineData("# One\n`prompt` `+parent` `+child` `id:one`\n\n# Two\n`prompt` `+parent` `+child` `id:two`\n", "One")]
    [InlineData("# One\n`prompt` `+child` `id:one`\n\n# Two\n`prompt` `+parent` `+child` `id:two`\n", "Two")]
    public Task A_step_with_two_plan_tags_refuses_the_document(string plan, string named) =>
        RefusesWhole(plan, "import.missing_plan_tag", named);

    [Fact]
    public async Task Steps_of_several_plans_that_share_a_general_tag_keep_their_own_plan()
    {
        var store = new InMemoryTaskRepository();

        await Import(store, "# A\n`prompt` `#ui` `+plan-a` `id:a`\n\n# B\n`prompt` `#ui` `+plan-b` `id:b`\n");

        Assert.Equal(["+plan-a", "+plan-b"], store.Entries.Values.OrderBy(entry => entry.Title).Select(entry => entry.ImportPlanId));
    }

    [Fact]
    public async Task A_document_of_several_plans_archives_only_under_the_plans_it_names()
    {
        var store = new InMemoryTaskRepository();
        var a = await ImportOne(store, "# A\n`prompt` `+plan-a` `id:old`\n");
        var b = await ImportOne(store, "# B\n`prompt` `+plan-b` `id:old`\n");
        var c = await ImportOne(store, "# C\n`prompt` `+plan-c` `id:old`\n");

        await Import(store, "# A2\n`prompt` `+plan-a` `id:a2`\n\n# B2\n`prompt` `+plan-b` `id:b2`\n");

        Assert.Equal(
            (EntryStatus.Archived, EntryStatus.Archived, EntryStatus.Ready),
            (store.Entries[a].Status, store.Entries[b].Status, store.Entries[c].Status));
    }

    /// <summary>Two stored copies of one step, as two devices importing apart can leave. Sent twice,
    /// because the copy the first call archives must not then pass for the step itself.</summary>
    [Fact]
    public async Task Two_unstarted_copies_of_a_step_become_one_that_stays_held()
    {
        var store = new InMemoryTaskRepository();
        await TwoCopies(store);
        const string plan = "# One, revised\n`prompt` `+myplan` `id:one`\n";

        await Import(store, plan);
        var again = await Import(store, plan);

        Assert.Equal(0, again.Removed);
        var live = Assert.Single(store.Entries.Values, entry => entry.Status is not EntryStatus.Archived);
        Assert.Equal(("One, revised", EntryStatus.Draft), (live.Title, live.Status));
        Assert.Equal(2, store.Entries.Count);
    }

    [Theory]
    [InlineData(EntryStatus.InProgress)]
    [InlineData(EntryStatus.Done)]
    public async Task A_started_or_finished_copy_wins_over_an_unstarted_one(EntryStatus status)
    {
        var store = new InMemoryTaskRepository();
        var (first, second) = await TwoCopies(store);
        store.Entries[second].OverrideStatus(status, Day);

        await Import(store, "# One\n`prompt` `+myplan` `id:one`\n");

        Assert.Equal((EntryStatus.Archived, status), (store.Entries[first].Status, store.Entries[second].Status));
    }

    [Fact]
    public async Task An_after_naming_a_step_this_version_drops_does_not_resolve_to_it()
    {
        var store = new InMemoryTaskRepository();
        await Import(store, "# One\n`prompt` `+myplan` `id:one`\n\n# Gone\n`prompt` `+myplan` `id:gone`\n");

        var second = await Import(store, "# One\n`prompt` `+myplan` `id:one` `after:gone`\n");

        Assert.Equal(["gone"], Assert.Single(second.Entries).DependsOn);
    }

    [Fact]
    public async Task A_document_of_plan_entries_alone_writes_and_archives_no_task()
    {
        var store = new InMemoryTaskRepository();
        await ImportOne(store, "# One\n`prompt` `+myplan` `id:one`\n");
        var writes = store.Writes;

        await Import(store, "# My plan\n`plan` `+myplan`\n");

        Assert.Equal(writes, store.Writes);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-agents-import-refuses-a-step-it-could-not-match-again</remarks>
    [Fact]
    public async Task A_step_with_no_id()
    {
        // Given a plan document with one step that has no id
        // When an agent imports it, then the refusal names that step and no task is written or archived
        await RefusesWhole(
            "# One\n`prompt` `+myplan` `id:one` `repo:newcomer`\n\n# Nameless\n`prompt` `+myplan`\n",
            "import.missing_item_id",
            "Nameless");
    }

    [Theory]
    [InlineData("# Homeless\n`prompt` `id:one` `repo:newcomer`\n", "import.missing_plan_tag", "Homeless")]
    [InlineData("# Homeless\n`prompt` `+plan-a` `+plan-b` `id:x`\n\n# Two\n`prompt` `+plan-c` `id:y`\n", "import.missing_plan_tag", "Homeless")]
    [InlineData("Here is the plan.\n\n# One\n`prompt` `+myplan` `id:one`\n", "import.missing_item_id", "Here is the plan.")]
    public Task An_entry_no_later_version_could_match_refuses_the_document(string plan, string code, string named) =>
        RefusesWhole(plan, code, named);

    private const string SharedGeneralTag = "# A\n`prompt` `#ui` `+plan-a` `id:a`\n\n# B\n`prompt` `#ui` `+plan-b` `id:b`\n";

    private const string PlanWithTwo = "# One\n`prompt` `+myplan` `id:one` `repo:newcomer`\n\n# Two\n`prompt` `+myplan` `id:two`\n";

    private static TaskItem Filed(string title, EntryStatus status)
    {
        var filed = new TaskItem(title, "", EntryType.Task, Priority.Medium, tags: ["+myplan"]);
        filed.SetImportItemId("two");
        filed.OverrideStatus(status, Day);
        return filed;
    }

    private static TaskItem Linked(string title)
    {
        var linked = new TaskItem(title, "", EntryType.Task, Priority.Medium, tags: ["+myplan"]);
        linked.SetImportPlanId("+myplan");
        linked.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "42", "https://github.com/JSdotNet/Backlog/issues/42", "#42", null, "open", DateTimeOffset.UnixEpoch));
        linked.OverrideStatus(EntryStatus.Ready, Day);
        return linked;
    }

    private static async Task RefusesWhole(string plan, string code, string named, params TaskItem[] held)
    {
        var store = new InMemoryTaskRepository(held);
        await ImportOne(store, "# Stored\n`prompt` `+myplan` `id:stored`\n");
        var writes = store.Writes;
        var directory = new FakeRepositoryDirectory();
        var intake = new StubRoadmapPlanIntake();

        var result = await new ImportPlanHandler(store, directory, intake)
            .Handle(new ImportPlan.Command(plan, Unstarted: ImportPlan.UnstartedSteps.UpdateInPlace), Ct);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(code, error.Code);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
        Assert.Equal(writes, store.Writes);
        Assert.Empty(directory.Registered);
        Assert.Equal(0, intake.Calls);
    }

    private static async Task<(Guid Ready, Guid Draft)> TwoCopies(InMemoryTaskRepository store)
    {
        var ready = await ImportOne(store, "# One\n`prompt` `!ready` `+myplan` `id:one`\n");
        var draft = await ImportOne(store, "# One\n`prompt` `!draft` `+other` `id:one`\n");
        store.Entries[draft].SetImportPlanId("+myplan");
        return (ready, draft);
    }

    private static async Task<Guid> ImportOne(
        InMemoryTaskRepository store,
        string plan,
        ImportPlan.UnstartedSteps unstarted = ImportPlan.UnstartedSteps.UpdateInPlace) =>
        Assert.Single((await Import(store, plan, unstarted)).Entries).Id;

    private static async Task<ImportPlan.Response> Import(
        InMemoryTaskRepository store,
        string plan,
        ImportPlan.UnstartedSteps unstarted = ImportPlan.UnstartedSteps.UpdateInPlace)
    {
        var result = await new ImportPlanHandler(store, new FakeRepositoryDirectory())
            .Handle(new ImportPlan.Command(plan, Unstarted: unstarted), Ct);

        return Assert.IsType<Ok<ImportPlan.Response>>(result.Value).Value;
    }

    private static (int Created, int Replaced, int Updated, int Skipped, int Removed) Counts(ImportPlan.Response response) =>
        (response.Created, response.Replaced, response.Updated, response.Skipped, response.Removed);

    private static List<(Guid Id, string Title, EntryStatus Status, bool Deleted, string DependsOn)> Snapshot(InMemoryTaskRepository store) =>
        [.. store.Entries.Values
            .Select(entry => (entry.Id, entry.Title, entry.Status, entry.DeletedAt is not null, string.Join(',', entry.DependsOn)))
            .OrderBy(row => row.Id)];
}
