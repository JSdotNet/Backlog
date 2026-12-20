using Backlog.Modules.Factory.Adapters.Gates;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Gates;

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
}
