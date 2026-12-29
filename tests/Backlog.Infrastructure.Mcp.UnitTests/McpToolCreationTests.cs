using Backlog.Modules.Devbook;
using Backlog.Modules.Events;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

using ModelContextProtocol.Server;

namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>
/// The SDK's own reading of these tool classes.
/// <para>
/// Everything else here tests what a tool answers once it has been called. This
/// tests that it can be registered at all — the schema the SDK builds from a
/// method's parameters is built by reflection at startup, so a return type or a
/// parameter shape it will not take is a failure the host meets on its first
/// <c>tools/list</c> and no unit test about behaviour would ever see.
/// </para>
/// <para>
/// <c>McpServerTool.Create</c> rather than <c>WithTools&lt;T&gt;()</c> because
/// the latter lives in the hosting package, which this library deliberately does
/// not reference. It is the same call <c>WithTools</c> makes.
/// </para>
/// </summary>
public class McpToolCreationTests
{
    /// <summary>
    /// The tools that only read, named. Everything else this library publishes
    /// writes.
    /// <para>
    /// Pinned as a list rather than derived from the attributes, which would make
    /// the assertion below agree with whatever the attribute happens to say. This
    /// is the statement the attributes are checked against, and the point of it is
    /// that turning a read into a write has to be done here as well as there.
    /// </para>
    /// </summary>
    private static readonly string[] ReadOnly =
    [
        ListEntries.Tool.Name,
        GetPlanItems.Tool.Name,
        FindItem.Tool.Name,
        ReadItem.Tool.Name,
        ListItemDevbookReferences.Tool.Name,
        ChangeTools.ListChangeSets,
        GetPlannedWork.Tool.Name,
        GetRoadmap.Tool.Name,
        ListContexts.Tool.Name,
        ListChapters.Tool.Name,
        ReadChapter.Tool.Name,
        ListAnnotations.Tool.Name,
        ListBrainReviews.Tool.Name,
        GetDecisionState.Tool.Name,
        ListSyncDirections.Tool.Name,
        ListNotes.Tool.Name,
        SessionTools.ListSessions,
        SurfaceTools.ListRuns,
        SurfaceTools.GetRun,
        UsageTools.ListRunUsage,
        ListInboxItems.Tool.Name,
        ReadInboxItem.Tool.Name,
        ListGoalsForAgent.Tool.Name,
        GrantTools.ListAgentRequests,
        ReadIterations.Tool.Name,
        SessionRequestTools.ListSessionRequests,
        SessionRequestTools.ListDeliveries,
        NeedsYouTools.ListNeedsYou,
        AgentLimitTools.GetAgentLimits,
        DigestTools.ListDigest,
        ListRepositories.Tool.Name
    ];

    /// <summary>The writers that destroy: <c>delete_goal</c> removes a goal and what it holds,
    /// <c>revoke_agent</c> cuts an agent off for good, and <c>clear_notifications</c> settles
    /// notifications no later call reopens, and <c>devbook_remove_resolved_notes</c> takes resolved
    /// notes off every panel. Every other writer adds or replaces.</summary>
    private static readonly string[] Destructive =
    [
        DeleteGoalForAgent.Tool.Name,
        GrantTools.RevokeAgent,
        ClearTools.ClearNotifications,
        RemoveResolvedNotes.Tool.Name
    ];

