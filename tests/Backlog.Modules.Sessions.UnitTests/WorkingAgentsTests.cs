namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// Which agents work on the delivery runs under way: a session counts on the capacity
/// reading's terms (<c>.devbook/domain/sessions/domain.md#capacity-reading</c>), for the runs
/// it drives.
/// </summary>
public sealed class WorkingAgentsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private const string Folder = @"D:\Repos\Backlog";

    private static AgentSession Session(string id, AgentSessionState state = AgentSessionState.Running, HerdrAgentState? herdr = null, string folder = Folder) =>
        new(id, AgentSessionKind.Claude, "env", "This PC", "A session", folder, "owner/repo", "main", Now.AddHours(-1), Now, state, null, AgentSessionOrigin.Local)
        {
            Herdr = herdr is { } said ? new HerdrAgent("t1", said) : null
        };

    private static DeliveryRun Run(string id, string status, double updatedHoursAgo, params string[] sessionIds) =>
        new(
            id, "backlog", DeliveryRunWorktrees.KeyOf(Folder)!, "Backlog", "env", "This PC", "flow-code", id, status, null, [],
            Now.AddHours(-updatedHoursAgo - 0.5), Now.AddHours(-updatedHoursAgo), [], null, null, [], [])
        {
            SessionIds = sessionIds
        };

    private static string[] On(DeliveryRun[] runs, params AgentSession[] sessions) =>
        [.. WorkingAgents.On(runs, sessions).Select(session => session.Id)];

    [Theory]
    [InlineData(AgentSessionState.Running, null, true)]
    [InlineData(AgentSessionState.Stalled, null, true)]
    [InlineData(AgentSessionState.Waiting, null, false)]
    [InlineData(AgentSessionState.Finished, null, false)]
    [InlineData(AgentSessionState.Running, HerdrAgentState.Working, true)]
    [InlineData(AgentSessionState.Running, HerdrAgentState.Idle, false)]
    [InlineData(AgentSessionState.Running, HerdrAgentState.Waiting, false)]
    [InlineData(AgentSessionState.Finished, HerdrAgentState.Working, false)]
    public void A_run_under_way_counts_its_session_only_while_that_session_works(AgentSessionState state, HerdrAgentState? herdr, bool counted) =>
        Assert.Equal(counted ? ["a"] : [], On([Run("r", "in_progress", 0, "a")], Session("a", state, herdr)));

    [Fact]
    public void A_working_session_whose_run_ended_is_not_counted() =>
        Assert.Empty(On([Run("r", "done", 0, "a")], Session("a")));

    [Fact]
    public void A_session_that_left_a_run_open_and_started_another_counts_once() =>
        Assert.Equal(["a"], On([Run("left", "in_progress", 3, "a"), Run("now", "in_progress", 0, "a")], Session("a")));

    [Fact]
    public void A_run_picked_up_by_a_second_session_counts_the_one_that_works() =>
        Assert.Equal(["second"], On([Run("r", "in_progress", 0, "first", "second")], Session("first", AgentSessionState.Finished), Session("second")));

    [Fact]
    public void A_run_that_names_no_session_counts_the_one_working_in_its_folder_at_its_time()
    {
        Assert.Equal(["a"], On([Run("r", "in_progress", 0)], Session("a")));
        Assert.Empty(On([Run("old", "in_progress", 48)], Session("a")));
    }

    [Fact]
    public void A_session_whose_own_run_ended_is_not_counted_for_an_open_run_in_a_folder_above()
    {
        const string nested = Folder + @"\.claude\worktrees\x";
        var ended = Run("ended", "done", 0) with { Worktree = DeliveryRunWorktrees.KeyOf(nested)! };

        Assert.Empty(On([Run("left", "in_progress", 0), ended], Session("a", folder: nested)));
    }
}
