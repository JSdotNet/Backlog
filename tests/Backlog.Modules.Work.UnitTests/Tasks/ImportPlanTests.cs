using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// Per ADR 0096, Import is a use case over the ordinary entry-text grammar: a
/// plan is a block of text naming more than one entry, split and parsed exactly
/// as a hand-typed multi-entry paste would be, with two-pass dependency
/// resolution on top and — per that ADR's re-import rule — the plan's
/// not-yet-started entries cleared before the version being brought in is
/// written, work already under way matched by
/// <c>(import_plan_id, import_item_id)</c> and kept.
/// These tests drive <see cref="ImportPlanHandler"/> directly against an
/// in-memory repository, the same style <c>RecurringTaskTests</c> uses.
/// </summary>
public sealed class ImportPlanTests
{
    [Fact]
    public async Task A_multi_entry_document_creates_one_entry_per_prompt()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `#myplan`\n\nDo the first thing.\n\n"
            + "# Second prompt\n`prompt` `#myplan`\n\nDo the second thing.\n";

        var result = await Import(store, plan);

        Assert.Equal(2, result.Created);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(2, store.Entries.Count);
        Assert.Equal(["First prompt", "Second prompt"], result.Entries.Select(e => e.Title));
    }

    /// <summary>
    /// The plan tag is the one written with its sigil. A batch whose entries
    /// all share a general tag as well is still the sigilled plan, not the
    /// general tag's — the picker offers <c>+slug</c>, and a plan filed under
    /// the wrong tag is one its own regeneration cannot find to clear.
    /// </summary>
    [Fact]
    public async Task The_shared_plan_tag_is_the_sigilled_one_whatever_else_is_shared()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `#deploy` `+release-q4`\n\nDo the first thing.\n\n"
            + "# Second prompt\n`prompt` `#deploy` `+release-q4`\n\nDo the second thing.\n";

        var result = await Import(store, plan);

        Assert.All(result.Entries, entry => Assert.Equal("+release-q4", entry.ImportPlanId));
    }

    /// <summary>
    /// Neither prompt has a real id when the document is parsed — see ADR 0096's
    /// two-pass rule. The first prompt names the second as a dependency before
    /// the second has been created, so the dependency can only resolve once both
    /// entries exist.
    /// </summary>
    [Fact]
    public async Task A_dependency_on_a_sibling_not_yet_created_resolves_to_its_real_id()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `#myplan` `id:first` `after:second`\n\n"
            + "# Second prompt\n`prompt` `#myplan` `id:second`\n";

        var result = await Import(store, plan);

        var first = result.Entries.Single(e => e.Title == "First prompt");
        var second = result.Entries.Single(e => e.Title == "Second prompt");

        // The literal local id `second` must not survive into the stored
        // dependency — it has to have become the sibling's real backlog_item_id.
        Assert.Equal([second.Id.ToString()], first.DependsOn!);
    }

    /// <summary>A dependency naming a value nothing in the batch or the store
    /// claims as its <c>id:</c> is left exactly as written — the general
    /// `after:` rule outside Import, unchanged.</summary>
    [Fact]
    public async Task A_dependency_naming_no_local_id_is_left_as_a_real_id()
    {
        var store = new InMemoryTaskRepository();

        var result = await Import(store, "# Only prompt\n`prompt` `after:some-existing-real-id`\n");

        Assert.Equal(["some-existing-real-id"], Assert.Single(result.Entries).DependsOn!);
    }

    /// <summary>A plan brought in over two sittings is still one plan. The second
    /// document names a step only the first one wrote an <c>id:</c> for, and that
    /// step is in the store under the same plan — so the wait resolves to it
    /// rather than being written through as a slug nothing can find.</summary>
    [Fact]
    public async Task A_dependency_on_a_step_an_earlier_import_created_resolves_to_its_real_id()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Task sync endpoints\n`prompt` `#myplan` `id:sync-tasks`\n");
        var syncTasksId = Assert.Single(first.Entries).Id;

        // Finished, so the re-import below leaves it standing rather than clearing
        // it as not-yet-started — which is also the realistic shape: the second
        // half of a plan is written once the first half has been done.
        store.Entries[syncTasksId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));

        var second = await Import(store, "# First deployment\n`prompt` `#myplan` `id:first-deploy` `after:sync-tasks`\n");

        var firstDeploy = Assert.Single(second.Entries);
        Assert.Equal([syncTasksId.ToString()], firstDeploy.DependsOn!);
    }

    /// <summary>The case that was actually on screen: a batch whose entries did
    /// not all share a tag has no plan id, but the entry naming the step still
    /// wears the plan's tag itself. That tag is what the earlier import stored as
    /// its plan id, so it is enough to say which plan's <c>sync-tasks</c> is meant.</summary>
    [Fact]
    public async Task A_dependency_in_a_batch_with_no_shared_tag_resolves_through_the_entrys_own_tag()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Task sync endpoints\n`prompt` `#local-sync-storage` `id:sync-tasks`\n");
        var syncTasksId = Assert.Single(first.Entries).Id;
        store.Entries[syncTasksId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));

        const string batch =
            "# First deployment\n`prompt` `#local-sync-storage` `id:first-deploy` `after:sync-tasks`\n\n"
            + "# A stray fragment\n`prompt`\n";

        var second = await Import(store, batch);

        var firstDeploy = Assert.Single(second.Entries, e => e.Title == "First deployment");
        Assert.Null(firstDeploy.ImportPlanId);
        Assert.Equal([syncTasksId.ToString()], firstDeploy.DependsOn!);
    }

    /// <summary>Two plans both own a <c>review-plan</c> step and the asking entry
    /// belongs to neither. Picking one would chain the entry to another plan's
    /// work, so the value is left as written — the honest failure.</summary>
    [Fact]
    public async Task A_dependency_naming_a_slug_two_plans_both_own_is_left_as_written()
    {
        var store = new InMemoryTaskRepository();

        await Import(store, "# Review plan A\n`prompt` `#plan-a` `id:review-plan` `!in-progress`\n");
        await Import(store, "# Review plan B\n`prompt` `#plan-b` `id:review-plan` `!in-progress`\n");

        var result = await Import(store, "# Something else\n`prompt` `#plan-c` `after:review-plan`\n");

        Assert.Equal(["review-plan"], Assert.Single(result.Entries).DependsOn!);
    }

    /// <summary>A slug only one entry in the whole store goes by is that entry,
    /// whichever plan it sits under: there is nothing to confuse it with.</summary>
    [Fact]
    public async Task A_dependency_naming_a_slug_only_one_entry_carries_resolves_across_plans()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Provision the box\n`prompt` `#infra` `id:provision` `!in-progress`\n");
        var provisionId = Assert.Single(first.Entries).Id;

        var result = await Import(store, "# Deploy on it\n`prompt` `#app` `after:provision`\n");

        Assert.Equal([provisionId.ToString()], Assert.Single(result.Entries).DependsOn!);
    }

    /// <summary>A same-document <c>id:</c> still wins over a stored one: the
    /// document is the version of the plan being brought in, and the entry it
    /// names is the one this run writes.</summary>
    [Fact]
    public async Task A_same_document_id_wins_over_a_stored_one()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Old step\n`prompt` `#other` `id:step` `!in-progress`\n");
        var oldId = Assert.Single(first.Entries).Id;

        const string plan =
            "# New step\n`prompt` `#myplan` `id:step`\n\n"
            + "# Next\n`prompt` `#myplan` `id:next` `after:step`\n";

        var result = await Import(store, plan);

        var newStep = Assert.Single(result.Entries, e => e.Title == "New step");
        var next = Assert.Single(result.Entries, e => e.Title == "Next");
        Assert.Equal([newStep.Id.ToString()], next.DependsOn!);
        Assert.NotEqual(oldId, newStep.Id);
    }

    /// <summary>
    /// A plan states what each of its entries is, not only that it is a prompt.
    /// The type token is read off each entry's own metadata line, so one plan can
    /// mix a prompt to run, ordinary work to do and a captured idea without Import
    /// flattening them into one kind.
    /// </summary>
    [Fact]
    public async Task Each_entrys_type_comes_from_its_own_metadata_line()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# A prompt to run\n`prompt` `#myplan`\n\n"
            + "# Work to do by hand\n`task` `#myplan`\n\n"
            + "# Something to consider\n`idea` `#myplan`\n\n"
            + "# Check it by hand\n`test` `#myplan`\n";

        var result = await Import(store, plan);

        Assert.Equal(EntryType.Prompt, TypeOf(store, result, "A prompt to run"));
        Assert.Equal(EntryType.Task, TypeOf(store, result, "Work to do by hand"));
        Assert.Equal(EntryType.Idea, TypeOf(store, result, "Something to consider"));
        Assert.Equal(EntryType.Test, TypeOf(store, result, "Check it by hand"));
    }

    /// <summary>
    /// A plan written before <c>follow-up</c> stopped being a type still imports.
    /// <para>
    /// Import reuses the entry text grammar rather than parsing a language of its
    /// own (ADR 0096), so it inherits the retired token along with everything else:
    /// the word names no type any more, and the entry falls to the default the way
    /// it would for any word the grammar does not know. A plan is the most likely
    /// place for that text to survive — it is written once, pasted later, and
    /// nobody re-reads it in between, so importing one must not fail or produce an
    /// entry nobody asked for.
    /// </para>
    /// <para>
    /// That the token is also dropped from the metadata line rather than left
    /// beside the one that replaced it is the grammar's job and is asserted where
    /// the grammar is, in <c>EntryTextParserTests</c>. There is nothing to assert
    /// here: <c>TaskItem</c> holds no raw text, so this level can only see the type
    /// the word resolved to.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_plan_carrying_the_retired_follow_up_token_imports_as_a_task()
    {
        var store = new InMemoryTaskRepository();

        var result = await Import(store, "# Something to come back to\n`follow-up` `#myplan`\n");

        Assert.Equal(EntryType.Task, TypeOf(store, result, "Something to come back to"));
    }

    /// <summary>
    /// The readiness a plan declares is the readiness the entry is created at.
    /// Every status the grammar knows is reachable from the plan text, including
    /// the two settled ones — per <c>TaskEntryFields.CreateFrom</c> a status on
    /// the metadata line is applied as the direct value rather than stepped
    /// through the lifecycle, so writing it on a fresh entry means what it says.
    /// </summary>
    [Fact]
    public async Task Each_entrys_status_comes_from_its_own_metadata_line()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# Still being shaped\n`prompt` `!draft` `#myplan`\n\n"
            + "# Ready to pick up\n`prompt` `!ready` `#myplan`\n\n"
            + "# Already under way\n`prompt` `!in-progress` `#myplan`\n\n"
            + "# Already finished\n`prompt` `!done` `#myplan`\n\n"
            + "# Already filed away\n`prompt` `!archived` `#myplan`\n";

        var result = await Import(store, plan);

        Assert.Equal(EntryStatus.Draft, StatusOf(store, result, "Still being shaped"));
        Assert.Equal(EntryStatus.Ready, StatusOf(store, result, "Ready to pick up"));
        Assert.Equal(EntryStatus.InProgress, StatusOf(store, result, "Already under way"));
        Assert.Equal(EntryStatus.Done, StatusOf(store, result, "Already finished"));
        Assert.Equal(EntryStatus.Archived, StatusOf(store, result, "Already filed away"));
    }

    /// <summary>Requirement "An entry stating no status arrives ready",
    /// .devbook/domain/work/requirements.task.md. Status is the one field Import
    /// defaults differently: a plan is a sequence of work to pick up, so an entry
    /// that says nothing about its readiness arrives <see cref="EntryStatus.Ready"/>
    /// rather than at the Draft a hand-typed entry starts at.</summary>
    [Fact]
    public async Task An_entry_with_no_status()
    {
        // Given an entry with no status word, not drafted from an inbox item
        var store = new InMemoryTaskRepository();
        const string plan = "# Says nothing about itself\n`prompt` `#myplan`\n\nJust a body.\n";

        // When the plan is imported
        var result = await Import(store, plan);

        // Then its task is at ready
        Assert.Equal(EntryStatus.Ready, store.Entries[Assert.Single(result.Entries).Id].Status);
    }

    /// <summary>Requirement "An entry stating no type arrives as a task",
    /// .devbook/domain/work/requirements.task.md. Import reads the type off the
    /// entry rather than deciding for the plan, so an entry that states none is
    /// born at the type a hand-typed entry gets.</summary>
    [Fact]
    public async Task An_entry_with_no_type()
    {
        // Given an entry with no type word, beside one that states prompt
        var store = new InMemoryTaskRepository();
        const string plan =
            "# Says nothing about itself\n`#myplan`\n\nJust a body.\n\n"
            + "# A prompt to run\n`prompt` `#myplan`\n";

        // When the plan is imported
        var result = await Import(store, plan);

        // Then its task has the type task
        Assert.Equal(EntryType.Task, TypeOf(store, result, "Says nothing about itself"));
    }

    /// <summary>Requirement "A stated status is set directly",
    /// .devbook/domain/work/requirements.task.md. A settled status on a fresh
    /// entry is applied as the value it names — no lifecycle step from Ready to
    /// Done, so nothing stamps a completion the plan did not write.</summary>
    [Fact]
    public async Task A_step_finished_before_import()
    {
        // Given an entry stating done
        var store = new InMemoryTaskRepository();
        const string plan = "# Already finished\n`prompt` `!done` `#myplan`\n";

        // When the plan is imported
        var result = await Import(store, plan);

        // Then its task is born done
        Assert.Equal(1, result.Created);
        Assert.Equal(EntryStatus.Done, StatusOf(store, result, "Already finished"));
    }

    /// <summary>Requirement "The plan's order becomes dependencies",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task One_entry_after_another()
    {
        // Given entry 2 declared after entry 1
        var store = new InMemoryTaskRepository();
        const string plan =
            "# Entry 1\n`prompt` `#myplan` `id:entry-1`\n\n"
            + "# Entry 2\n`prompt` `#myplan` `id:entry-2` `after:entry-1`\n";

        // When the plan is imported
        var result = await Import(store, plan);

        // Then entry 2's task waits on entry 1's task, by its real id
        var first = Assert.Single(result.Entries, e => e.Title == "Entry 1");
        var second = store.Entries[Assert.Single(result.Entries, e => e.Title == "Entry 2").Id];
        Assert.Equal([first.Id.ToString()], second.DependsOn);
    }

    /// <summary>Requirement "A plan's side steps land as sub-items ahead of their
    /// entry", .devbook/domain/work/requirements.task.md. The plan writes its setup
    /// step as a sub-item heading ahead of the work it gates.</summary>
    [Fact]
    public async Task A_plugin_to_install_first()
    {
        // Given an entry with a setup step to install a plugin, ahead of its own work
        var store = new InMemoryTaskRepository();
        const string plan =
            "# Wire the review hook\n`prompt` `#myplan`\n\n"
            + "## Install the backlog-tools plugin\nRun the plugin install first.\n\n"
            + "## Write the hook\n";

        // When the plan is imported
        var result = await Import(store, plan);

        // Then its task's first sub-item is that setup step
        var task = store.Entries[Assert.Single(result.Entries).Id];
        Assert.Equal("Install the backlog-tools plugin", task.SubItems[0].Title);
    }

    /// <summary>The Ready default fills a gap, it never overrides: a plan that
    /// says <c>!draft</c> about an entry still being shaped gets exactly that.
    /// </summary>
    [Fact]
    public async Task An_entry_stating_draft_still_arrives_at_draft()
    {
        var store = new InMemoryTaskRepository();

        var result = await Import(store, "# Still being shaped\n`prompt` `!draft` `#myplan`\n");

        Assert.Equal(EntryStatus.Draft, StatusOf(store, result, "Still being shaped"));
    }

    /// <summary>The shape the bug was reported in: a generated plan that wrote
    /// <c>!ready</c> on its opening entry and nothing on the rest. Every entry
    /// is its own — the default is not the first entry's status carried down,
    /// it is Import's own answer for an entry that says nothing.</summary>
    [Fact]
    public async Task Entries_after_the_first_arrive_ready_when_only_the_first_says_so()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# Revise the decision\n`prompt` `!ready` `#myplan` `id:first`\n\n"
            + "# Bring the chapters in line\n`prompt` `#myplan` `id:second` `after:first`\n\n"
            + "# Fold the plan in\n`prompt` `#myplan` `id:third` `after:first`\n";

        var result = await Import(store, plan);

        Assert.Equal(3, result.Created);
        Assert.All(
            result.Entries,
            entry => Assert.Equal(EntryStatus.Ready, store.Entries[entry.Id].Status));
    }

    /// <summary>A later version of a plan is allowed to move an entry still in
    /// flight on: it is not one of the not-yet-started entries the re-import
    /// clears, so restating its type and status rewrites both, the same way the
    /// title and body are rewritten.</summary>
    [Fact]
    public async Task Reimporting_applies_a_restated_type_and_status_to_an_entry_still_in_flight()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));

        var second = await Import(store, "# Step one\n`task` `!in-progress` `#myplan` `id:step-one`\n");

        Assert.Equal(1, second.Updated);
        Assert.Equal(0, second.Removed);
        var updated = store.Entries[firstId];
        Assert.Equal(EntryType.Task, updated.Type);
        Assert.Equal(EntryStatus.InProgress, updated.Status);
    }

    /// <summary>Requirement "Re-import updates a task under way",
    /// .devbook/domain/work/requirements.task.md. Dropping the status token from a
    /// later plan version is not an instruction to send the entry back to Draft:
    /// status is the one field <c>TaskEntryFields.ApplyToExisting</c> leaves alone
    /// unless restated, so progress made since the import survives.</summary>
    [Fact]
    public async Task New_instructions()
    {
        // Given an in-progress task whose entry has new instructions and no status
        var store = new InMemoryTaskRepository();
        var first = await Import(store, "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n\nOriginal instructions.\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));

        // When the new version is imported
        await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n\nRevised instructions.\n");

        // Then the task has the new instructions and is still in progress
        var task = store.Entries[firstId];
        Assert.Equal("Revised instructions.", task.ContentMd.Trim());
        Assert.Equal(EntryStatus.InProgress, task.Status);
    }

    /// <summary>A block somebody set by hand survives a re-import whose plan says
    /// nothing about it: the plan never knew the step was blocked, so restating
    /// the step is not a person saying the obstacle is gone. A plan that does
    /// write a <c>blocked:</c> token is the plan's to say, and is applied.</summary>
    [Fact]
    public async Task Reimporting_keeps_a_block_set_by_hand_unless_the_plan_writes_one()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));
        store.Entries[firstId].SetBlockedSince(new DateOnly(2026, 10, 1));

        var second = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n\nRevised body.\n");

        Assert.Equal(1, second.Updated);
        Assert.Equal(new DateOnly(2026, 10, 1), store.Entries[firstId].BlockedSince);

        await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one` `blocked:2026-10-04`\n");

        Assert.Equal(new DateOnly(2026, 10, 4), store.Entries[firstId].BlockedSince);
    }

    /// <summary>Requirement "Re-import leaves settled tasks alone",
    /// .devbook/domain/work/requirements.task.md. A status a later plan version
    /// states cannot reopen finished work: the match is settled, so the whole
    /// entry is skipped. The companion to
    /// <see cref="Reimporting_against_a_done_entry_leaves_it_untouched_and_counts_it_skipped"/>,
    /// which covers the same rule for title and body.</summary>
    [Fact]
    public async Task A_restated_status_on_a_finished_task()
    {
        // Given a done task whose entry now states ready
        var store = new InMemoryTaskRepository();
        var first = await Import(store, "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));
        const string newVersion = "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n";

        // When the new version is imported
        var second = await Import(store, newVersion);

        // Then the task is still done
        Assert.Equal(1, second.Skipped);
        Assert.Equal(EntryStatus.Done, store.Entries[firstId].Status);
    }

    [Fact]
    public async Task The_shared_tag_every_entry_carries_becomes_the_import_plan_id()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `#myplan` `#other`\n\n"
            + "# Second prompt\n`prompt` `#myplan`\n";

        var result = await Import(store, plan);

        Assert.All(result.Entries, e => Assert.Equal("myplan", store.Entries[e.Id].ImportPlanId));
    }

    /// <summary>No tag is common to every entry, so there is nothing to derive a
    /// plan id from — both entries still import, per ADR 0096's accepted
    /// limitation, they simply cannot be matched by a later re-import.</summary>
    [Fact]
    public async Task No_shared_tag_still_imports_but_carries_no_plan_id()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `#alpha`\n\n"
            + "# Second prompt\n`prompt` `#beta`\n";

        var result = await Import(store, plan);

        Assert.Equal(2, result.Created);
        Assert.All(result.Entries, e => Assert.Null(store.Entries[e.Id].ImportPlanId));
    }

    /// <summary>An entry of the previous version that nobody has started yet is
    /// cleared and written again from the version just brought in, rather than
    /// edited in place. It is a fresh entry with a new real id — what survives a
    /// re-import is the work someone has actually picked up.</summary>
    [Fact]
    public async Task Reimporting_replaces_an_entry_nobody_has_started()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Draft title\n`prompt` `#myplan` `id:step-one`\n\nOriginal body.\n");
        var firstId = Assert.Single(first.Entries).Id;

        var second = await Import(store, "# Revised title\n`prompt` `#myplan` `id:step-one`\n\nRevised body.\n");

        Assert.Equal(0, second.Created);
        Assert.Equal(1, second.Replaced);
        Assert.Equal(0, second.Updated);
        Assert.Equal(0, second.Skipped);
        Assert.Equal(0, second.Removed);

        // Replaced, not duplicated: one live entry, and it is the new one.
        var live = Assert.Single(Live(store));
        var imported = Assert.Single(second.Entries);
        Assert.Equal(live.Id, imported.Id);
        Assert.NotEqual(firstId, imported.Id);
        Assert.Equal("Revised title", imported.Title);
        Assert.Equal("Revised body.", imported.Body.Trim());

        // The one it replaced is tombstoned rather than dropped, so the
        // replacement travels to the other devices too (ADR 0087).
        Assert.NotNull(store.Entries[firstId].DeletedAt);
    }

    /// <summary>The whole point of clearing first: an entry with no <c>id:</c>
    /// can never be matched, so a re-import used to leave a second copy of it
    /// behind every time.</summary>
    [Fact]
    public async Task Reimporting_a_plan_whose_entries_carry_no_id_does_not_duplicate_them()
    {
        var store = new InMemoryTaskRepository();

        await Import(store, "# Same title every time\n`prompt` `#myplan`\n");
        var second = await Import(store, "# Same title every time\n`prompt` `#myplan`\n");

        // Nothing to recognize it by, so it counts as a create against a
        // removal rather than a replacement — the entry is written once either
        // way, which is what the reader sees.
        Assert.Equal(1, second.Created);
        Assert.Equal(0, second.Replaced);
        Assert.Equal(1, second.Removed);
        Assert.Single(Live(store));
    }

    /// <summary>Requirement "Re-import replaces the plan's unstarted tasks",
    /// .devbook/domain/work/requirements.task.md. Clearing is by plan, not by what
    /// the new version happens to mention: a prompt dropped from the plan goes with
    /// it, which is how a plan stops describing work nobody started.</summary>
    [Fact]
    public async Task A_dropped_entry()
    {
        // Given a plan imported once with a ready entry the new version no longer lists
        var store = new InMemoryTaskRepository();
        const string first =
            "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n\n"
            + "# Step two\n`prompt` `!ready` `#myplan` `id:step-two`\n";
        var imported = await Import(store, first);
        var stepTwoId = Assert.Single(imported.Entries, e => e.Title == "Step two").Id;

        // When the new version is imported
        var second = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");

        // Then that task is gone
        Assert.Equal(1, second.Removed);
        Assert.NotNull(store.Entries[stepTwoId].DeletedAt);
        Assert.Equal(["Step one"], Live(store).Select(entry => entry.Title));
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-replaced-entry-stating-no-status-keeps-its-tasks-status</remarks>
    [Fact]
    public async Task A_held_entry_imported_again()
    {
        // Given a plan imported once with an entry held at draft
        var store = new InMemoryTaskRepository();
        await Import(store, "# Step one\n`prompt` `!draft` `+myplan` `id:step-one`\n");

        // When a new version states no status for that entry
        var second = await Import(store, "# Step one, revised\n`prompt` `+myplan` `id:step-one`\n");

        // Then its task is still at draft
        Assert.Equal(1, second.Replaced);
        Assert.Equal(EntryStatus.Draft, Assert.Single(Live(store)).Status);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-replaced-entry-stating-no-status-keeps-its-tasks-status</remarks>
    [Fact]
    public async Task A_held_entry_the_new_version_releases()
    {
        // Given a plan imported once with an entry held at draft
        var store = new InMemoryTaskRepository();
        await Import(store, "# Step one\n`prompt` `!draft` `+myplan` `id:step-one`\n");

        // When a new version states ready for that entry
        await Import(store, "# Step one\n`prompt` `!ready` `+myplan` `id:step-one`\n");

        // Then its task is at ready
        Assert.Equal(EntryStatus.Ready, Assert.Single(Live(store)).Status);
    }

    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-an-entry-stating-no-status-arrives-ready</remarks>
    [Fact]
    public async Task A_held_entry_under_a_changed_id()
    {
        // Given a plan imported once with an entry held at draft
        var store = new InMemoryTaskRepository();
        await Import(store, "# Step one\n`prompt` `!draft` `+myplan` `id:step-one`\n");

        // When a new version lists it under another id with no status
        var second = await Import(store, "# Step one\n`prompt` `+myplan` `id:step-1`\n");

        // Then its task is at ready
        Assert.Equal(1, second.Created);
        Assert.Equal(EntryStatus.Ready, Assert.Single(Live(store)).Status);
    }

    /// <summary>Two stored copies of one step, as two devices importing apart can leave: the
    /// held copy decides, whichever the store lists first.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-replaced-entry-stating-no-status-keeps-its-tasks-status</remarks>
    [Fact]
    public async Task A_held_copy_beside_a_ready_one_keeps_the_entry_held()
    {
        var store = new InMemoryTaskRepository();
        await Import(store, "# Step one\n`prompt` `!ready` `+myplan` `id:step-one`\n");
        var other = await Import(store, "# Step one\n`prompt` `!draft` `+other` `id:step-one`\n");
        store.Entries[Assert.Single(other.Entries).Id].SetImportPlanId("+myplan");

        await Import(store, "# Step one\n`prompt` `+myplan` `id:step-one`\n");

        Assert.Equal(EntryStatus.Draft, Assert.Single(Live(store)).Status);
    }

    /// <summary>The store may hold a step of the same id under two plans, so a held step's
    /// status must not reach another plan's.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-replaced-entry-stating-no-status-keeps-its-tasks-status</remarks>
    [Fact]
    public async Task A_held_entry_does_not_hold_another_plans_entry_of_the_same_id()
    {
        var store = new InMemoryTaskRepository();
        await Import(store, "# Held\n`prompt` `!draft` `+plan-a` `id:step-one`\n");

        var second = await Import(
            store,
            "# Other plan\n`prompt` `+plan-b` `id:step-one`\n\n# Same plan\n`prompt` `+plan-a` `id:step-two`\n");

        Assert.Equal(EntryStatus.Ready, StatusOf(store, second, "Other plan"));
        Assert.Equal(EntryStatus.Ready, StatusOf(store, second, "Same plan"));
    }

    /// <summary>Only the plan being brought in is cleared. Another plan's
    /// not-yet-started entries are somebody else's batch of work and are not
    /// this import's to touch.</summary>
    [Fact]
    public async Task Reimporting_leaves_another_plans_entries_alone()
    {
        var store = new InMemoryTaskRepository();

        var other = await Import(store, "# Other plan step\n`prompt` `#otherplan` `id:step-one`\n");
        var otherId = Assert.Single(other.Entries).Id;

        await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");
        var second = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");

        Assert.Equal(1, second.Replaced);
        Assert.Null(store.Entries[otherId].DeletedAt);
    }

    /// <summary>Requirement "Re-import touches only the plan's own tasks",
    /// .devbook/domain/work/requirements.task.md. Only Import writes
    /// <c>import_plan_id</c>, and that — not the tag — is what says an entry came
    /// from a plan and can be replaced by a later version of it.</summary>
    [Fact]
    public async Task A_hand_tagged_task()
    {
        // Given a ready task tagged with the plan by hand, beside the plan's own
        // imported step
        var store = new InMemoryTaskRepository();
        var handTyped = new TaskItem("Hand typed", "Typed by hand.", EntryType.Task, Priority.Medium, tags: ["myplan"]);
        handTyped.OverrideStatus(EntryStatus.Ready, new DateOnly(2026, 1, 1));
        await store.SaveAsync(handTyped, TestContext.Current.CancellationToken);
        await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");

        // When the new version is imported
        var second = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");

        // Then the task is unchanged
        Assert.Equal(1, second.Replaced);
        var after = store.Entries[handTyped.Id];
        Assert.Null(after.DeletedAt);
        Assert.Equal(("Hand typed", "Typed by hand.", EntryStatus.Ready), (after.Title, after.ContentMd, after.Status));
    }

    /// <summary>An entry someone has picked up, finished or archived is never
    /// cleared — the rule is about work not yet started, and everything else
    /// keeps the outcome it already had.</summary>
    [Theory]
    [InlineData(EntryStatus.InProgress)]
    [InlineData(EntryStatus.Done)]
    [InlineData(EntryStatus.Archived)]
    public async Task Reimporting_never_removes_an_entry_that_is_no_longer_waiting(EntryStatus status)
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Step one\n`prompt` `!ready` `#myplan` `id:step-one`\n");
        var firstId = Assert.Single(first.Entries).Id;
        if (status is EntryStatus.Archived) store.Entries[firstId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));
        store.Entries[firstId].OverrideStatus(status, new DateOnly(2026, 1, 1));

        var second = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one`\n");

        Assert.Equal(0, second.Removed);
        Assert.Null(store.Entries[firstId].DeletedAt);
        Assert.Equal(status, store.Entries[firstId].Status);
    }

    /// <summary>Without a shared tag there is no plan to have a previous version
    /// of, so nothing is cleared — the entries are simply brought in, as they
    /// always were.</summary>
    [Fact]
    public async Task A_plan_with_no_shared_tag_removes_nothing()
    {
        var store = new InMemoryTaskRepository();

        await Import(store, "# Step one\n`prompt` `id:step-one`\n");
        var second = await Import(store, "# Step one\n`prompt` `id:step-one`\n");

        Assert.Equal(0, second.Removed);
        Assert.Equal(2, Live(store).Count);
    }

    /// <summary>A later plan version does not reopen finished work — the same
    /// principle Occurrence Spawning applies to a completed recurring
    /// entry.</summary>
    [Fact]
    public async Task Reimporting_against_a_done_entry_leaves_it_untouched_and_counts_it_skipped()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Draft title\n`prompt` `#myplan` `id:step-one` `!ready`\n\nOriginal body.\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));

        var second = await Import(store, "# Revised title\n`prompt` `#myplan` `id:step-one`\n\nRevised body.\n");

        Assert.Equal(0, second.Created);
        Assert.Equal(0, second.Updated);
        Assert.Equal(1, second.Skipped);
        Assert.Empty(second.Entries);

        // Untouched: still the original title and body.
        var untouched = store.Entries[firstId];
        Assert.Equal("Draft title", untouched.Title);
        Assert.Equal(EntryStatus.Done, untouched.Status);
    }

    /// <summary>The same check for an archived match — the other settled status
    /// a later plan version must not reopen.</summary>
    [Fact]
    public async Task Reimporting_against_an_archived_entry_leaves_it_untouched_and_counts_it_skipped()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Draft title\n`prompt` `#myplan` `id:step-one` `!ready`\n\nOriginal body.\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));
        store.Entries[firstId].OverrideStatus(EntryStatus.Archived, new DateOnly(2026, 1, 1));

        var second = await Import(store, "# Revised title\n`prompt` `#myplan` `id:step-one`\n\nRevised body.\n");

        Assert.Equal(1, second.Skipped);
        Assert.Equal("Draft title", store.Entries[firstId].Title);
    }

    /// <summary>The tick is finished work on its own terms: an entry the person
    /// ticked off while it still read Ready is neither cleared as "not started"
    /// nor rewritten by a later plan version.</summary>
    [Fact]
    public async Task Reimporting_against_a_ticked_entry_leaves_it_untouched_and_counts_it_skipped()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Draft title\n`prompt` `#myplan` `id:step-one` `!ready`\n\nOriginal body.\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].SetCompletedOn(new DateOnly(2026, 9, 22));

        var second = await Import(store, "# Revised title\n`prompt` `#myplan` `id:step-one`\n\nRevised body.\n");

        Assert.Equal(0, second.Removed);
        Assert.Equal(1, second.Skipped);
        Assert.Null(store.Entries[firstId].DeletedAt);
        Assert.Equal("Draft title", store.Entries[firstId].Title);
        Assert.Equal(EntryStatus.Ready, store.Entries[firstId].Status);
    }

    /// <summary>A dependency on a skipped-but-referenced entry still resolves —
    /// a settled prompt is a real entry, even one this run leaves
    /// untouched.</summary>
    [Fact]
    public async Task A_dependency_on_a_skipped_entry_still_resolves_to_its_real_id()
    {
        var store = new InMemoryTaskRepository();

        var first = await Import(store, "# Step one\n`prompt` `#myplan` `id:step-one` `!ready`\n");
        var firstId = Assert.Single(first.Entries).Id;
        store.Entries[firstId].OverrideStatus(EntryStatus.Done, new DateOnly(2026, 1, 1));

        const string plan =
            "# Step one\n`prompt` `#myplan` `id:step-one`\n\n"
            + "# Step two\n`prompt` `#myplan` `id:step-two` `after:step-one`\n";

        var result = await Import(store, plan);

        Assert.Equal(1, result.Skipped);
        var stepTwo = Assert.Single(result.Entries, e => e.Title == "Step two");
        Assert.Equal([firstId.ToString()], stepTwo.DependsOn!);
    }

    [Fact]
    public async Task An_empty_plan_is_a_validation_error()
    {
        var store = new InMemoryTaskRepository();

        var result = await new ImportPlanHandler(store, new FakeRepositoryDirectory())
            .Handle(new ImportPlan.Command("\n\n   \n"), TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ImportPlanHandler.EmptyPlan, error);
    }

    /// <summary>
    /// Two entries in one document both claiming the same <c>id:</c> is a plan
    /// nothing can act on: an <c>after:</c> naming that id has two answers, and on
    /// a re-import both segments resolve to the one stored entry and overwrite
    /// each other while the count claims two updates. Refused before anything is
    /// written, naming the id so the text can be fixed.
    /// </summary>
    [Fact]
    public async Task Two_entries_claiming_the_same_id_are_a_validation_error()
    {
        var store = new InMemoryTaskRepository();

        var directory = new FakeRepositoryDirectory();

        const string plan =
            "# First prompt\n`prompt` `#myplan` `id:same` `repo:brand-new`\n\n"
            + "# Second prompt\n`prompt` `#myplan` `id:same` `repo:brand-new`\n";

        var result = await new ImportPlanHandler(store, directory).Handle(new ImportPlan.Command(plan), TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ImportPlanHandler.DuplicateItemId("same"), error);
        Assert.Contains("same", error.Message, StringComparison.Ordinal);

        // Refused before the writing pass, so the plan leaves nothing half-imported.
        Assert.Empty(store.Entries);

        // And nothing half-registered either. Registering a repository is a write
        // to the workspace like creating an entry is, so a plan Import refuses
        // must not leave one behind for somebody to go and delete — which it did
        // while repository resolution ran inside the parse pipeline, ahead of
        // this guard.
        Assert.Empty(directory.Registered);
    }

    /// <summary>The same refusal on a re-import, where the damage would be worse:
    /// both segments match the one stored entry, so the second would silently
    /// overwrite what the first just wrote.</summary>
    [Fact]
    public async Task Two_entries_claiming_the_same_id_are_refused_on_a_reimport_too()
    {
        var store = new InMemoryTaskRepository();

        await Import(store, "# First prompt\n`prompt` `#myplan` `id:same`\n");
        var before = Assert.Single(store.Entries).Value.Title;

        const string plan =
            "# Renamed once\n`prompt` `#myplan` `id:same`\n\n"
            + "# Renamed twice\n`prompt` `#myplan` `id:same`\n";

        var result = await new ImportPlanHandler(store, new FakeRepositoryDirectory())
            .Handle(new ImportPlan.Command(plan), TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ImportPlanHandler.DuplicateItemId("same"), error);
        Assert.Equal(before, Assert.Single(store.Entries).Value.Title);
    }

    /// <summary>The Import dialog's "Target repository" field fills in for an
    /// entry that names none of its own — the same mechanism `repo:` already
    /// uses, sourced from the command instead of a parsed token.
    /// <para>
    /// Stored as an id, like every other repository value: the empty registry
    /// here has never heard of "widgets", so Import registers it, and a bare name
    /// registers with owner and name standing in as the alias.
    /// </para></summary>
    [Fact]
    public async Task An_entry_with_no_repo_token_picks_up_the_default_repo()
    {
        var store = new InMemoryTaskRepository();

        var result = await Import(store, "# Only prompt\n`prompt`\n", defaultRepo: "widgets");

        Assert.Equal(["widgets/widgets"], Assert.Single(result.Entries).RepoIds!);
    }

    /// <summary>An entry's own `repo:` token is the power-user override and
    /// always wins, even when a default is also supplied — a plan spanning more
    /// than one repository still works.</summary>
    [Fact]
    public async Task An_entry_with_its_own_repo_token_keeps_it_even_when_a_default_is_supplied()
    {
        var store = new InMemoryTaskRepository();

        var result = await Import(store, "# Only prompt\n`prompt` `repo:its-own-repo`\n", defaultRepo: "widgets");

        Assert.Equal(["its-own-repo/its-own-repo"], Assert.Single(result.Entries).RepoIds!);
    }

    /// <summary>Requirement "The batch's target repository fills only the entries
    /// naming none", .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task A_mixed_batch()
    {
        // Given a target repository filled in and two entries, one naming its own repository
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets", "gadgets");
        const string plan =
            "# Names none\n`prompt` `#myplan`\n\n"
            + "# Names its own\n`prompt` `#myplan` `repo:gadgets`\n";

        // When the plan is imported
        var result = await Import(store, plan, defaultRepo: "widgets", directory: directory);

        // Then each entry keeps its own repository or takes the target
        Assert.Equal(["someone/widgets"], store.Entries[Assert.Single(result.Entries, e => e.Title == "Names none").Id].RepoIds);
        Assert.Equal(["someone/gadgets"], store.Entries[Assert.Single(result.Entries, e => e.Title == "Names its own").Id].RepoIds);
    }

    /// <summary>Requirement "An unknown repository is registered before its task",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task A_new_repository()
    {
        // Given an entry naming a repository the registry has never seen
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets");
        const string plan = "# Only prompt\n`prompt` `#myplan` `repo:newcomer`\n";

        // When the plan is imported
        var result = await Import(store, plan, directory: directory);

        // Then the registry holds that repository and the task targets it
        var registered = directory.Resolve("newcomer");
        Assert.NotNull(registered);
        Assert.Equal([registered.Id], store.Entries[Assert.Single(result.Entries).Id].RepoIds);
    }

    /// <summary>A name the registry already knows resolves to that repository's
    /// id and nothing is registered — per ADR 0096 auto-registration is what
    /// happens to an <em>unrecognized</em> name, so a plan naming repositories
    /// that already exist must leave the registry exactly as it found it.</summary>
    [Fact]
    public async Task A_repo_name_the_registry_already_knows_resolves_without_registering_anything()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets");

        var result = await Import(store, "# Only prompt\n`prompt` `repo:widgets`\n", directory: directory);

        Assert.Equal(["someone/widgets"], Assert.Single(result.Entries).RepoIds!);
        Assert.Empty(directory.Registered);
    }

    /// <summary>An import that names an archived repository files its entries under
    /// that repository and leaves it archived: Register never unarchives, and the
    /// report names it so the reader learns the work went somewhere Backlog no
    /// longer reads (local ADR 0102).</summary>
    [Fact]
    public async Task An_import_naming_an_archived_repository_files_under_it_leaves_it_archived_and_reports_it()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets", "budgetbeheer");
        directory.SetArchived("someone/budgetbeheer", archived: true);

        const string plan =
            "# First prompt\n`prompt` `#myplan` `repo:budgetbeheer`\n\n"
            + "# Second prompt\n`prompt` `#myplan` `repo:budgetbeheer` `repo:widgets`\n";

        var result = await Import(store, plan, directory: directory);

        Assert.All(result.Entries, entry => Assert.Contains("someone/budgetbeheer", entry.RepoIds!));
        Assert.True(directory.Resolve("someone/budgetbeheer")!.IsArchived);
        Assert.Equal(["someone/budgetbeheer"], result.ArchivedRepositories!);
    }

    /// <summary>An import that names only active repositories says nothing about
    /// archiving: the report names no archived repository.</summary>
    [Fact]
    public async Task An_import_naming_only_active_repositories_reports_no_archived_repository()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets");

        var result = await Import(store, "# Only prompt\n`prompt` `repo:widgets`\n", directory: directory);

        Assert.Null(result.ArchivedRepositories);
    }

    /// <summary>The Import dialog's matching row is the reader saying "the plan
    /// calls it this, I mean that repository". That answer is the strongest
    /// signal there is — a person looked at it — so it is taken before the
    /// registry is consulted and nothing is registered behind it.</summary>
    [Fact]
    public async Task A_name_the_reader_matched_in_the_dialog_wins_over_the_registry()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory("widgets");

        var result = await Import(
            store,
            "# Only prompt\n`prompt` `repo:Fancy Widgets`\n",
            directory: directory,
            repoMatches: new Dictionary<string, string> { ["Fancy Widgets"] = "widgets" });

        // The answer they gave is resolved through the registry like any other
        // name, so both branches end at an id rather than one ending at whatever
        // the dialog happened to put in the map.
        Assert.Equal(["someone/widgets"], Assert.Single(result.Entries).RepoIds!);
        Assert.Empty(directory.Registered);
        Assert.DoesNotContain("Fancy Widgets", directory.Resolved);
    }

    /// <summary>A name nothing recognises is registered on the spot, per local ADR
    /// 0096 — once for the whole plan, however many entries name it. Registering
    /// per entry would be the same repository asked for twice, and a registry
    /// that answered by adding it twice would be a plan quietly corrupting the
    /// workspace it introduced itself to.</summary>
    [Fact]
    public async Task An_unknown_repo_named_by_two_entries_is_registered_once_for_the_whole_plan()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory();

        const string plan =
            "# First prompt\n`prompt` `#myplan` `repo:newcomer`\n\n"
            + "# Second prompt\n`prompt` `#myplan` `repo:newcomer`\n";

        var result = await Import(store, plan, directory: directory);

        Assert.Equal(["newcomer"], directory.Registered);
        Assert.All(result.Entries, entry => Assert.Equal(["newcomer/newcomer"], entry.RepoIds!));
    }

    /// <summary>
    /// A registration the registry could not keep stops the import with the
    /// registry's own sentence. Filing the entries anyway would point them at a
    /// repository that is gone after a restart — or, with an unreadable registry,
    /// one that never existed at all — and the reader would have no way to know
    /// the import had gone wrong.
    /// </summary>
    [Fact]
    public async Task A_repository_registration_that_fails_stops_the_import_with_the_registrys_message()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory { FailsWith = "The registry could not be written." };

        var result = await new ImportPlanHandler(store, directory)
            .Handle(new ImportPlan.Command("# Only prompt\n`prompt` `repo:newcomer`\n"), TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("The registry could not be written.", error.Message);
        Assert.Equal(["newcomer"], directory.Registered);
        Assert.Empty(store.Entries);
        Assert.Equal(0, store.Writes);
    }

    /// <summary>The same refusal on a re-import, where it matters most: the
    /// previous version's not-yet-started entries are cleared before the new ones
    /// are written, so a failure found after that clear would leave the plan with
    /// neither version. Resolution runs first, so nothing is touched.</summary>
    [Fact]
    public async Task A_failed_registration_on_a_reimport_leaves_the_previous_version_standing()
    {
        var store = new InMemoryTaskRepository();
        var directory = new FakeRepositoryDirectory();

        await Import(store, "# First prompt\n`prompt` `#myplan` `id:first`\n", directory: directory);
        var before = Assert.Single(store.Entries).Value;
        store.Writes = 0;

        directory.FailsWith = "The registry could not be written.";
        var result = await new ImportPlanHandler(store, directory)
            .Handle(
                new ImportPlan.Command("# First prompt, revised\n`prompt` `#myplan` `id:first` `repo:newcomer`\n"),
                TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("The registry could not be written.", error.Message);
        Assert.Equal(0, store.Writes);

        var after = Assert.Single(store.Entries).Value;
        Assert.Same(before, after);
        Assert.Equal("First prompt", after.Title);
        Assert.Null(after.DeletedAt);
    }

    /// <summary>
    /// A document may hold both kinds (ADR 0096 §5). The task entries come
    /// in as they always have; the <c>plan</c> entry is not one of them and does
    /// not become a task — the one outcome ruling 2 rules out, and the one this
    /// path could still have produced, since Import is the only caller the entry
    /// editor's refusal does not stand in front of.
    /// <para>
    /// Carrying it across to Roadmap is the intake port's job, and this handler has
    /// none here — <c>ImportPlanRoadmapIntakeTests</c> covers the crossing. Letting
    /// it through as a task would be a task typed from a word the task model cannot
    /// hold, which the next canonical rewrite would strip in silence.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_plan_entry_in_the_document_does_not_become_a_task()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# Imported plans on the roadmap\n`plan` `+myplan` `id:the-item` `due:2026-10-31`\n\n"
            + "What the plan is about.\n\n"
            + "# First prompt\n`prompt` `+myplan` `id:first`\n\n"
            + "# Second prompt\n`prompt` `+myplan` `id:second` `after:first`\n";

        var result = await Import(store, plan);

        Assert.Equal(2, result.Created);
        Assert.Equal(["First prompt", "Second prompt"], Live(store).Select(entry => entry.Title).Order());
        Assert.DoesNotContain(Live(store), entry => entry.Title == "Imported plans on the roadmap");
    }

    /// <summary>The dependency between the two task entries still resolves with a
    /// plan entry sitting between them in the document: the <c>plan</c> entry is
    /// dropped before the id pass, so it takes no part in the task-level
    /// resolution and leaves nothing dangling behind it.</summary>
    [Fact]
    public async Task Dropping_a_plan_entry_leaves_the_task_entries_ids_intact()
    {
        var store = new InMemoryTaskRepository();

        const string plan =
            "# First prompt\n`prompt` `+myplan` `id:first`\n\n"
            + "# Imported plans on the roadmap\n`plan` `+myplan` `id:the-item`\n\n"
            + "# Second prompt\n`prompt` `+myplan` `id:second` `after:first`\n";

        var result = await Import(store, plan);

        Assert.Equal(2, result.Created);

        var first = Assert.Single(Live(store), entry => entry.Title == "First prompt");
        var second = Assert.Single(Live(store), entry => entry.Title == "Second prompt");
        Assert.Equal([first.Id.ToString()], second.DependsOn!);
    }

    private static async Task<ImportPlan.Response> Import(
        ITaskRepository store,
        string rawText,
        string? defaultRepo = null,
        FakeRepositoryDirectory? directory = null,
        IReadOnlyDictionary<string, string>? repoMatches = null)
    {
        var handler = new ImportPlanHandler(store, directory ?? new FakeRepositoryDirectory());
        var result = await handler.Handle(new ImportPlan.Command(rawText, defaultRepo, repoMatches));

        var ok = Assert.IsType<Ok<ImportPlan.Response>>(result.Value);
        return ok.Value;
    }

    /// <summary>What the store would still show. A replaced entry is tombstoned
    /// rather than dropped, so counting <c>Entries</c> alone would not tell a
    /// duplicate from a replacement.</summary>
    private static IReadOnlyList<TaskItem> Live(InMemoryTaskRepository store) =>
        [.. store.Entries.Values.Where(entry => entry.DeletedAt is null)];

    private static EntryType TypeOf(InMemoryTaskRepository store, ImportPlan.Response result, string title) =>
        store.Entries[Assert.Single(result.Entries, e => e.Title == title).Id].Type;

    private static EntryStatus StatusOf(InMemoryTaskRepository store, ImportPlan.Response result, string title) =>
        store.Entries[Assert.Single(result.Entries, e => e.Title == title).Id].Status;
}
