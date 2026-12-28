using Backlog.Modules.Devbook;
using Backlog.Modules.Events;
using System.ComponentModel;
using System.Reflection;

using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Changes;

using ModelContextProtocol.Server;

namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>
/// The catalog the hosts gate on, and the attributes it claims to describe.
/// <para>
/// The catalog is a second statement of what the classes below it say, which is
/// the sort of thing that drifts silently — a tool renamed in an attribute and
/// not in the table would be a tool the filter never hides. So the table is
/// checked against the attributes rather than trusted.
/// </para>
/// </summary>
public class BacklogMcpToolsTests
{
    [Fact]
    public void The_published_tools_are_the_ones_the_items_name()
    {
        // A set, not a sequence: each module's adapters ship their own groups (local ADR
        // 0085 §8), and the order the channel composes them in is not part of the contract.
        string[] published =
            [
                "list_entries",
                "get_plan_items",
                "find_item",
                "read_item",
                "transition",
                "set_blocked",
                "comment",
                "link_change",
                "link_session",
                "create_item",
                "import_plan",
                "set_devbook_references",
                "list_devbook_references",

                // The change journal's two agent tools (local ADR 0086 §10), beside the
                // tracker's: read the change sets, propose a restore the person confirms.
                "list_change_sets",
                "propose_restore",

                // The planned work, and get_roadmap, its name before Tasks and Roadmap
                // Planning merged into Work, kept as an alias (local ADR 0085 §4).
                "get_planned_work",
                "get_roadmap",
                "devbook_list_contexts",
                "devbook_list_chapters",
                "devbook_read_chapter",
                "list_annotations",
                "resolve_annotation",
                "capture_note",
                "list_brain_reviews",

                // devbook.decision@1's operations bar approve and accept, which
                // are the person's in the app (local ADR 0093 §18) — two on state,
                // three on notes — and Backlog's own bulk removal of resolved notes,
                // beside the devbook tools and behind the same key.
                "devbook_get_state",
                "devbook_set_state",
                "devbook_list_notes",
                "devbook_post_note",
                "devbook_resolve_note",
                "devbook_remove_resolved_notes",

                // The sync direction map the sweeps read, behind the same key.
                "list_sync_directions",

                "list_sessions",

                // The delivery surface's eight, in the order the engine's
                // capability lists them. Spelled out here rather than deferred to
                // DeliverySurfaceOperations.All, which is what the catalog itself
                // uses: a test that asserted the catalog equals the constant the
                // catalog is built from would assert nothing.
                "open_dashboard",
                "start_run",
                "record_prompt",
                "set_run_context",
                "update_stage",
                "finish_run",
                "list_runs",
                "get_run",

                // The measured usage of every run, beside the surface rather than on it.
                "list_run_usage",

                // A scheduled run's report (local ADR 0094 §11).
                "report_schedule_run",

                // Work's impediments: raise, move, link and unlink what they hold back (local ADR 0097).
                "raise_impediment",
                "set_impediment_state",
                "link_to_impediment",
                "unlink_from_impediment",

                // Work's goals: read them and their iterations, set, edit, attach, detach,
                // delete (local ADR 0097).
                "list_goals",
                "read_iterations",
                "create_goal",
                "update_goal",
                "attach_to_goal",
                "detach_from_goal",
                "delete_goal",

                // The dispatcher tools of the session request queue (local ADR 0094 §4).
                "claim_session_request",
                "mark_session_request",
                "list_session_requests",

                // The Manager's answer deliveries, beside them (local ADR 0094 §9).
                "claim_delivery",
                "mark_delivery",
                "list_deliveries",

                // The herdr mods' pause and resume of the queue, their Start session action
                // and their read and answer of the questions waiting on the person (local ADR
                // 0093 §11).
                "set_dispatch_paused",
                "start_session",
                "list_needs_you",
                "answer_question",

                // Backlog's limits on the orchestrating agents and the person's kill switch
                // and Resume, under the same grant (local ADR 0094 §18–§20).
                "get_agent_limits",
                "set_kill_switch",
                "resume_repository",

                // The loop sessions' two-way check-in (local ADR 0094 §12).
                "check_in",

                // The project managers' digest: record a step of the tick, read it back (local ADR 0094 §16).
                "record_digest",
                "list_digest",

                // Notifications' four (local ADR 0039).
                "notify",
                "ask",
                "get_answer",
                "close",

                // The person's request to clear older notifications, behind the same key.
                "clear_notifications",

                // The Inbox's captures: list, read, archive once filed, and capture an action (local ADR 0100).
                "list_inbox_items",
                "read_inbox_item",
                "archive_inbox_item",
                "capture_to_inbox",

                // Events: add a knowledge event as the pane's Add does (local ADR 0101).
                "add_knowledge_event",

                // Backlog's repositories, for the herdr New session view (local ADR 0093 §11).
                "list_repositories",

                // The surface windows (local ADR 0098 §10).
                "open_window",

                // An agent asking the person for more (local ADR 0093 §12).
                "request_access",

                // A granter agent granting other agents (local ADR 0093 §12).
                "list_agent_requests",
                "grant_agent",
                "edit_agent_scopes",
                "revoke_agent"
            ];

        Assert.Equal(published.Order(StringComparer.Ordinal), BacklogMcpTools.ToolNames.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// One check per group, each group behind the flag of the area it belongs to
    /// (local ADR 0093 §7) — or behind none, for an area no switch turns off: the
    /// backlog, the roadmap and the devbook are permanent.
    /// </summary>
    [Fact]
    public void Each_group_reads_the_feature_key_its_area_owns()
    {
        Assert.All(BacklogMcpTools.Work, group => Assert.Null(group.FeatureKey));
        Assert.All(BacklogMcpTools.Tracker, group => Assert.Null(group.FeatureKey));
        Assert.All(BacklogMcpTools.Roadmap, group => Assert.Null(group.FeatureKey));
        Assert.All(BacklogMcpTools.Devbook, group => Assert.Null(group.FeatureKey));
        Assert.All(DevbookMcpTools.Decisions, group => Assert.Null(group.FeatureKey));
        Assert.All(DevbookMcpTools.SyncDirections, group => Assert.Null(group.FeatureKey));
        Assert.Equal(SessionFeatures.Sessions, BacklogMcpTools.Sessions.FeatureKey);
        Assert.All(BacklogMcpTools.Surface, group => Assert.Equal(SessionFeatures.Sessions, group.FeatureKey));
        Assert.All(BacklogMcpTools.Digest, group => Assert.Equal(SessionFeatures.Sessions, group.FeatureKey));
        Assert.Equal(SessionFeatures.Sessions, BacklogMcpTools.Usage.FeatureKey);
        Assert.Equal(SessionFeatures.Sessions, BacklogMcpTools.Schedules.FeatureKey);
        Assert.Equal(SessionFeatures.Sessions, BacklogMcpTools.Loops.FeatureKey);
        // Goals has no switch: its impediment and goal tools are always listed.
        Assert.All(BacklogMcpTools.Impediments, group => Assert.Null(group.FeatureKey));
        Assert.All(BacklogMcpTools.Goals, group => Assert.Null(group.FeatureKey));
        // The dispatcher tools have the queue's own key, off by default (local ADR 0094 §5).
        Assert.All(BacklogMcpTools.SessionRequests, group => Assert.Equal(SessionFeatures.SessionRequests, group.FeatureKey));
        Assert.All(SessionsMcpTools.AgentLimits, group => Assert.Equal(SessionFeatures.SessionRequests, group.FeatureKey));
        // The herdr mods' queue pause and Start session ride the queue's key; their questions
        // read and answer ride notifications' (local ADR 0093 §11).
        Assert.Equal(SessionFeatures.SessionRequests, SessionsMcpTools.QueueControl.FeatureKey);
        Assert.Equal(SessionFeatures.SessionRequests, WorkMcpTools.EntrySessions.FeatureKey);
        Assert.All(NotificationsMcpTools.NeedsYou, group => Assert.Equal(NotificationsFeatures.Notifications, group.FeatureKey));
        Assert.Equal(NotificationsFeatures.Notifications, NotificationsMcpTools.Clear.FeatureKey);
        Assert.All(BacklogMcpTools.Notifications, group => Assert.Equal(NotificationsFeatures.Notifications, group.FeatureKey));
        // The Inbox is always on: its flag is retired, so its tools carry no key.
        Assert.All(BacklogMcpTools.Inbox, group => Assert.Null(group.FeatureKey));
        // Events is withdrawn whole by its own key (local ADR 0101 §6).
        Assert.Equal(EventsFeatures.Events, BacklogMcpTools.Events.FeatureKey);
        // open_window has no flag (local ADR 0098 §10): a surface's own flag hides it in the catalog.
        Assert.Null(BacklogMcpTools.Windows.FeatureKey);
    }

    /// <summary>
    /// One key is read by several groups, and that is the decision rather than a
    /// duplicate to be cleaned up.
    /// <para>
    /// §7 asks for one check per group, not one group per key. Reading what agents
    /// left on this machine and recording what a flow is doing on it now are one
    /// area, drawn in one pane, behind one switch: somebody switching sessions off
    /// means "Backlog is not where I watch my agents work", which does not stop at
    /// the reads. The usage tool reads the same runs and sessions, apart from the
    /// surface so the flow driving a run is never handed its measured figures, and
    /// <c>check_in</c> rides the same key (local ADR 0094 §14).
    /// </para>
    /// <para>
    /// The groups of an area no switch turns off carry no key at all: the backlog,
    /// the roadmap and the devbook are permanent, Goals has no switch of its own
    /// (local ADR 0097 §9), the Inbox's flag is retired, and <c>open_window</c> is
    /// ungated (local ADR 0098 §10). The keys the groups name are four: sessions, the
    /// session request queue's <c>session-requests</c>, the notification tools'
    /// <c>notifications</c>, and the Events tool's <c>events</c>.
    /// </para>
    /// </summary>
    [Fact]
    public void Groups_share_a_key_only_where_they_are_one_area()
    {
        Assert.Equal<McpToolGroup>(
            [
                .. BacklogMcpTools.Work,
                .. BacklogMcpTools.Tracker,
                .. BacklogMcpTools.Roadmap,
                .. NotificationsMcpTools.Changes,
                .. BacklogMcpTools.Devbook,
                .. DevbookMcpTools.Decisions,
                .. DevbookMcpTools.SyncDirections,
                .. BacklogMcpTools.Brain,
                .. BacklogMcpTools.Impediments,
                .. BacklogMcpTools.Goals,
                .. BacklogMcpTools.Inbox,
                BacklogMcpTools.Repositories,
                BacklogMcpTools.Windows,
                AccessTools.Group,
                GrantTools.Group
            ],
            BacklogMcpTools.Groups.Where(group => group.FeatureKey is null));

        var byKey = BacklogMcpTools.Groups
            .Where(group => group.FeatureKey is not null)
            .GroupBy(group => group.FeatureKey!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        Assert.Equal(4, byKey.Count);

        Assert.Equal(
            [BacklogMcpTools.Sessions, .. BacklogMcpTools.Surface, BacklogMcpTools.Usage, BacklogMcpTools.Schedules, BacklogMcpTools.Loops, .. BacklogMcpTools.Digest],
            byKey[SessionFeatures.Sessions]);

        // The herdr mods' tools (local ADR 0093 §11) sit beside the area they act on, behind
        // its key: the queue's pause and an entry's Start session are the session queue, and
        // the questions waiting on the person are the notifications. Each is its own group
        // because its own scope, herdr:mods, and its own class.
        Assert.Equal(
            [WorkMcpTools.EntrySessions, .. BacklogMcpTools.SessionRequests, SessionsMcpTools.QueueControl, .. SessionsMcpTools.AgentLimits],
            byKey[SessionFeatures.SessionRequests]);
        Assert.Equal(
            [.. BacklogMcpTools.Notifications, .. NotificationsMcpTools.NeedsYou, NotificationsMcpTools.Clear],
            byKey[NotificationsFeatures.Notifications]);

        // Every other key is one group's. Named rather than asserted as "a few may
        // share", so adding another group to a key is a failing test that asks for
        // the reason to be written down here.
        Assert.All(
            byKey.Where(pair => pair.Key is not SessionFeatures.Sessions and not SessionFeatures.SessionRequests and not NotificationsFeatures.Notifications),
            pair => Assert.Single(pair.Value));

        // And two groups are two classes, which is what keeps the registration
        // from listing one class's tools twice.
        Assert.Equal(
            BacklogMcpTools.Groups.Count,
            BacklogMcpTools.Groups.Select(group => group.ToolType).Distinct().Count());
    }

    /// <summary>The table and the attributes are one statement. Every name the
    /// catalog claims is a name the SDK will actually publish, and every
    /// attributed method is in the catalog.</summary>
    [Fact]
    public void Every_group_lists_exactly_the_tools_its_class_is_attributed_with()
    {
        foreach (var group in BacklogMcpTools.Groups)
        {
            Assert.NotNull(group.ToolType.GetCustomAttribute<McpServerToolTypeAttribute>());

            var attributed = group.ToolType
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
                .Where(attribute => attribute is not null)
                .Select(attribute => attribute!.Name)
                .ToList();

            Assert.Equal([.. group.ToolNames.Order()], [.. attributed.Order()]);
        }
    }

    /// <summary>
    /// Every tool says what it is for and whether it writes, and every writer is
    /// honest about what repeating it costs.
    /// <para>
    /// This asserted <c>ReadOnly</c> of every tool once, which was true of a
    /// read-only assembly and stopped being true twice in the same week:
    /// <c>resolve_annotation</c> and the tracker operations arrived
    /// independently, each the first write its own author had seen. The writers
    /// are named here rather than matched by a pattern, so a sixth one has to be
    /// a deliberate edit to this list rather than something a rule quietly
    /// absorbs.
    /// </para>
    /// <para>
    /// <b>Idempotency is a fact about each tool, not a property of writing.</b>
    /// Resolving an already-resolved note is the state it is already in, and
    /// moving an entry to the status it already has saves nothing — both are safe
    /// to repeat. The four beside them are not, and say so:
    /// <c>TaskItem.AddProjectionRef</c> appends without looking, so a repeated
    /// <c>link_change</c> leaves two identical projections, a repeated
    /// <c>comment</c> leaves two dated lines, <c>create_item</c> creates a
    /// second entry, and <c>capture_note</c> writes a second Brain note, the
    /// writer taking the next free name rather than overwriting the first. A
    /// blanket "a write is idempotent" would be the kind of true-of-one-tool
    /// rule that invites a client to retry the ones it is false for. The surface's six split the same way and for reasons just as
    /// particular — the list below says which and why.
    /// </para>
    /// <para>
    /// One tool declares itself destructive, and it is the one delete here:
    /// <c>delete_goal</c> removes a goal and what it holds, which no later call brings
    /// back. <c>devbook_remove_resolved_notes</c> declares it too: it takes notes off every
    /// panel, though each is a tombstone a change-set restore brings back. Every other
    /// writer adds or replaces. The description is the other half: a
    /// model reads it to decide whether to call the tool at all, and a tool with no
    /// description is one that gets called for the wrong reason.
    /// </para>
    /// <para>
    /// The goal writes split on the same line as the rest: <c>create_goal</c> sets a
    /// second goal when repeated; <c>update_goal</c> writes the same fields again,
    /// attaching or detaching what is already so changes nothing, and a deleted goal
    /// stays deleted — those four are safe to repeat.
    /// </para>
    /// <para>
    /// The devbook state write is safe to repeat: <c>devbook_set_state</c> to
    /// draft on a draft leaves it as it was.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_tool_declares_what_it_does_and_is_described()
    {
        string[] writers =
        [
            ResolveAnnotation.Tool.Name,
            CaptureNote.Tool.Name,
            ArchiveInboxItem.Tool.Name,
            CaptureToInbox.Tool.Name,
            AddKnowledgeEventForAgent.Tool.Name,
            SetDecisionState.Tool.Name,
            PostNote.Tool.Name,
            ResolveNote.Tool.Name,
            RemoveResolvedNotes.Tool.Name,
            TransitionItem.Tool.Name,
            SetItemBlocked.Tool.Name,
            CommentOnItem.Tool.Name,
            LinkChange.Tool.Name,
            LinkSession.Tool.Name,
            CreateItem.Tool.Name,
            ImportPlanForAgent.Tool.Name,
            SetItemDevbookReferences.Tool.Name,
            SurfaceTools.OpenDashboard,
            SurfaceTools.StartRun,
            SurfaceTools.RecordPrompt,
            SurfaceTools.SetRunContext,
            SurfaceTools.UpdateStage,
            SurfaceTools.FinishRun,
            RaiseImpedimentForAgent.Tool.Name,
            SetImpedimentState.Tool.Name,
            LinkToImpediment.Tool.Name,
            UnlinkFromImpediment.Tool.Name,
            CreateGoalForAgent.Tool.Name,
            UpdateGoal.Tool.Name,
            AttachToGoalForAgent.Tool.Name,
            DetachFromGoalForAgent.Tool.Name,
            DeleteGoalForAgent.Tool.Name,
            SessionRequestTools.ClaimSessionRequest,
            SessionRequestTools.MarkSessionRequest,
            SessionRequestTools.ClaimDelivery,
            SessionRequestTools.MarkDelivery,
            ScheduleTools.ReportScheduleRun,
            NotificationTools.Notify,
            NotificationTools.Ask,
            NotificationTools.GetAnswer,
            NotificationTools.Close,
            ChangeTools.ProposeRestore,
            WindowTools.OpenWindow,
            AccessTools.RequestAccess,
            GrantTools.GrantAgent,
            GrantTools.EditAgentScopes,
            GrantTools.RevokeAgent,
            LoopTools.CheckIn,
            DigestTools.RecordDigest,
            NeedsYouTools.AnswerQuestion,
            ClearTools.ClearNotifications,
            StartEntrySession.Tool.Name,
            QueueControlTools.SetDispatchPaused,
            AgentLimitTools.SetKillSwitch,
            AgentLimitTools.ResumeRepository
        ];

        string[] destructive =
        [
            DeleteGoalForAgent.Tool.Name,
            GrantTools.RevokeAgent,
            ClearTools.ClearNotifications,
            RemoveResolvedNotes.Tool.Name
        ];

        // The writes a client may safely repeat, and which ones is not guessable
        // from the verb. On the surface: showing a pane that is already showing
        // changes nothing, start_run reattaches rather than starting a second
        // run, set_run_context overwrites the fields it is given, and finish_run
        // closes a run that is already closed to the same place. The two that are
        // not: record_prompt appends, and update_stage counts every transition to
        // done — a stage re-run after requested changes has to read as a second
        // pass rather than a retry of the first. delete_goal is not either: a
        // second delete is refused as work.goal_not_found. get_answer is still marked a
        // write, from when a poll recorded that the asking hook was waiting; it now only
        // reads, so it is safe to repeat.
        string[] repeatable =
        [
            ResolveAnnotation.Tool.Name,
            SetDecisionState.Tool.Name,
            ResolveNote.Tool.Name,
            // A second removal finds nothing resolved left and answers no ids.
            RemoveResolvedNotes.Tool.Name,
            TransitionItem.Tool.Name,
            SetItemBlocked.Tool.Name,
            LinkSession.Tool.Name,
            // The same document again matches every step it wrote and archives nothing new.
            ImportPlanForAgent.Tool.Name,
            SetItemDevbookReferences.Tool.Name,
            SurfaceTools.OpenDashboard,
            SurfaceTools.StartRun,
            SurfaceTools.SetRunContext,
            SurfaceTools.FinishRun,
            UpdateGoal.Tool.Name,
            AttachToGoalForAgent.Tool.Name,
            DetachFromGoalForAgent.Tool.Name,
            LinkToImpediment.Tool.Name,
            UnlinkFromImpediment.Tool.Name,
            NotificationTools.GetAnswer,
            LoopTools.CheckIn,
            // Pausing a paused queue, or resuming a running one, changes nothing.
            QueueControlTools.SetDispatchPaused,
            // Setting the kill switch to what it is, or resuming a repository again, changes
            // nothing but the resume time.
            AgentLimitTools.SetKillSwitch,
            AgentLimitTools.ResumeRepository,
            // Clearing again finds nothing older still open, so it settles nothing new.
            ClearTools.ClearNotifications
        ];

        var seen = new List<string>();

        foreach (var group in BacklogMcpTools.Groups)
        {
            foreach (var method in group.ToolType.GetMethods())
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>() is not { } tool) continue;

                var writes = writers.Contains(tool.Name, StringComparer.Ordinal);

                Assert.Equal(!writes, tool.ReadOnly);

                Assert.False(
                    string.IsNullOrWhiteSpace(method.GetCustomAttribute<DescriptionAttribute>()?.Description),
                    $"{tool.Name} has no description for a model to read.");

                if (!writes) continue;

                seen.Add(tool.Name!);

                // Destructive is only asked of the writers, because the
                // attribute's own default is true when nobody sets it — the
                // protocol's default for a tool that has not said. A read-only
                // tool never reaches the wire with the hint at all (the SDK omits
                // it), so reading the attribute for one would be asserting against
                // a default rather than against a claim anybody made.
                Assert.Equal(destructive.Contains(tool.Name, StringComparer.Ordinal), tool.Destructive);

                Assert.Equal(repeatable.Contains(tool.Name, StringComparer.Ordinal), tool.Idempotent);
            }
        }

        // Both directions: every named writer was found, and nothing else
        // declared itself one.
        Assert.Equal([.. writers.Order()], [.. seen.Order()]);
    }

    /// <summary>
    /// The tools that can reach GitHub say so, and the tools that cannot say
    /// that.
    /// <para>
    /// <c>OpenWorld</c> is contract metadata a client acts on, so it has to
    /// describe what the tool does rather than what the group would like to be
    /// true of it. The two devbook tools that resolve a devbook folder can meet
    /// a repository whose devbook is read from a branch snapshot (local ADR
    /// 0089 §3): <c>devbook_read_chapter</c> fetches the named file through
    /// <c>PrepareContentAsync</c> and <c>devbook_list_contexts</c> asks the
    /// auto-fetch to make sure the branch has been indexed. The two Devbook
    /// reference tools resolve what an entry points at the same way — a page the
    /// database does not hold is read through <c>PrepareContentAsync</c>, which
    /// fetches it for a branch snapshot. <c>list_goals</c> answers each goal's progress,
    /// which reads the state of every pull request it counts from GitHub, and
    /// <c>read_iterations</c> reads the same pull requests for its goals, its finished
    /// items and what its impediments hold back. Every other tool here
    /// reads this machine and nothing else — the SQLite backlog, the roadmap
    /// store, the annotation store, the session files — and the replicated
    /// session source "reads a store and never the network".
    /// </para>
    /// <para>
    /// Pinned rather than derived, deliberately: the point of the assertion is
    /// that changing what a tool reaches for makes somebody change what it claims.
    /// </para>
    /// </summary>
    [Fact]
    public void Only_the_tools_that_can_reach_github_are_declared_open_world()
    {
        string[] openWorld =
        [
            ListContexts.Tool.Name,
            ListChapters.Tool.Name,
            ReadChapter.Tool.Name,
            SetItemDevbookReferences.Tool.Name,
            ListItemDevbookReferences.Tool.Name,
            ListGoalsForAgent.Tool.Name,
            ReadIterations.Tool.Name
        ];

        foreach (var group in BacklogMcpTools.Groups)
        {
            foreach (var method in group.ToolType.GetMethods())
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>() is not { } tool) continue;

                Assert.Equal(openWorld.Contains(tool.Name, StringComparer.Ordinal), tool.OpenWorld);
            }
        }
    }

    /// <summary>
    /// The exposure predicate both host filters read. A group whose feature is
    /// off is absent from <c>tools/list</c> — not present and refusing — which is
    /// what feature enablement asks of every switchable capability.
    /// </summary>
    [Fact]
    public void A_group_whose_feature_is_off_is_not_exposed()
    {
        var features = Everything();

        Assert.All(BacklogMcpTools.ToolNames, name => Assert.True(BacklogMcpTools.IsExposed(name, features)));

        features.SetEnabled(SessionFeatures.Sessions, enabled: false);

        // Every group on the key goes, and they go together: the key names the area.
        var gated = BacklogMcpTools.Groups.Where(group => group.FeatureKey == SessionFeatures.Sessions).ToList();
        Assert.All(
            gated.SelectMany(group => group.ToolNames),
            name => Assert.False(BacklogMcpTools.IsExposed(name, features)));

        // And only the groups that read that key go.
        Assert.All(
            BacklogMcpTools.Groups.Except(gated).SelectMany(group => group.ToolNames),
            name => Assert.True(BacklogMcpTools.IsExposed(name, features)));
    }

    /// <summary>The backlog, the roadmap, the devbook and the Inbox are permanent:
    /// their groups carry no key, so no switch takes their tools out of the list.</summary>
    [Fact]
    public void The_permanent_areas_stay_listed_whatever_is_switched_off()
    {
        var features = Everything();
        foreach (var key in BacklogMcpTools.Groups.Select(group => group.FeatureKey).OfType<string>().Distinct())
        {
            features.SetEnabled(key, enabled: false);
        }

        Assert.All(
            BacklogMcpTools.WorkToolNames
                .Concat(BacklogMcpTools.TrackerToolNames)
                .Concat(BacklogMcpTools.Roadmap.SelectMany(group => group.ToolNames))
                .Concat(BacklogMcpTools.Devbook.SelectMany(group => group.ToolNames))
                .Concat(BacklogMcpTools.Inbox.SelectMany(group => group.ToolNames)),
            name => Assert.True(BacklogMcpTools.IsExposed(name, features)));
        Assert.Equal(
            [ListInboxItems.Tool.Name, ReadInboxItem.Tool.Name, ArchiveInboxItem.Tool.Name, CaptureToInbox.Tool.Name],
            BacklogMcpTools.Inbox.SelectMany(group => group.ToolNames));
    }

    /// <summary>
    /// The Events tool answers to the <c>events</c> key alone (local ADR 0101 §6): off, it is
    /// absent from <c>tools/list</c> and a call to it is refused as an unknown tool, in any
    /// case, while every other group stays; on, it is listed and callable again.
    /// </summary>
    [Fact]
    public void The_events_tool_follows_the_events_switch_and_nothing_else()
    {
        var features = Everything();

        features.SetEnabled(EventsFeatures.Events, enabled: false);

        Assert.False(BacklogMcpTools.IsExposed(AddKnowledgeEventForAgent.Tool.Name, features));
        Assert.False(BacklogMcpTools.IsCallable(AddKnowledgeEventForAgent.Tool.Name, features));
        Assert.False(BacklogMcpTools.IsCallable("ADD_KNOWLEDGE_EVENT", features));
        Assert.All(
            BacklogMcpTools.ToolNames.Where(name => name != AddKnowledgeEventForAgent.Tool.Name),
            name => Assert.True(BacklogMcpTools.IsExposed(name, features)));

        features.SetEnabled(EventsFeatures.Events, enabled: true);

        Assert.True(BacklogMcpTools.IsExposed(AddKnowledgeEventForAgent.Tool.Name, features));
        Assert.True(BacklogMcpTools.IsCallable(AddKnowledgeEventForAgent.Tool.Name, features));
    }

    /// <summary>
    /// Every tool that writes says how the pages showing what it changed hear of it
    /// (<see cref="McpRefreshMap"/>). Read off the attributes rather than off a list, so a new
    /// write tool fails here until somebody writes down which notice refreshes its pages — or
    /// that none does yet, and why.
    /// </summary>
    [Fact]
    public void Every_write_tool_names_the_notice_that_refreshes_its_pages()
    {
        var writes = BacklogMcpTools.Groups
            .SelectMany(group => group.ToolType.GetMethods())
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .Where(tool => tool is { ReadOnly: false })
            .Select(tool => tool!.Name!)
            .ToList();

        Assert.NotEmpty(writes);
        Assert.All(writes, name => Assert.True(
            McpRefreshMap.Notices.TryGetValue(name, out var notice) && !string.IsNullOrWhiteSpace(notice),
            $"{name} writes, and the refresh map does not say which notice refreshes its pages."));

        // And nothing else: a read in the map, or a tool renamed away, is an entry nobody reads.
        Assert.Equal([.. writes.Order()], [.. McpRefreshMap.Notices.Keys.Order()]);
    }

    /// <summary>The surface's run writes do not refresh the Sessions pane yet: its list is read
    /// on request (<c>.devbook/domain/sessions/features.md#re-read-on-request</c>), and making it
    /// live is a change of its own. The map says so rather than leaving them out.</summary>
    [Fact]
    public void The_surface_run_writes_are_declared_as_not_refreshed_yet()
    {
        Assert.All(
            [SurfaceTools.StartRun, SurfaceTools.RecordPrompt, SurfaceTools.SetRunContext, SurfaceTools.UpdateStage, SurfaceTools.FinishRun],
            name => Assert.Equal(McpRefreshMap.SessionsNotRefreshedYet, McpRefreshMap.Notices[name]));
        Assert.Equal(McpRefreshMap.EventsPaneChanged, McpRefreshMap.Notices[AddKnowledgeEventForAgent.Tool.Name]);
    }

    /// <summary>A name this library does not publish is left alone: a host may
    /// map other tools onto the same server, and a filter that hid everything it
    /// did not recognise would take them with it.</summary>
    [Fact]
    public void A_tool_this_library_does_not_publish_is_left_alone()
    {
        var features = Everything();

        features.SetEnabled(SessionFeatures.Sessions, enabled: false);

        Assert.True(BacklogMcpTools.IsExposed("somebody_elses_tool", features));
        Assert.True(BacklogMcpTools.IsCallable("somebody_elses_tool", features));
    }

    /// <summary>
    /// The call path recognises this library's own names whatever case they
    /// arrive in, and refuses one whose group is off.
    /// <para>
    /// <see cref="BacklogMcpTools.IsExposed"/> answers <c>true</c> for a name it
    /// does not recognise, which is what keeps another host's tools on the same
    /// server. Matched ordinally, <c>list_SESSIONS</c> is such a name — so a
    /// dispatcher that ever routed it to <c>list_sessions</c> would be routing a
    /// call the gate had waved through as somebody else's. The list filter keeps
    /// the ordinal comparison, because a published name is exact.
    /// </para>
    /// </summary>
    [Fact]
    public void The_call_path_refuses_this_librarys_own_names_in_any_case()
    {
        var features = Everything();

        features.SetEnabled(SessionFeatures.Sessions, enabled: false);

        var shouted = SessionTools.ListSessions.ToUpperInvariant();
        var mixed = char.ToUpperInvariant(SessionTools.ListSessions[0]) + SessionTools.ListSessions[1..];

        Assert.False(BacklogMcpTools.IsCallable(SessionTools.ListSessions, features));
        Assert.False(BacklogMcpTools.IsCallable(shouted, features));
        Assert.False(BacklogMcpTools.IsCallable(mixed, features));

        // The list filter is unchanged: those spellings are not names this
        // library publishes, and publishing is exact.
        Assert.True(BacklogMcpTools.IsExposed(shouted, features));
        Assert.True(BacklogMcpTools.IsExposed(mixed, features));

        // And with the group on, the call path allows them again — this is a
        // gate, not a second refusal of its own.
        features.SetEnabled(SessionFeatures.Sessions, enabled: true);

        Assert.True(BacklogMcpTools.IsCallable(shouted, features));
    }

    // --- across every context's groups ----------------------------------------------------
    // These read the whole composed catalog, so they stay here when each context's own tool
    // tests live in its adapters' test project (local ADR 0085 §5).

    /// <summary>
    /// No delete tool, and no route to one.
    /// <para>
    /// Enforced rather than merely true today. A session that has misunderstood an
    /// instruction can undo a status change, a comment and a link by asking for
    /// the opposite; a deleted entry is gone from every device the moment the
    /// tombstone replicates, and no sequence of tool calls brings it back.
    /// </para>
    /// <para>
    /// Asserted two ways because neither is enough on its own: the catalog
    /// publishes no name that could be a delete, and calling every tool in the
    /// assembly reaches no <c>DeleteAsync</c> — which is what Work's
    /// <c>FakeTaskItems</c> throws on, so any tool that ever grew one
    /// would fail its own tests rather than this one.
    /// </para>
    /// <para>
    /// One delete is named, and it is not an entry's: <c>delete_goal</c> removes a goal
    /// and leaves every task, plan and pull request it held as it was (local ADR 0097 §2).
    /// It is excepted by name, on <see cref="DeleteGoalForAgent"/> alone, so a second delete
    /// anywhere still fails here and has to be argued for in this list.
    /// <c>archive_inbox_item</c> is the other name excepted: it archives an Inbox capture, which stays
    /// restorable, and is never a backlog entry's archive.
    /// <c>devbook_remove_resolved_notes</c> is the third, and it is no entry's either: it removes
    /// only review notes already marked resolved, each a tombstone, and the removal joins the
    /// caller's change set, so a restore brings every one back (local ADR 0086 §7).
    /// </para>
    /// </summary>
    [Fact]
    public void No_tool_in_the_catalog_is_a_delete()
    {
        Assert.DoesNotContain(
            BacklogMcpTools.ToolNames.Where(name =>
                name != DeleteGoalForAgent.Tool.Name && name != ArchiveInboxItem.Tool.Name && name != RemoveResolvedNotes.Tool.Name),
            name => name.Contains("delete", StringComparison.OrdinalIgnoreCase)
                || name.Contains("remove", StringComparison.OrdinalIgnoreCase)
                || name.Contains("archive", StringComparison.OrdinalIgnoreCase));

        // And no method on any tool class names it either, which is the half a
        // renamed tool would slip past.
        var sources = BacklogMcpTools.Groups
            .Select(group => group.ToolType)
            .Distinct()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => !(method.DeclaringType == typeof(DeleteGoalForAgent.Tool) && method.Name == nameof(DeleteGoalForAgent.Tool.DeleteAsync)))
            .Select(method => method.Name);

        Assert.DoesNotContain(sources, name => name.Contains("Delete", StringComparison.Ordinal));
    }

    /// <summary>The whole group behind no key: the backlog is permanent, so no
    /// switch takes the operations out of the list.</summary>
    [Fact]
    public void Every_tracker_tool_is_always_listed()
    {
        Assert.All(BacklogMcpTools.Tracker, group => Assert.Null(group.FeatureKey));

        var features = new FakeAppFeatureSettings([.. BacklogMcpTools.Groups.Select(group => group.FeatureKey).OfType<string>().Distinct(StringComparer.Ordinal)]);
        foreach (var key in BacklogMcpTools.Groups.Select(group => group.FeatureKey).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            features.SetEnabled(key, enabled: false);
        }

        Assert.All(BacklogMcpTools.TrackerToolNames, name => Assert.True(BacklogMcpTools.IsExposed(name, features)));
    }

    /// <summary>No tool restores directly (local ADR 0086 §10): no served tool class is handed
    /// the restore port, so none can reach it.</summary>
    [Fact]
    public void No_tool_class_takes_the_restore_port()
    {
        var takers = BacklogMcpTools.Groups
            .Select(group => group.ToolType)
            .Distinct()
            .Where(type => type.GetConstructors().SelectMany(constructor => constructor.GetParameters()).Any(parameter => parameter.ParameterType == typeof(IChangeRestore)))
            .ToList();

        Assert.Empty(takers);
    }

    [Fact]
    public void The_notification_tools_follow_the_notifications_switch_alone()
    {
        var features = Everything();

        features.SetEnabled(NotificationsFeatures.Notifications, enabled: false);

        McpToolGroup[] notifications = [.. BacklogMcpTools.Notifications, .. NotificationsMcpTools.NeedsYou, NotificationsMcpTools.Clear];

        Assert.All(notifications.SelectMany(group => group.ToolNames), name => Assert.False(BacklogMcpTools.IsExposed(name, features)));
        Assert.All(
            BacklogMcpTools.Groups.Where(group => !notifications.Contains(group)).SelectMany(group => group.ToolNames),
            name => Assert.True(BacklogMcpTools.IsExposed(name, features)));
    }

    /// <summary>Every key the catalog names, all on. Built from the catalog so a
    /// new group cannot be added without this knowing about it — the fake throws
    /// for a key it has never heard of, the way the real store does.</summary>
    private static FakeAppFeatureSettings Everything() =>
        new([.. BacklogMcpTools.Groups.Select(group => group.FeatureKey).OfType<string>()]);
}
