using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// Restoring a change set (local ADR 0086 §9): its revisions walked newest first, each
/// document written back as a later save, a document changed since kept unless the
/// person restores it anyway, and the restore recorded as a change set of its own that
/// the restored one points at.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteChangeRestoreTests : IDisposable
{
    private static readonly IReadOnlySet<DocumentKey> NoOverrides = new HashSet<DocumentKey>();

    private readonly TemporaryDirectory _temp = new("backlog-change-restore");
    private readonly SqliteTaskRepository _tasks;
    private readonly SqliteChangeRestore _restore;
    private readonly SqliteChangeJournal _journal;

    public SqliteChangeRestoreTests()
    {
        _tasks = new SqliteTaskRepository(_temp.Path);
        _restore = new SqliteChangeRestore(_temp.Path, JournalledKinds.All(_tasks));
        _journal = new SqliteChangeJournal(_tasks.DatabasePath, JournalledKinds.All(_tasks));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_clean_restore_brings_back_what_the_change_set_replaced_as_a_later_save()
    {
        var task = await AddAsync("Plan the trip", "Book the train.");
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Plan the trip (agent)");
            held.OverrideStatus(EntryStatus.Done, new DateOnly(2026, 11, 25));
            await _tasks.SaveAsync(held, Token);
        });
        var agentStamp = (await ReloadAsync(task)).UpdatedAt;

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        var step = Assert.Single(plan.Steps);
        Assert.Equal(new DocumentKey("task", task.Id.ToString()), step.Key);
        Assert.Equal(RestoreAction.Revert, step.Action);
        Assert.False(step.Conflict);
        Assert.Equal("Restore of agent run", plan.RestoreLabel);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal(0, outcome.Kept);
        var restored = await ReloadAsync(task);
        Assert.Equal("Plan the trip", restored.Title);
        Assert.NotEqual(EntryStatus.Done, restored.Status);
        Assert.True(restored.UpdatedAt > agentStamp, "A restore is a later save, never a rewind.");

        var entries = await _journal.ListAsync(cancellationToken: Token);
        var restore = Assert.Single(entries, entry => entry.ChangeSet.Id == outcome.RestoreChangeSetId).ChangeSet;
        Assert.Equal(ChangeActor.Person, restore.Actor);
        Assert.Equal("Restore of agent run", restore.Label);
        Assert.Equal(outcome.RestoreChangeSetId, Assert.Single(entries, entry => entry.ChangeSet.Id == agent.Id).ChangeSet.UndoneBy);
        Assert.Equal(outcome.RestoreChangeSetId, (await _restore.PlanAsync(agent.Id, Token))!.UndoneBy);
    }

    /// <summary>A restore runs in no command, and still shows on screen and reaches the sync loop:
    /// both a task written back and one the change set created, which is tombstoned. Notifications is
    /// composed, as in the heads, because ending a task sends its close command inside the restore.</summary>
    [Fact]
    public async Task A_restored_task_is_announced_and_forwarded_to_sync()
    {
        await using var provider = new ServiceCollection()
            .AddBacklogSqlite(_ => _temp.Path)
            .AddTasksModule()
            .AddNotificationsModule()
            .AddSingleton<IDeviceIdentitySource>(new StubDeviceIdentity())
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var restore = new SqliteChangeRestore(_temp.Path, [.. provider.GetServices<SqliteJournalledKind>()]);
        var task = await AddAsync("Plan the trip", "Book the train.");
        var renamed = await AgentAsync("renamed", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Plan the trip (agent)");
            await _tasks.SaveAsync(held, Token);
        });
        var created = await AgentAsync("created", () =>
            _tasks.SaveAsync(new TaskItem("Made by an agent", string.Empty, EntryType.Task), Token));
        var heard = new List<string>();
        provider.GetRequiredService<ITaskChangeNotice>().Changed += () => heard.Add("screens");
        provider.GetRequiredService<LocalTaskChanges>().Changed += () => heard.Add("sync");

        Assert.Equal(1, (await restore.RestoreAsync(renamed.Id, NoOverrides, Token)).Restored);
        Assert.Equal(["screens", "sync"], heard);

        Assert.Equal(1, (await restore.RestoreAsync(created.Id, NoOverrides, Token)).Restored);
        Assert.Equal(["screens", "sync", "screens", "sync"], heard);
    }

    [Fact]
    public async Task A_document_changed_since_is_a_conflict_kept_as_it_is()
    {
        var untouched = await AddAsync("Untouched since", string.Empty);
        var edited = await AddAsync("Edited since", string.Empty);
        var agent = await AgentAsync("agent run", async () =>
        {
            foreach (var task in new[] { untouched, edited })
            {
                var held = await ReloadAsync(task);
                held.Rename(held.Title + " (agent)");
                await _tasks.SaveAsync(held, Token);
            }
        });

        await PersonEditAsync(edited, "Edited since (mine)");

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        Assert.Equal(1, plan.ConflictCount);
        Assert.True(Assert.Single(plan.Steps, step => step.Key.Id == edited.Id.ToString()).Conflict);
        Assert.False(Assert.Single(plan.Steps, step => step.Key.Id == untouched.Id.ToString()).Conflict);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal(1, outcome.Kept);
        Assert.Equal("Untouched since", (await ReloadAsync(untouched)).Title);
        Assert.Equal("Edited since (mine)", (await ReloadAsync(edited)).Title);
    }

    [Fact]
    public async Task A_conflict_restored_anyway_takes_the_prior_content_over_the_later_edit()
    {
        var edited = await AddAsync("Edited since", string.Empty);
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(edited);
            held.Rename("Edited since (agent)");
            await _tasks.SaveAsync(held, Token);
        });
        await PersonEditAsync(edited, "Edited since (mine)");
        var mineStamp = (await ReloadAsync(edited)).UpdatedAt;

        var outcome = await _restore.RestoreAsync(
            agent.Id,
            new HashSet<DocumentKey> { new("task", edited.Id.ToString()) },
            Token);

        Assert.Equal(1, outcome.Restored);
        var restored = await ReloadAsync(edited);
        Assert.Equal("Edited since", restored.Title);
        Assert.True(restored.UpdatedAt > mineStamp);
    }

    [Fact]
    public async Task A_deleted_task_comes_back_live_and_stamped_later_than_its_tombstone()
    {
        var task = await AddAsync("Deleted by the agent", "Keep me.");
        var agent = await AgentAsync("delete", async () =>
        {
            var held = await ReloadAsync(task);
            held.MarkDeleted();
            await _tasks.SaveAsync(held, Token);
        });
        Assert.Null(await _tasks.GetAsync(task.Id, Token));
        var tombstone = await StoredAsync(task.Id);
        Assert.NotNull(tombstone.DeletedAt);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        var restored = await ReloadAsync(task);
        Assert.Null(restored.DeletedAt);
        Assert.Equal("Keep me.", restored.ContentMd);
        Assert.True(restored.UpdatedAt > tombstone.UpdatedAt, "The restore must beat the tombstone on every device.");
    }

    [Fact]
    public async Task A_task_the_change_set_created_is_tombstoned()
    {
        TaskItem created = null!;
        var agent = await AgentAsync("create_item", async () =>
        {
            created = new TaskItem("Made by the agent", string.Empty, EntryType.Task);
            await _tasks.SaveAsync(created, Token);
        });

        Assert.Equal(RestoreAction.Tombstone, Assert.Single((await _restore.PlanAsync(agent.Id, Token))!.Steps).Action);

        await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Null(await _tasks.GetAsync(created.Id, Token));
        Assert.NotNull((await StoredAsync(created.Id)).DeletedAt);
    }

    [Fact]
    public async Task A_deleted_goal_comes_back_and_a_created_one_is_tombstoned()
    {
        var goals = new SqliteGoalRepository(_temp.Path);
        var kept = Goal.Restore(new GoalId(Guid.NewGuid()), "Ship the journal", "Agents can be undone", new DateOnly(2026, 12, 1), [], DateTimeOffset.UtcNow);
        using (ChangeContext.Begin(ChangeActor.Person, "adding"))
        {
            await goals.SaveAsync(kept, kept.Version, Token);
        }

        var made = Goal.Restore(new GoalId(Guid.NewGuid()), "Made by the agent", null, null, [], DateTimeOffset.UtcNow);
        var agent = await AgentAsync("goals", async () =>
        {
            await goals.DeleteAsync(kept.Id, Token);
            await goals.SaveAsync(made, made.Version, Token);
        });
        Assert.Null(await goals.GetAsync(kept.Id, Token));

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        Assert.Equal(RestoreAction.Revert, Assert.Single(plan.Steps, step => step.Key.Id == kept.Id.ToString()).Action);
        Assert.Equal(RestoreAction.Tombstone, Assert.Single(plan.Steps, step => step.Key.Id == made.Id.ToString()).Action);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(2, outcome.Restored);
        Assert.Equal("Ship the journal", (await goals.GetAsync(kept.Id, Token))?.Title);
        Assert.Null(await goals.GetAsync(made.Id, Token));
    }

    [Fact]
    public async Task A_goal_revision_journalled_while_the_table_was_goals_goals_restores_into_work_goal()
    {
        // Local ADR 0097 §12: before Goals merged into Work the goals lived in goals_goals,
        // journalled by triggers stamped under journal:goals_goals. A revision those wrote
        // is still a step of its change set, and restoring it writes the goal into work_goal.
        var goals = new SqliteGoalRepository(_temp.Path);
        var kept = Goal.Restore(new GoalId(Guid.NewGuid()), "Ship the journal", "Agents can be undone", new DateOnly(2026, 12, 1), [], DateTimeOffset.UtcNow);
        using (ChangeContext.Begin(ChangeActor.Person, "adding"))
        {
            await goals.SaveAsync(kept, kept.Version, Token);
        }

        var agent = await AgentAsync("update_goal", async () =>
        {
            var held = (await goals.GetAsync(kept.Id, Token))!;
            var renamed = Assert.IsType<Ok<Goal>>(held.Rename("Renamed by the agent").Value).Value;
            Assert.True(await goals.SaveAsync(renamed, held.Version, Token));
        });

        // The file as a build before the merge left it: the table, its triggers and its
        // stamps under the old names, the revisions as they were.
        await RawAsync($"""
            ALTER TABLE work_goal RENAME TO goals_goals;
            DROP TRIGGER work_goal_journal_insert;
            DROP TRIGGER work_goal_journal_insert_unknown;
            DROP TRIGGER work_goal_journal_update;
            DROP TRIGGER work_goal_journal_update_unknown;
            {SqliteJournal.Triggers("goals_goals", "goal", ["id", "document", "created_at", "updated_at"])}
            DELETE FROM schema_stamps WHERE owner IN ('work_goal', 'journal:work_goal');
            INSERT INTO schema_stamps VALUES ('goals_goals', 'a build before the merge'), ('journal:goals_goals', 'a build before the merge');
            """);

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        var step = Assert.Single(plan.Steps);
        Assert.Equal("goal", step.Key.Kind);
        Assert.Equal(RestoreAction.Revert, step.Action);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal("Ship the journal", (await goals.GetAsync(kept.Id, Token))?.Title);
        // The restore wrote into work_goal: the old table, kept unread, still holds the agent's rename.
        Assert.Contains("Renamed by the agent", await RawTextAsync($"SELECT document FROM goals_goals WHERE id = '{kept.Id}'"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_impediment_revision_journalled_while_the_table_was_goals_impediments_restores_into_work_impediment()
    {
        // Local ADR 0097 §12: before Goals merged into Work the impediments lived in
        // goals_impediments, journalled by triggers stamped under journal:goals_impediments.
        // A revision those wrote is still a step of its change set, and restoring it writes
        // the impediment into work_impediment.
        var impediments = new SqliteImpedimentRepository(_temp.Path);
        var raised = Impediment.Restore(Guid.NewGuid(), "Waiting on review", null, null, null, null, [], [], DateTimeOffset.UtcNow, new DateOnly(2026, 11, 24));
        using (ChangeContext.Begin(ChangeActor.Person, "raising"))
        {
            await impediments.SaveAsync(raised, Token);
        }

        var agent = await AgentAsync("update_impediment", async () =>
        {
            var held = (await impediments.GetAsync(raised.Id, Token))!;
            held.Rename("Renamed by the agent");
            await impediments.SaveAsync(held, Token);
        });

        // The file as a build before the merge left it: the table, its triggers and its
        // stamps under the old names, the revisions as they were.
        await RawAsync($"""
            ALTER TABLE work_impediment RENAME TO goals_impediments;
            DROP TRIGGER work_impediment_journal_insert;
            DROP TRIGGER work_impediment_journal_insert_unknown;
            DROP TRIGGER work_impediment_journal_update;
            DROP TRIGGER work_impediment_journal_update_unknown;
            {SqliteJournal.Triggers("goals_impediments", "impediment", ["id", "document", "created_at", "updated_at"])}
            DELETE FROM schema_stamps WHERE owner IN ('work_impediment', 'journal:work_impediment');
            INSERT INTO schema_stamps VALUES ('goals_impediments', 'a build before the merge'), ('journal:goals_impediments', 'a build before the merge');
            """);

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        var step = Assert.Single(plan.Steps);
        Assert.Equal("impediment", step.Key.Kind);
        Assert.Equal(RestoreAction.Revert, step.Action);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal("Waiting on review", (await impediments.GetAsync(raised.Id, Token))?.Title);
        // The restore wrote into work_impediment: the old table, kept unread, still holds the agent's rename.
        Assert.Contains("Renamed by the agent", await RawTextAsync($"SELECT document FROM goals_impediments WHERE id = '{raised.Id}'"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plan_revision_journalled_under_the_kind_before_the_Work_merge_restores_into_the_renamed_table()
    {
        // Local ADR 0085 §4: a plan revision journalled before Tasks and Roadmap Planning
        // merged into Work carries the kind roadmap-plan. It is still a step of its change
        // set, and restoring it writes the plan back into work_plan.
        var plans = new SqliteRoadmapPlanRepository(_temp.Path);
        var before = RoadmapPlan.Empty();
        before.AddItem("Kept by the person", PlannedWindow.Of(new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9)));
        using (ChangeContext.Begin(ChangeActor.Person, "planning"))
        {
            await plans.SaveAsync(before, Token);
        }

        var agent = await AgentAsync("planning", async () =>
        {
            var held = await plans.LoadAsync(Token);
            held.AddItem("Added by the agent", PlannedWindow.Of(new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 6)));
            await plans.SaveAsync(held, Token);
        });
        Assert.Equal(2, (await plans.LoadAsync(Token)).Items.Count);
        // The person's revision and the agent's, both as an older build stored them.
        Assert.Equal(2, await RelabelRevisionsAsync(PlanKind, LegacyPlanKind));

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        var step = Assert.Single(plan.Steps);
        Assert.Equal(LegacyPlanKind, step.Key.Kind);
        Assert.Equal(RestoreAction.Revert, step.Action);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal("Kept by the person", Assert.Single((await plans.LoadAsync(Token)).Items).Title);
    }

    [Fact]
    public async Task A_restore_that_writes_nothing_records_no_change_set_and_leaves_the_original_standing()
    {
        var edited = await AddAsync("Edited since", string.Empty);
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(edited);
            held.Rename("Edited since (agent)");
            await _tasks.SaveAsync(held, Token);
        });
        await PersonEditAsync(edited, "Edited since (mine)");

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Null(outcome.RestoreChangeSetId);
        Assert.Equal(0, outcome.Restored);
        Assert.Null((await _restore.PlanAsync(agent.Id, Token))!.UndoneBy);
        Assert.DoesNotContain(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Label == "Restore of agent run");
    }

    [Fact]
    public async Task A_change_set_restored_once_is_not_restored_again()
    {
        var task = await AddAsync("Once", string.Empty);
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Once (agent)");
            await _tasks.SaveAsync(held, Token);
        });
        await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _restore.RestoreAsync(agent.Id, NoOverrides, Token));
    }

    [Fact]
    public async Task A_task_whose_row_is_gone_is_a_conflict_written_back_when_restored_anyway()
    {
        var task = await AddAsync("Purged later", "Body.");
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Purged later (agent)");
            await _tasks.SaveAsync(held, Token);
        });

        await using (var raw = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_tasks.DatabasePath};Pooling=False"))
        {
            await raw.OpenAsync(Token);
            await using var command = raw.CreateCommand();
            command.CommandText = "DELETE FROM tasks WHERE id = $id;";
            command.Parameters.AddWithValue("$id", task.Id.ToString());
            await command.ExecuteNonQueryAsync(Token);
        }

        Assert.True(Assert.Single((await _restore.PlanAsync(agent.Id, Token))!.Steps).Conflict);

        var outcome = await _restore.RestoreAsync(agent.Id, new HashSet<DocumentKey> { new("task", task.Id.ToString()) }, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal("Purged later", (await ReloadAsync(task)).Title);
    }

    [Fact]
    public async Task An_impediment_gets_its_prior_document_back_stamped_later()
    {
        var impediments = new SqliteImpedimentRepository(_temp.Path);
        var raised = Impediment.Restore(Guid.NewGuid(), "Waiting on review", null, null, null, null, [], [], DateTimeOffset.UtcNow, new DateOnly(2026, 11, 24));
        using (ChangeContext.Begin(ChangeActor.Person, "raising"))
        {
            await impediments.SaveAsync(raised, Token);
        }

        var before = (await impediments.ReadAsync(raised.Id, Token))!;
        var agent = await AgentAsync("update_impediment", async () =>
        {
            var held = (await impediments.GetAsync(raised.Id, Token))!;
            held.Rename("Waiting on review (agent)");
            await impediments.SaveAsync(held, Token);
        });
        var changed = (await impediments.ReadAsync(raised.Id, Token))!;
        Assert.NotEqual(before.Content, changed.Content);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        var restored = (await impediments.ReadAsync(raised.Id, Token))!;
        Assert.Equal(before.Content, restored.Content);
        Assert.True(restored.UpdatedAt > changed.UpdatedAt);
    }

    [Fact]
    public async Task A_roadmap_plan_gets_its_prior_document_back_stamped_later()
    {
        var plans = new SqliteRoadmapPlanRepository(_temp.Path);
        var planned = RoadmapPlan.Empty();
        planned.AddItem("Ship sync", PlannedWindow.Of(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 9)));
        using (ChangeContext.Begin(ChangeActor.Person, "planning"))
        {
            await plans.SaveAsync(planned, Token);
        }

        var before = (await plans.ReadAsync(Token))!;
        var agent = await AgentAsync("import_plan", async () =>
        {
            var held = await plans.LoadAsync(Token);
            held.AddItem("Added by the agent", PlannedWindow.Of(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 19)));
            await plans.SaveAsync(held, Token);
        });
        var changed = (await plans.ReadAsync(Token))!;
        Assert.NotEqual(before.Content, changed.Content);

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        var step = Assert.Single(plan.Steps);
        Assert.Equal(new DocumentKey("work-plan", SqliteRoadmapPlanRepository.PlanRowId), step.Key);
        Assert.Equal(RestoreAction.Revert, step.Action);
        Assert.False(step.Conflict);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((1, 0, 0), (outcome.Restored, outcome.Kept, outcome.Failed));
        var restored = (await plans.ReadAsync(Token))!;
        Assert.Equal(before.Content, restored.Content);
        Assert.True(restored.UpdatedAt > changed.UpdatedAt, "A restore is a later save, never a rewind.");
        Assert.Equal(["Ship sync"], (await plans.LoadAsync(Token)).Items.Select(item => item.Title));
    }

    [Fact]
    public async Task A_roadmap_plan_changed_since_is_a_conflict_kept_as_it_is()
    {
        var plans = new SqliteRoadmapPlanRepository(_temp.Path);
        using (ChangeContext.Begin(ChangeActor.Person, "planning"))
        {
            await plans.SaveAsync(RoadmapPlan.Empty(), Token);
        }

        var agent = await AgentAsync("import_plan", async () =>
        {
            var held = await plans.LoadAsync(Token);
            held.AddItem("Added by the agent", PlannedWindow.Of(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 19)));
            await plans.SaveAsync(held, Token);
        });
        using (ChangeContext.Begin(ChangeActor.Person, "planning again"))
        {
            var held = await plans.LoadAsync(Token);
            held.AddItem("Mine", PlannedWindow.Of(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 29)));
            await plans.SaveAsync(held, Token);
        }

        var mine = (await plans.ReadAsync(Token))!;
        Assert.True(Assert.Single((await _restore.PlanAsync(agent.Id, Token))!.Steps).Conflict);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((0, 1, 0), (outcome.Restored, outcome.Kept, outcome.Failed));
        Assert.Null(outcome.RestoreChangeSetId);
        Assert.Equal(mine.Content, (await plans.ReadAsync(Token))!.Content);
    }

    /// <summary>The check passed but the conditional write landed no row: the row moved
    /// off the held stamp in between, so it is a conflict, kept — the same as a task saved
    /// in between — and never a failure.</summary>
    [Fact]
    public async Task A_document_write_that_lands_no_row_is_kept_not_failed()
    {
        var plans = new SqliteRoadmapPlanRepository(_temp.Path);
        var agent = await PlanEditedByAgentAsync(plans);
        var changed = (await plans.ReadAsync(Token))!;
        await RawAsync("CREATE TRIGGER test_swallow_plan_writes BEFORE UPDATE ON work_plan BEGIN SELECT RAISE(IGNORE); END;");

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((0, 1, 0), (outcome.Restored, outcome.Kept, outcome.Failed));
        Assert.Null(outcome.RestoreChangeSetId);
        Assert.Equal(changed.Content, (await plans.ReadAsync(Token))!.Content);
        Assert.Null((await _restore.PlanAsync(agent.Id, Token))!.UndoneBy);
    }

    /// <summary>A write that throws is a failure too, and the documents beside it are
    /// still restored and recorded.</summary>
    [Fact]
    public async Task A_write_that_throws_counts_as_failed_and_the_rest_are_still_restored()
    {
        var plans = new SqliteRoadmapPlanRepository(_temp.Path);
        var task = await AddAsync("Plan the trip", string.Empty);
        using (ChangeContext.Begin(ChangeActor.Person, "planning"))
        {
            await plans.SaveAsync(RoadmapPlan.Empty(), Token);
        }

        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Plan the trip (agent)");
            await _tasks.SaveAsync(held, Token);

            var plan = await plans.LoadAsync(Token);
            plan.AddItem("Added by the agent", PlannedWindow.Of(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 19)));
            await plans.SaveAsync(plan, Token);
        });
        await RawAsync("CREATE TRIGGER test_refuse_plan_writes BEFORE UPDATE ON work_plan BEGIN SELECT RAISE(ABORT, 'refused by the test'); END;");

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((1, 0, 1), (outcome.Restored, outcome.Kept, outcome.Failed));
        Assert.NotNull(outcome.RestoreChangeSetId);
        Assert.Equal("Plan the trip", (await ReloadAsync(task)).Title);
        Assert.Equal(outcome.RestoreChangeSetId, (await _restore.PlanAsync(agent.Id, Token))!.UndoneBy);
    }

    /// <summary>A task saved by somebody else between the check and the write is a
    /// conflict, kept — never a failure.</summary>
    [Fact]
    public async Task A_task_saved_between_the_check_and_the_write_is_kept_not_failed()
    {
        var task = await AddAsync("Raced", string.Empty);
        var agent = await AgentAsync("agent run", async () =>
        {
            var held = await ReloadAsync(task);
            held.Rename("Raced (agent)");
            await _tasks.SaveAsync(held, Token);
        });
        var restore = new SqliteChangeRestore(_temp.Path, JournalledKinds.All(new StaleOnSave(_tasks)));

        var outcome = await restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((0, 1, 0), (outcome.Restored, outcome.Kept, outcome.Failed));
        Assert.Equal("Raced (agent)", (await ReloadAsync(task)).Title);
    }

    [Fact]
    public async Task A_change_set_the_journal_does_not_hold_has_no_plan()
    {
        Assert.Null(await _restore.PlanAsync(Guid.NewGuid(), Token));
    }

    private async Task<TaskItem> AddAsync(string title, string content)
    {
        var task = new TaskItem(title, content, EntryType.Task);
        using (ChangeContext.Begin(ChangeActor.Person, "adding"))
        {
            await _tasks.SaveAsync(task, Token);
        }

        return task;
    }

    private static async Task<ChangeSet> AgentAsync(string label, Func<Task> writes)
    {
        var agent = ChangeSet.Start(ChangeActor.Agent, label) with { Caller = "claude-code", SessionId = "session-1" };
        using (ChangeContext.Enter(agent))
        {
            await writes();
        }

        return agent;
    }

    private async Task PersonEditAsync(TaskItem task, string title)
    {
        using (ChangeContext.Begin(ChangeActor.Person, "editing"))
        {
            var held = await ReloadAsync(task);
            held.Rename(title);
            await _tasks.SaveAsync(held, Token);
        }
    }

    /// <summary>What the roadmap plan is journalled under, and what a build before
    /// Tasks and Roadmap Planning merged into Work called it (local ADR 0085 §4).</summary>
    private const string PlanKind = "work-plan";

    private const string LegacyPlanKind = "roadmap-plan";

    /// <summary>Rewrites every revision journalled under <paramref name="kind"/> to
    /// <paramref name="olderKind"/>, as an older build stored it; answers how many.</summary>
    private async Task<int> RelabelRevisionsAsync(string kind, string olderKind)
    {
        await using var connection = await SqliteJournal.OpenAsync(_tasks.DatabasePath, Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE revisions SET document_kind = $older WHERE document_kind = $kind;";
        command.Parameters.AddWithValue("$older", olderKind);
        command.Parameters.AddWithValue("$kind", kind);
        return await command.ExecuteNonQueryAsync(Token);
    }

    private async Task<TaskItem> ReloadAsync(TaskItem task) =>
        await _tasks.GetAsync(task.Id, Token) ?? throw new InvalidOperationException($"Task {task.Id} is not live.");

    private async Task<TaskItem> StoredAsync(Guid id)
    {
        return await _tasks.GetIncludingDeletedAsync(id, Token)
            ?? throw new InvalidOperationException($"Task {id} has no row.");
    }

    private static async Task<ChangeSet> PlanEditedByAgentAsync(SqliteRoadmapPlanRepository plans)
    {
        using (ChangeContext.Begin(ChangeActor.Person, "planning"))
        {
            await plans.SaveAsync(RoadmapPlan.Empty(), Token);
        }

        return await AgentAsync("import_plan", async () =>
        {
            var held = await plans.LoadAsync(Token);
            held.AddItem("Added by the agent", PlannedWindow.Of(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 19)));
            await plans.SaveAsync(held, Token);
        });
    }

    /// <summary>Runs <paramref name="sql"/> on the database outside every repository, the
    /// way a fault the restore cannot foresee would reach it.</summary>
    private async Task<string> RawTextAsync(string sql)
    {
        await using var raw = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_tasks.DatabasePath};Pooling=False");
        await raw.OpenAsync(Token);
        await using var command = raw.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private async Task RawAsync(string sql)
    {
        await using var raw = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_tasks.DatabasePath};Pooling=False");
        await raw.OpenAsync(Token);
        await using var command = raw.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>A task store somebody else always saves first: every save is refused as
    /// stale, as one landing between the restore's check and its write would be.</summary>
    // Differs from InMemoryTaskRepository: refuses every save as stale and reads through to the real store.
    private sealed class StaleOnSave(ITaskRepository inner) : ITaskRepository
    {
        public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default) =>
            Task.FromException(new StaleTaskWriteException(task.Id));

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
            inner.GetIncludingDeletedAsync(id, cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) => inner.ListAsync(cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
            inner.ListChangedSinceAsync(since, cancellationToken);
    }

    public void Dispose() => _temp.Dispose();
}