    /// <summary>
    /// Every tool builds, under the name the catalog claims, and reaches the wire
    /// saying honestly whether it writes.
    /// <para>
    /// This asserted <c>ReadOnlyHint == true</c> for every tool once, which was a
    /// true statement about a read-only assembly and stopped being one twice over
    /// in the same week — <c>resolve_annotation</c> and the tracker operations
    /// arrived independently, each the first write its own author had seen. It is
    /// a per-tool expectation now rather than a check the writers are excused
    /// from: the hint is what a client shows a person before it runs something, so
    /// a write claiming to be a read is worse than an unstated hint, and a write
    /// quietly flattened into one more read is how that happens. Every writer is
    /// held to <c>DestructiveHint == false</c> besides, but the one in
    /// <see cref="Destructive"/>, the deletes and the bulk clear.
    /// </para>
    /// <para>
    /// Naming the readers rather than the writers is deliberate. A tool added
    /// later is a write until somebody says otherwise, which is the safe way round
    /// for an assertion whose whole job is to catch the one nobody thought about.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_tool_builds_under_its_name_and_says_honestly_whether_it_writes()
    {
        var built = Tools().ToList();

        Assert.Equal([.. BacklogMcpTools.ToolNames.Order()], [.. built.Select(tool => tool.ProtocolTool.Name).Order()]);

        foreach (var tool in built)
        {
            var annotations = tool.ProtocolTool.Annotations;

            if (ReadOnly.Contains(tool.ProtocolTool.Name, StringComparer.Ordinal))
            {
                Assert.True(
                    annotations?.ReadOnlyHint,
                    $"{tool.ProtocolTool.Name} does not reach the wire as read-only.");
            }
            else
            {
                Assert.NotEqual(true, annotations?.ReadOnlyHint);

                Assert.Equal(
                    Destructive.Contains(tool.ProtocolTool.Name, StringComparer.Ordinal),
                    annotations?.DestructiveHint);
            }

            Assert.False(
                string.IsNullOrWhiteSpace(tool.ProtocolTool.Description),
                $"{tool.ProtocolTool.Name} reaches the wire with no description.");
        }
    }

    /// <summary>The list above is the whole catalog split in two, so a tool added
    /// to neither half is a tool nobody said anything about.
    /// <para>
    /// The writers span two areas and arrived from two directions —
    /// <c>resolve_annotation</c> against the devbook's private notes, the four
    /// tracker operations against the backlog — which is the case this assertion
    /// is for. Each author saw their own as the assembly's first write, and a
    /// split derived from the attributes would have agreed with both of them
    /// separately and with neither of them together.
    /// </para></summary>
    [Fact]
    public void Every_published_tool_is_on_one_side_of_the_read_write_line()
    {
        Assert.All(ReadOnly, name => Assert.Contains(name, BacklogMcpTools.ToolNames));

        var writers = BacklogMcpTools.ToolNames.Except(ReadOnly, StringComparer.Ordinal).Order();

        Assert.Equal(
            [
                AddKnowledgeEventForAgent.Tool.Name,
                NeedsYouTools.AnswerQuestion,
                ArchiveInboxItem.Tool.Name,
                NotificationTools.Ask,
                AttachToGoalForAgent.Tool.Name,
                CaptureNote.Tool.Name,
                CaptureToInbox.Tool.Name,
                LoopTools.CheckIn,
                SessionRequestTools.ClaimDelivery,
                SessionRequestTools.ClaimSessionRequest,
                ClearTools.ClearNotifications,
                NotificationTools.Close,
                CommentOnItem.Tool.Name,
                CreateGoalForAgent.Tool.Name,
                CreateItem.Tool.Name,
                DeleteGoalForAgent.Tool.Name,
                DetachFromGoalForAgent.Tool.Name,
                PostNote.Tool.Name,
                RemoveResolvedNotes.Tool.Name,
                ResolveNote.Tool.Name,
                SetDecisionState.Tool.Name,
                GrantTools.EditAgentScopes,
                SurfaceTools.FinishRun,
                NotificationTools.GetAnswer,
                GrantTools.GrantAgent,
                ImportPlanForAgent.Tool.Name,
                LinkChange.Tool.Name,
                LinkSession.Tool.Name,
                LinkToImpediment.Tool.Name,
                SessionRequestTools.MarkDelivery,
                SessionRequestTools.MarkSessionRequest,
                NotificationTools.Notify,
                SurfaceTools.OpenDashboard,
                WindowTools.OpenWindow,
                ChangeTools.ProposeRestore,
                RaiseImpedimentForAgent.Tool.Name,
                DigestTools.RecordDigest,
                SurfaceTools.RecordPrompt,
                ScheduleTools.ReportScheduleRun,
                AccessTools.RequestAccess,
                ResolveAnnotation.Tool.Name,
                AgentLimitTools.ResumeRepository,
                GrantTools.RevokeAgent,
                SetItemBlocked.Tool.Name,
                SetItemDevbookReferences.Tool.Name,
                QueueControlTools.SetDispatchPaused,
                SetImpedimentState.Tool.Name,
                AgentLimitTools.SetKillSwitch,
                SurfaceTools.SetRunContext,
                SurfaceTools.StartRun,
                StartEntrySession.Tool.Name,
                TransitionItem.Tool.Name,
                UnlinkFromImpediment.Tool.Name,
                UpdateGoal.Tool.Name,
                SurfaceTools.UpdateStage
            ],
            [.. writers]);
    }

