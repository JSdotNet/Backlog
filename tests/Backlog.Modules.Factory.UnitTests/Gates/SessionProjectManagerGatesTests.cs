using Backlog.Modules.Factory.Gates;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Tests;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Gates;

/// <summary>
/// The session a project manager's gate decision is held to (local ADR 0094 §26): what it runs on,
/// read from the session inventory, and whether it worked on the run it judges.
/// </summary>
public sealed class SessionProjectManagerGatesTests
{
    private const string Repository = "JSdotNet/Example";
    private const string Worktree = @"D:\Repos\Example";
    private static readonly DateTimeOffset Noon = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_names_what_the_project_managers_session_runs_on_and_that_it_did_not_build_the_run()
    {
        var read = await ReadAsync(["builder-1"], "claude-opus-5-5");

        Assert.Equal(new ProjectManagerSession("anthropic", "claude-opus-5-5", WorkedOnRun: false), read);
    }

    /// <summary>A run may name the session by its transcript's id or the desktop app's.</summary>
    [Theory]
    [InlineData("pm-1")]
    [InlineData("local_pm")]
    public async Task A_session_that_worked_on_the_run_is_told_by_either_of_its_ids(string recorded) =>
        Assert.True((await ReadAsync(["builder-1", recorded], "claude-opus-5-5"))!.WorkedOnRun);

    [Fact]
    public async Task A_run_that_names_no_session_leaves_the_independence_unknown() =>
        Assert.Null((await ReadAsync([], "claude-opus-5-5"))!.WorkedOnRun);

    [Fact]
    public async Task A_session_that_used_several_models_names_none() =>
        Assert.Null((await ReadAsync(["builder-1"], "claude-opus-5-5", "claude-haiku-5-5"))!.Model);

    [Fact]
    public async Task With_no_project_manager_checked_in_there_is_no_session() =>
        Assert.Null(await ReadAsync(["builder-1"], checkedIn: false, "claude-opus-5-5"));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public async Task A_gate_is_held_only_for_a_project_manager_that_decides_gates(bool answersQuestions, bool decidesGates, bool held)
    {
        var clock = new FakeTimeProvider(Noon);
        var loops = new InMemoryLoopRegister(clock);
        await loops.CheckInAsync(
            new LoopCheckIn("pm-1", LoopKind.ProjectManager, LoopActivity.Working, 5, LoopHeldWork.None, Noon)
            {
                Repository = Repository,
                AnswersQuestions = answersQuestions,
                DecidesGates = decidesGates,
            },
            Ct);
        var gates = new SessionProjectManagerGates(() => new LoopRegisterProjectManagerPresence(loops, clock), () => null, surface: null);

        Assert.Equal(held ? TimeSpan.FromMinutes(5) : null, await gates.TickForAsync(Repository, Ct));
    }

    /// <summary>A dispatcher in Claude Desktop reports the desktop app's session id; the run names
    /// the session by its transcript's id.</summary>
    [Fact]
    public async Task An_entry_request_reported_with_the_desktop_session_id_answers_the_runs_approval()
    {
        var requests = new InMemorySessionRequestStore();
        requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repository, Worktree, Noon) with { SessionId = "local_entry", State = SessionRequestState.Linked });
        var gates = Gates(requests, ["transcript-entry"], Session("transcript-entry", "local_entry"));

        var approval = await gates.ApprovalOfAsync(Repository, Worktree, "run-1", null, Noon.AddMinutes(5), Ct);

        Assert.Equal(new RunQueueApproval("entry", Noon), approval);
    }

    [Fact]
    public async Task A_plan_request_reported_with_the_desktop_session_id_answers_its_childs_approval()
    {
        var entry = Guid.NewGuid();
        var requests = new InMemorySessionRequestStore();
        requests.Add(SessionRequests.ForPlan("+orchestrator-pm-roles", Repository, Worktree, Noon) with { SessionId = "local_plan", State = SessionRequestState.Linked });
        var gates = Gates(requests, ["child-1"], Session("transcript-plan", "local_plan"), new TaggedEntries(entry, "+orchestrator-pm-roles"));

        var approval = await gates.ApprovalOfAsync(Repository, Worktree, "run-1", entry, Noon.AddMinutes(5), Ct);

        Assert.Equal(new RunQueueApproval("plan +orchestrator-pm-roles", Noon), approval);
    }

    private static SessionProjectManagerGates Gates(InMemorySessionRequestStore requests, string[] runSessions, AgentSession known, TaskHandlersDouble? entries = null)
    {
        var run = new DeliveryRun("run-1", "backlog", Worktree, "Example", "machine", "PC", "flow-code", "A run", "in_progress", null, [], Noon, Noon, [], null, null, [], [])
        {
            SessionIds = runSessions,
        };
        var sessions = new FakeAgentSessionSource(new AgentSessionCatalog([known], [], 1));
        var scopes = entries is null ? null : entries.RegisterIn(new ServiceCollection()).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        return new SessionProjectManagerGates(() => null, () => requests, new FakeDeliverySurfaceLifecycle(run: run), scopes, () => sessions);
    }

    private static AgentSession Session(string id, string desktopId) =>
        new(id, AgentSessionKind.Claude, "machine", "PC", id, Worktree, null, null, Noon, Noon, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        {
            DesktopSessionId = desktopId,
        };

    private static Task<ProjectManagerSession?> ReadAsync(string[] runSessions, params string[] models) => ReadAsync(runSessions, checkedIn: true, models);

    private static async Task<ProjectManagerSession?> ReadAsync(string[] runSessions, bool checkedIn, params string[] models)
    {
        var clock = new FakeTimeProvider(Noon);
        var loops = new InMemoryLoopRegister(clock);
        if (checkedIn)
        {
            await loops.CheckInAsync(new LoopCheckIn("pm-1", LoopKind.ProjectManager, LoopActivity.Working, 5, LoopHeldWork.None, Noon) { Repository = Repository }, Ct);
        }

        var session = new AgentSession("pm-1", AgentSessionKind.Claude, "machine", "PC", "Project manager", Worktree, null, null, Noon, Noon, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        {
            DesktopSessionId = "local_pm",
            ModelUsage = [.. models.Select(model => new AgentModelUsage(model, 1, 1, 0, 0))],
        };
        var run = new DeliveryRun("run-1", "backlog", Worktree, "Example", "machine", "PC", "flow-code", "A run", "in_progress", null, [], Noon, Noon, [], null, null, [], [])
        {
            SessionIds = runSessions,
        };
        var presence = new LoopRegisterProjectManagerPresence(loops, clock);
        var sessions = new FakeAgentSessionSource(new AgentSessionCatalog([session], [], 1));
        var gates = new SessionProjectManagerGates(() => presence, () => null, new FakeDeliverySurfaceLifecycle(run: run), sessions: () => sessions);

        return await gates.SessionForAsync(Repository, Worktree, "run-1", Ct);
    }

    /// <summary>Work's entries as the gates read them: one entry carrying a plan tag; nothing
    /// else is asked of them.</summary>
    // Differs from RecordingTaskItems: its entries carry no tags, and the gates read an entry's plan tag.
    private sealed class TaggedEntries(Guid id, string planTag) : TaskHandlersDouble
    {
        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskView>>(
                [new TaskView(id, "An entry", string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Draft, null, [planTag], 0, 0, 0, [])]);

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
