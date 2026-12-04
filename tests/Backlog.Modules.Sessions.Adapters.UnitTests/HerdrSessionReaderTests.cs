using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.Adapters.UnitTests;

/// <summary>
/// What herdr says its Claude Code agents are doing, read from <c>hc ls --json</c> and keyed
/// by transcript id through <c>hc get</c>'s foreground process and Claude Code's live marker
/// for it.
/// <para>
/// The answers are output recorded from hc 0.1.23 on 2026-12-03, rows and keys as hc wrote
/// them — only the home folder and a task's text shortened. A tidied-up answer would prove
/// the reader against a format nobody writes. herdr's <c>working</c> and <c>done</c> were
/// not reached in that rehearsal (<c>plugins/backlog-herdr/docs/rehearsal.md</c>), so those
/// two rows are the recorded <c>idle</c> row with its status word changed.
/// </para>
/// </summary>
public sealed class HerdrSessionReaderTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private const string Machine = "DEV-TOWER";
    private const string MachineId = "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71";

    /// <summary><c>hc ls --json</c> as hc 0.1.23 printed it, with three rows added in its
    /// shape: t20 working, t21 done, t22 reporting <c>error</c>, plus a finished Claude.</summary>
    private const string Listing = """
        {"hidden_finished":2,"terminals":[{"address":"t4","agent":"C:\\Program Files\\PowerShell\\7\\pwsh.exe","cwd":"C:\\Users\\person","state":"live","turn":0,"where":"~ / 1"},{"address":"t6","agent":"claude-code","cwd":"C:\\Users\\person","state":"live","status":"idle","turn":1,"where":"devbook / Claude Code"},{"address":"t7","agent":"C:\\Program Files\\PowerShell\\7\\pwsh.exe","cwd":"C:\\Users\\person","state":"live","turn":0,"where":"devbook / Claude Code"},{"address":"t14","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/trial","state":"live","status":"blocked","turn":3,"where":"devbook / trial"},{"address":"t20","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/a","state":"live","status":"working","turn":2,"where":"devbook / a"},{"address":"t21","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/b","state":"live","status":"done","turn":4,"where":"devbook / b"},{"address":"t22","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/c","state":"live","status":"error","turn":1,"where":"devbook / c"},{"address":"t12","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/d","exit_code":1,"reason":"killed","state":"finished","turn":0,"where":"vendor-test / 1"}]}
        """;

    private readonly TemporaryDirectory _temp = new("backlog-herdr-tests");
    private readonly FakeHc _hc = new();

    private string ClaudeHome => Path.Combine(_temp.Path, ".claude");

    public HerdrSessionReaderTests()
    {
        _hc.Answer("ls --json", Listing);

        GivenTerminal("t6", pid: 61080, session: "11111111-0000-0000-0000-000000000006");
        GivenTerminal("t14", pid: 18716, session: "2ac0de0c-58a4-4e61-853c-20c7cc1161b5");
        GivenTerminal("t20", pid: 20020, session: "11111111-0000-0000-0000-000000000020");
        GivenTerminal("t21", pid: 21021, session: "11111111-0000-0000-0000-000000000021");
        GivenTerminal("t22", pid: 22022, session: "11111111-0000-0000-0000-000000000022");
    }

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("working", HerdrAgentState.Working)]
    [InlineData("blocked", HerdrAgentState.Waiting)]
    [InlineData("idle", HerdrAgentState.Idle)]
    [InlineData("done", HerdrAgentState.Idle)]
    public void Each_herdr_status_word_maps_to_its_state(string word, HerdrAgentState state) =>
        Assert.Equal(state, HerdrSessionReader.StateOf(word));

    [Theory]
    [InlineData("error")]
    [InlineData(null)]
    [InlineData("Working")]
    public void Any_other_word_is_no_state(string? word) =>
        Assert.Null(HerdrSessionReader.StateOf(word));

    [Fact]
    public async Task Each_live_claude_terminal_is_read_by_its_transcript_id()
    {
        var agents = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new HerdrAgent("t6", HerdrAgentState.Idle), agents.For("11111111-0000-0000-0000-000000000006"));
        Assert.Equal(new HerdrAgent("t14", HerdrAgentState.Waiting), agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal(new HerdrAgent("t20", HerdrAgentState.Working), agents.For("11111111-0000-0000-0000-000000000020"));
        Assert.Equal(new HerdrAgent("t21", HerdrAgentState.Idle), agents.For("11111111-0000-0000-0000-000000000021"));

        // A shell, an error word and a finished Claude are no agents.
        Assert.Null(agents.For("11111111-0000-0000-0000-000000000022"));
        Assert.Equal(4, agents.Count);

        // Keyed case-blind, because a session id is a Guid however it was spelled.
        Assert.NotNull(agents.For("2AC0DE0C-58A4-4E61-853C-20C7CC1161B5"));
    }

    [Fact]
    public async Task A_steady_reading_asks_each_terminal_once()
    {
        var reader = Reader();

        await reader.ReadAsync(TestContext.Current.CancellationToken);
        var gets = _hc.Asked.Count(asked => asked.StartsWith("get ", StringComparison.Ordinal));

        var agents = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(4, agents.Count);
        Assert.Equal(gets, _hc.Asked.Count(asked => asked.StartsWith("get ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_terminal_whose_claude_restarted_is_asked_again()
    {
        var reader = Reader();
        await reader.ReadAsync(TestContext.Current.CancellationToken);

        // Claude Code removes its marker when the process ends; the new one has a new pid.
        File.Delete(Path.Combine(ClaudeHome, "sessions", "18716.json"));
        GivenTerminal("t14", pid: 18800, session: "33333333-0000-0000-0000-000000000014");

        var agents = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Null(agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal("t14", agents.For("33333333-0000-0000-0000-000000000014")!.Terminal);
    }

    /// <summary>A Claude that crashed leaves its marker behind; the terminal's new Claude
    /// is found by asking herdr again, and the old transcript loses the terminal.</summary>
    [Fact]
    public async Task A_terminal_whose_claude_crashed_and_left_its_marker_is_asked_again()
    {
        var reader = Reader();
        await reader.ReadAsync(TestContext.Current.CancellationToken);

        _crashed.Add(18716);
        GivenTerminal("t14", pid: 18800, session: "33333333-0000-0000-0000-000000000014");

        var agents = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(ClaudeHome, "sessions", "18716.json")));
        Assert.Null(agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal("t14", agents.For("33333333-0000-0000-0000-000000000014")!.Terminal);
    }

    [Fact]
    public async Task A_terminal_without_a_live_marker_is_left_out()
    {
        File.Delete(Path.Combine(ClaudeHome, "sessions", "61080.json"));

        var agents = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, agents.Count);
        Assert.Null(agents.For("11111111-0000-0000-0000-000000000006"));
    }

    [Fact]
    public async Task Without_herdr_there_are_no_agents()
    {
        var agents = await new HerdrSessionReader(new FakeHc(), ClaudeHome).ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, agents.Count);
    }

    /// <summary>The real process seam, asked to start a program no machine has: the
    /// answer is no herdr, not an exception.</summary>
    [Fact]
    public async Task Without_hc_on_the_machine_the_command_answers_nothing()
    {
        var hc = new HcProcess("hc-not-installed-" + Guid.NewGuid().ToString("N"));

        Assert.Null(await hc.RunAsync(["ls", "--json"], TestContext.Current.CancellationToken));

        var agents = await new HerdrSessionReader(hc, ClaudeHome).ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, agents.Count);
    }

    [Fact]
    public async Task Without_herdr_the_source_reads_its_sessions_unstamped_and_names_nothing_unreadable()
    {
        GivenClaudeLiveSession("2ac0de0c-58a4-4e61-853c-20c7cc1161b5", 18716);

        var catalog = await Source(new HcProcess("hc-not-installed-" + Guid.NewGuid().ToString("N")));

        // Every terminal's marker is on disk, so every session the Claude reader finds is
        // one herdr runs — and none is stamped.
        Assert.Equal(5, catalog.Sessions.Count);
        Assert.All(catalog.Sessions, session => Assert.Null(session.Herdr));
        Assert.All(catalog.Sessions, session => Assert.Equal(AgentSessionState.Running, session.State));
        Assert.Empty(catalog.Unreadable);
    }

    [Fact]
    public async Task Beside_the_claude_reader_a_herdr_session_is_stamped_and_reads_its_state()
    {
        GivenClaudeLiveSession("2ac0de0c-58a4-4e61-853c-20c7cc1161b5", 18716);
        GivenClaudeLiveSession("11111111-0000-0000-0000-000000000020", 20020);
        GivenClaudeLiveSession("11111111-0000-0000-0000-000000000006", 61080);
        GivenClaudeLiveSession("not-in-herdr", 99999);

        var catalog = await Source(_hc);
        var byId = catalog.Sessions.ToDictionary(session => session.Id);

        Assert.Equal(AgentSessionState.Waiting, byId["2ac0de0c-58a4-4e61-853c-20c7cc1161b5"].State);
        Assert.Equal(new HerdrAgent("t14", HerdrAgentState.Waiting), byId["2ac0de0c-58a4-4e61-853c-20c7cc1161b5"].Herdr);

        Assert.Equal(AgentSessionState.Running, byId["11111111-0000-0000-0000-000000000020"].State);
        Assert.Equal(HerdrAgentState.Working, byId["11111111-0000-0000-0000-000000000020"].Herdr!.State);

        // Idle leaves the state the live marker gave.
        Assert.Equal(AgentSessionState.Running, byId["11111111-0000-0000-0000-000000000006"].State);
        Assert.Equal(HerdrAgentState.Idle, byId["11111111-0000-0000-0000-000000000006"].Herdr!.State);

        Assert.Null(byId["not-in-herdr"].Herdr);
        Assert.Empty(catalog.Unreadable);
    }

    [Fact]
    public async Task Output_that_is_not_hcs_json_names_herdr_unreadable_and_costs_only_the_stamps()
    {
        GivenClaudeLiveSession("2ac0de0c-58a4-4e61-853c-20c7cc1161b5", 18716);
        _hc.Answer("ls --json", "hc: something went wrong");

        var catalog = await Source(_hc);

        var session = catalog.Sessions.Single(session => session.Id == "2ac0de0c-58a4-4e61-853c-20c7cc1161b5");
        Assert.Null(session.Herdr);
        Assert.Equal(AgentSessionState.Running, session.State);
        Assert.Equal(new[] { HerdrSessionReader.Name }, catalog.Unreadable);
    }

    /// <summary>The recorded pids are not this machine's processes, so the reader is told
    /// they run unless a test says otherwise.</summary>
    private readonly HashSet<int> _crashed = [];

    private HerdrSessionReader Reader() => new(_hc, ClaudeHome, pid => !_crashed.Contains(pid));

    private Task<AgentSessionCatalog> Source(IHcCommand hc) =>
        new LocalAgentSessionSource(
                ClaudeHome,
                Path.Combine(_temp.Path, ".copilot"),
                MachineId,
                Machine,
                new FakeTimeProvider(Noon),
                hc: hc)
            .GetSessionsAsync(TestContext.Current.CancellationToken);

    /// <summary><c>hc get &lt;t&gt; --json</c> as hc 0.1.23 printed it for t14 — the task's
    /// text shortened — and Claude Code's live marker for its foreground process.</summary>
    private void GivenTerminal(string address, int pid, string session)
    {
        _hc.Answer($"get {address} --json", $$"""
            {"address":"{{address}}","argv":["C:\\Program Files\\PowerShell\\7\\pwsh.exe","-NoExit","-Command","& 'claude' '--permission-mode' 'acceptEdits' 'Run git status.'"],"cols":71,"created_ms":1796337643394,"cwd":"D:/worktrees/herdr/Backlog/trial","die_with_parent":false,"exit_code":null,"finished_ms":null,"foreground":{"argv":["C:\\Users\\person\\.local\\bin\\claude.exe","--permission-mode","acceptEdits","Run git status."],"cwd":"D:\\worktrees\\herdr\\Backlog\\trial","name":"claude.exe","pid":{{pid}}},"identity":"ghostty 1.3.2-dev","keep":true,"labels":{"herdr.seen":"0","herdr.space":"sp3e96e46b807be42202003e9b3a33b320","herdr.tab":"tb8957d3fd85063f3d6b57b57326668e1a","where":"devbook / trial"},"name":null,"notify":true,"parent":null,"pid":52412,"reason":null,"reported":true,"rm":false,"rows":41,"screen":"exact","signal":null,"state":"live","status":{"app":"claude-code","kind":"permission","msg":"approve Bash: hc run --bg claude","state":"blocked"},"status_ms":1796337788581,"template":null,"title":"Git status and colour preference","turn":3}
            """);

        GivenMarker(pid, session);
    }

    /// <summary>Claude Code 2.1.335's live marker, as written for t14's process.</summary>
    private void GivenMarker(int pid, string session)
    {
        var sessions = Directory.CreateDirectory(Path.Combine(ClaudeHome, "sessions"));

        File.WriteAllText(Path.Combine(sessions.FullName, $"{pid}.json"), $$"""
            {"pid":{{pid}},"sessionId":"{{session}}","cwd":"D:\\worktrees\\herdr\\Backlog\\trial","startedAt":1796337701170,"procStart":"134408112439611255","version":"2.1.335","peerProtocol":1,"kind":"interactive","entrypoint":"cli","name":"trial-78","nameSource":"derived","status":"waiting","updatedAt":1796337788582,"waitingFor":"permission prompt"}
            """);
    }

    /// <summary>A live marker the Claude reader reads as a running session, written now.</summary>
    private void GivenClaudeLiveSession(string session, int pid)
    {
        GivenMarker(pid, session);
        File.SetLastWriteTimeUtc(Path.Combine(ClaudeHome, "sessions", $"{pid}.json"), Noon.AddMinutes(-1).UtcDateTime);
    }

    /// <summary>hc as a table of recorded answers; an argument line it has none for is
    /// refused, the way hc refuses a terminal it does not know.</summary>
    private sealed class FakeHc : IHcCommand
    {
        private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = [];

        public void Answer(string arguments, string output) => _answers[arguments] = output;

        public Task<string?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            var line = string.Join(' ', arguments);
            Asked.Add(line);

            return Task.FromResult(_answers.TryGetValue(line, out var output) ? output : null);
        }
    }
}