    /// <summary>
    /// Every write takes the caller's <c>sessionId</c> (local ADR 0086 §8), so it can join the
    /// session's change set: the change-set filter reads the argument by name, and a write
    /// that does not declare it is filed under its caller alone. Over every writer the catalog
    /// publishes, so the next one added is held to it too. <c>mark_session_request</c> and
    /// <c>start_run</c> take one with their own meaning, which the filter reads as it is.
    /// </summary>
    [Fact]
    public void Every_write_tool_takes_the_caller_s_session_id()
    {
        var missing = Tools()
            .Where(tool => !ReadOnly.Contains(tool.ProtocolTool.Name, StringComparer.Ordinal))
            .Where(tool => !Properties(tool.ProtocolTool.InputSchema).Contains("sessionId"))
            .Select(tool => tool.ProtocolTool.Name)
            .Order()
            .ToList();

        Assert.Empty(missing);
    }

    /// <summary>
    /// The input schema is the arguments a session has to supply, and nothing
    /// else. A <see cref="CancellationToken"/> is bound by the SDK and must not
    /// appear as a parameter a model is invited to fill in.
    /// </summary>
    [Fact]
    public void The_schemas_ask_for_the_arguments_and_not_the_cancellation_token()
    {
        var schemas = Tools().ToDictionary(
            tool => tool.ProtocolTool.Name,
            tool => Properties(tool.ProtocolTool.InputSchema));

        Assert.Equal(["repository", "status", "includeBody"], schemas["list_entries"]);
        Assert.Equal(["repository"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_entries")));
        Assert.Equal(["planId", "status", "includeBody"], schemas["get_plan_items"]);
        Assert.Equal(["planId"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "get_plan_items")));

        // Every selector and every filter is advertised, because a model has to
        // be told a narrowing exists to use it — and find_item's whole contract
        // is that the caller picks one of the three rather than the tool picking
        // for them.
        Assert.Equal(
            ["id", "repoId", "externalId", "title", "status", "repository", "tag"],
            schemas["find_item"]);
        Assert.Equal(["id"], schemas["read_item"]);
        Assert.Equal(["sessionId", "caller", "since", "until", "limit"], schemas["list_change_sets"]);
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_change_sets")));
        Assert.Equal(["changeSetId", "sessionId"], schemas["propose_restore"]);
        Assert.Equal(["changeSetId"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "propose_restore")));
        Assert.Equal(["id", "status", "sessionId", "expectedUpdatedAt"], schemas["transition"]);
        Assert.Equal(["id", "blocked", "sessionId", "expectedUpdatedAt"], schemas["set_blocked"]);
        Assert.Equal(["title", "holdsBack", "pullRequests", "planTags", "note", "sessionId"], schemas["raise_impediment"]);
        Assert.Equal(["id", "state", "with", "sessionId"], schemas["set_impediment_state"]);
        Assert.Equal(["id", "planTag", "taskId", "repository", "number", "sessionId"], schemas["link_to_impediment"]);
        Assert.Equal(["id", "planTag", "taskId", "repository", "number", "sessionId"], schemas["unlink_from_impediment"]);
        Assert.Equal(["id"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "link_to_impediment")));
        Assert.Equal(["id"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "unlink_from_impediment")));
        Assert.Empty(schemas["list_goals"]);

        // Without a length the person's own setting applies, so nothing is required.
        Assert.Equal(["length"], schemas["read_iterations"]);
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "read_iterations")));
        Assert.Equal(["title", "dueDate", "outcome", "sessionId"], schemas["create_goal"]);
        Assert.Equal(["id", "title", "outcome", "dueDate", "sessionId"], schemas["update_goal"]);
        Assert.Equal(["id"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "update_goal")));
        Assert.Equal(["goalId", "planTag", "taskId", "repository", "number", "moveFromOtherGoal", "sessionId"], schemas["attach_to_goal"]);
        Assert.Equal(["goalId", "planTag", "taskId", "repository", "number", "sessionId"], schemas["detach_from_goal"]);

        // "Exactly one of plan, task or pull request" is no `required` list either, for the
        // reason find_item gives: only the goal is required.
        Assert.Equal(["goalId"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "attach_to_goal")));
        Assert.Equal(["goalId"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "detach_from_goal")));
        Assert.Equal(["id", "sessionId"], schemas["delete_goal"]);
        // images last, after the server parameter the schema leaves out (local ADR 0039 §8).
        Assert.Equal(["title", "summary", "body", "severity", "sessionId", "images"], schemas["notify"]);
        Assert.Equal(
            ["title", "choices", "allowMultiple", "openAnswer", "placeholder", "summary", "body", "severity", "sessionId", "toolUseId", "questions", "kind", "images"],
            schemas["ask"]);
        Assert.Equal(["id", "sessionId", "waitSeconds"], schemas["get_answer"]);
        Assert.Equal(["id", "reason", "sessionId", "answers"], schemas["close"]);
        // Every argument has a default: the cutoff is seven days, and questions stay out.
        Assert.Equal(["olderThanDays", "includeQuestions", "reason", "sessionId"], schemas["clear_notifications"]);
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "clear_notifications")));

        // A session hook relaying its question passes questions instead of a title (local ADR 0094 §8),
        // so ask requires neither at the schema level; the tool refuses a call with neither.
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "ask")));
        Assert.Equal(["id"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "get_answer")));
        Assert.Equal(["id", "text", "sessionId", "expectedUpdatedAt"], schemas["comment"]);
        Assert.Equal(["id", "repository", "externalId", "sessionId", "expectedUpdatedAt"], schemas["link_change"]);
        Assert.Equal(["id", "repository", "sessionId", "expectedUpdatedAt"], schemas["link_session"]);
        Assert.Equal(["rawText", "repository", "sessionId"], schemas["create_item"]);
        Assert.Equal(["rawText", "repository", "sessionId"], schemas["import_plan"]);
        Assert.Equal(["rawText"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "import_plan")));
        Assert.Equal(["id", "repository", "references", "sessionId", "expectedUpdatedAt"], schemas["set_devbook_references"]);
        Assert.Equal(
            ["title", "series", "start", "end", "online", "venue", "link", "whatToLearn", "ticket", "costAmount", "costCurrency", "sessionId"],
            schemas["add_knowledge_event"]);
        Assert.Equal(["title"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "add_knowledge_event")));
        Assert.Equal(["id", "repository"], schemas["list_devbook_references"]);
        Assert.Empty(schemas["list_repositories"]);

        // find_item requires none of its arguments at the schema level, on
        // purpose: "exactly one of these three" is not something a JSON schema
        // `required` list can say, and marking any one of them required would
        // rule out the other two.
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "find_item")));

        Assert.Equal(["repository"], schemas["get_planned_work"]);
        Assert.Equal(["repository"], schemas["get_roadmap"]);
        Assert.Equal(["repository"], schemas["devbook_list_contexts"]);
        Assert.Equal(["repository"], schemas["devbook_list_chapters"]);
        Assert.Equal(["repository", "chapterPath", "review"], schemas["devbook_read_chapter"]);
        Assert.Equal(["repository", "chapterPath"], schemas["list_annotations"]);
        Assert.Equal(["repository", "note", "sessionId"], schemas["resolve_annotation"]);
        Assert.Equal(["title", "body", "sessionId"], schemas["capture_note"]);
        Assert.Equal(["on"], schemas["list_brain_reviews"]);
        Assert.Equal(["title"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "capture_note")));

        // devbook.decision@1's arguments and nothing else: who decided and when are
        // the host's, so neither by nor at is a parameter a caller could fill in.
        Assert.Equal(["repository", "subject"], schemas["devbook_get_state"]);
        Assert.Equal(["repository", "subject", "state", "sessionId"], schemas["devbook_set_state"]);
        Assert.DoesNotContain("devbook_approve", schemas.Keys);
        Assert.DoesNotContain("devbook_accept", schemas.Keys);

        // The units are optional: without them the tool answers the stated entries.
        Assert.Equal(["repository", "units"], schemas["list_sync_directions"]);
        Assert.Equal(["repository"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_sync_directions")));

        // The note operations' arguments: by and at are the host's here too, and
        // the contract carries no branch.
        Assert.Equal(["repository", "address"], schemas["devbook_list_notes"]);
        Assert.Equal(["repository", "address", "body", "kind", "replyTo", "sessionId"], schemas["devbook_post_note"]);
        Assert.Equal(["repository", "address", "body"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "devbook_post_note")));
        Assert.Equal(["repository", "id", "sessionId"], schemas["devbook_resolve_note"]);
        Assert.Equal(["repository", "address", "sessionId"], schemas["devbook_remove_resolved_notes"]);
        Assert.All(
            [GetDecisionState.Tool.Name, SetDecisionState.Tool.Name],
            name =>
            {
                var tool = Tools().Single(candidate => candidate.ProtocolTool.Name == name);
                var subject = tool.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("subject");

                Assert.Equal(["kind", "name", "path", "pullRequest"], Properties(subject));
                // Every argument but the optional session id (local ADR 0086 §8).
                Assert.Equal(schemas[name].Where(argument => argument != "sessionId"), Required(tool));
            });

        // Optional, and optional means absent from `required` rather than absent
        // from the schema: a model has to be told the narrowing exists to use it.
        Assert.Equal(["repository"], schemas["list_sessions"]);
        Assert.DoesNotContain("repository", Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_sessions")));

        // The surface is addressed by worktree rather than by repository, so
        // every operation but one opens with it. open_dashboard is the one: there
        // is a single application and it is either showing the pane or it is not,
        // which is why its schema asks for nothing but the caller's session id.
        Assert.Equal(["sessionId"], schemas["open_dashboard"]);
        Assert.Equal(["worktree", "skillId", "title", "stages", "changeKind", "sessionId", "trigger", "schedule", "repo", "configuration", "version", "entryId", "level"], schemas["start_run"]);
        Assert.Equal(["worktree", "runId", "prompt", "kind", "label", "sessionId"], schemas["record_prompt"]);
        Assert.Equal(
            ["worktree", "runId", "changeKind", "approval", "approvalNote", "model", "runContext", "sessionId"],
            schemas["set_run_context"]);
        Assert.Equal(
            ["worktree", "runId", "stageIndex", "status", "output", "links", "scenarios", "monitoring", "execution", "evidence", "sessionId"],
            schemas["update_stage"]);
        Assert.Equal(["worktree", "runId", "status", "summary", "verdicts", "quality", "sessionId"], schemas["finish_run"]);
        Assert.Equal(["worktree"], schemas["list_runs"]);
        Assert.Equal(["worktree", "runId"], schemas["get_run"]);

        // The dispatcher tools take a request id and a dispatcher, never a brief
        // (local ADR 0094 §4).
        Assert.Equal(["id", "dispatcher", "sessionId"], schemas["claim_session_request"]);
        Assert.Equal(["id", "outcome", "dispatcher", "sessionId"], schemas["mark_session_request"]);
        Assert.Equal(["id", "outcome", "dispatcher"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "mark_session_request")));
        Assert.Equal(["state"], schemas["list_session_requests"]);
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_session_requests")));

        // The surface and where to show it are required; the query keys of local ADR
        // 0098 §9 are each optional, and advertised so a model knows they exist.
        Assert.Equal(["surface", "target", "plan", "entry", "event", "chapter", "tab", "scope", "sessionId"], schemas["open_window"]);
        Assert.Equal(["surface", "target"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "open_window")));
        Assert.Equal(["scopes", "folder", "sessionId"], schemas["request_access"]);
        Assert.Equal(["scopes"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "request_access")));
        // The granting tools name a request or a grant by its id, and the scopes where they change any.
        Assert.Empty(schemas["list_agent_requests"]);
        Assert.Equal(["requestId", "scopes", "sessionId"], schemas["grant_agent"]);
        Assert.Equal(["requestId"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "grant_agent")));
        Assert.Equal(["grantId", "scopes", "sessionId"], schemas["edit_agent_scopes"]);
        Assert.Equal(["grantId", "scopes"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "edit_agent_scopes")));
        Assert.Equal(["grantId", "sessionId"], schemas["revoke_agent"]);
        // The delivery tools take a delivery id and a dispatcher, never a message (local ADR 0094 §9).
        Assert.Equal(["id", "dispatcher", "sessionId"], schemas["claim_delivery"]);
        Assert.Equal(["id", "outcome", "dispatcher", "sessionId"], schemas["mark_delivery"]);
        Assert.Equal(["state"], schemas["list_deliveries"]);
        Assert.Empty(Required(Tools().Single(tool => tool.ProtocolTool.Name == "list_deliveries")));

        // A scheduled run's report: its two ids and its event are required, the rest optional (local ADR 0094 §11).
        Assert.Equal(["scheduleId", "sessionId", "event", "title", "repository", "cron", "verdict", "needsYou", "heldBy"], schemas["report_schedule_run"]);
        Assert.Equal(["scheduleId", "sessionId", "event"], Required(Tools().Single(tool => tool.ProtocolTool.Name == "report_schedule_run")));
    }

    /// <summary>
    /// Every tool of the composed catalog, built the way <c>WithTools</c> builds it.
    /// <para>
    /// The SDK reads a tool's schema and annotations from its method, never from the target,
    /// so each target is an uninitialized instance of its class. That keeps this test free of
    /// every context's port doubles: those live with the context's own tool tests, in
    /// <c>Backlog.Modules.&lt;Context&gt;.Adapters.UnitTests</c> (local ADR 0085 §5).
    /// </para>
    /// </summary>
    private static IEnumerable<McpServerTool> Tools()
    {
        foreach (var group in BacklogMcpTools.Groups)
        {
            var target = RuntimeHelpers.GetUninitializedObject(group.ToolType);

            foreach (var method in group.ToolType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>() is null) continue;

                yield return McpServerTool.Create(method, target);
            }
        }
    }

    private static IReadOnlyList<string> Required(McpServerTool tool) =>
        tool.ProtocolTool.InputSchema.TryGetProperty("required", out var required)
            ? [.. required.EnumerateArray().Select(name => name.GetString() ?? string.Empty)]
            : [];

    private static IReadOnlyList<string> Properties(JsonElement schema) =>
        schema.TryGetProperty("properties", out var properties)
            ? [.. properties.EnumerateObject().Select(property => property.Name)]
            : [];
}
