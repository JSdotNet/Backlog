using System.Diagnostics;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// What herdr says its Claude Code agents are doing, read from <c>hc ls --json</c> and keyed
/// by transcript id through <c>hc get</c>'s foreground process and Claude Code's live marker
/// for it.
/// <para>
/// The answers are output recorded from hc 0.1.23 on 2026-12-03, rows and keys as hc wrote
/// them — only the home folder and a task's text shortened. A tidied-up answer would prove
/// the reader against a format nobody writes. herdr's <c>working</c> and <c>done</c> were
/// not reached in that rehearsal (<c>plugins/herdr-ide/docs/rehearsal.md</c> in JSdotNet/herdr-ide),
/// so those two rows are the recorded <c>idle</c> row with its status word changed.
/// </para>
/// </summary>
public sealed class HerdrSessionReaderTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private const string Machine = "DEV-TOWER";
    private const string MachineId = "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71";

    /// <summary>The <c>procStart</c> of every marker here.</summary>
    private const long MarkerStart = 134408112439611255;

    /// <summary><c>hc ls --json</c> as hc 0.1.23 printed it, with three rows added in its
    /// shape: t20 working, t21 done, t22 reporting <c>error</c>, plus a finished Claude.</summary>
    private const string Listing = """
        {"hidden_finished":2,"terminals":[{"address":"t4","agent":"C:\\Program Files\\PowerShell\\7\\pwsh.exe","cwd":"C:\\Users\\person","state":"live","turn":0,"where":"~ / 1"},{"address":"t6","agent":"claude-code","cwd":"C:\\Users\\person","state":"live","status":"idle","turn":1,"where":"devbook / Claude Code"},{"address":"t7","agent":"C:\\Program Files\\PowerShell\\7\\pwsh.exe","cwd":"C:\\Users\\person","state":"live","turn":0,"where":"devbook / Claude Code"},{"address":"t14","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/trial","state":"live","status":"blocked","turn":3,"where":"devbook / trial"},{"address":"t20","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/a","state":"live","status":"working","turn":2,"where":"devbook / a"},{"address":"t21","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/b","state":"live","status":"done","turn":4,"where":"devbook / b"},{"address":"t22","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/c","state":"live","status":"error","turn":1,"where":"devbook / c"},{"address":"t12","agent":"claude-code","cwd":"D:/worktrees/herdr/Backlog/d","exit_code":1,"reason":"killed","state":"finished","turn":0,"where":"vendor-test / 1"}]}
        """;

    private readonly TemporaryDirectory _temp = new("backlog-herdr-tests");
    private readonly FakeHc _hc = new();

    private string ClaudeHome => Path.Combine(_temp.Path, ".claude");

    /// <summary>A second Claude account's config folder.</summary>
    private string WorkHome => Path.Combine(_temp.Path, "claude-work");

    private string HerdrAppHome => Path.Combine(_temp.Path, ".config", "herdr-app");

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

    /// <summary>A herdr account starts Claude through a script, so the terminal's foreground is
    /// PowerShell and Claude runs under it.</summary>
    [Fact]
    public async Task A_claude_started_by_a_launcher_is_found_under_it_and_asked_once()
    {
        GivenLauncher("t14", launcher: 700);
        GivenMarker(18716, "2ac0de0c-58a4-4e61-853c-20c7cc1161b5", WorkHome);
        _processes.Started(700, 701, "cmd.exe");
        _processes.Started(701, 18716, "claude.exe");
        var reader = Reader();

        await reader.ReadAsync([ClaudeHome, WorkHome], TestContext.Current.CancellationToken);
        var agents = await reader.ReadAsync([ClaudeHome, WorkHome], TestContext.Current.CancellationToken);

        Assert.Equal(new HerdrAgent("t14", HerdrAgentState.Waiting), agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Single(_hc.Asked, "get t14 --json");
        Assert.Equal(1, _processes.Taken);
    }

    [Fact]
    public async Task A_launcher_whose_claude_ended_is_asked_again()
    {
        GivenLauncher("t14", launcher: 700);
        _processes.Started(700, 18716, "claude.exe");
        var reader = Reader();
        await reader.ReadAsync(TestContext.Current.CancellationToken);

        _crashed.Add(18716);
        GivenMarker(18800, "33333333-0000-0000-0000-000000000014");
        _processes.Ended(700, 18716);
        _processes.Started(700, 18800, "claude.exe");

        var agents = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Null(agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal("t14", agents.For("33333333-0000-0000-0000-000000000014")!.Terminal);
    }

    /// <summary>A Claude can start another one, headless. While the terminal's own has no marker
    /// yet, the one it started is not mistaken for it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_claude_started_by_the_terminals_claude_never_takes_the_terminal(bool throughALauncher)
    {
        File.Delete(Path.Combine(ClaudeHome, "sessions", "18716.json"));
        GivenMarker(900, "99999999-0000-0000-0000-000000000099");
        _processes.Started(18716, 900, "claude.exe");

        if (throughALauncher)
        {
            GivenLauncher("t14", launcher: 700);
            _processes.Started(700, 18716, "claude.exe");
        }

        var agents = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Null(agents.For("99999999-0000-0000-0000-000000000099"));
        Assert.Equal(3, agents.Count);
    }

    /// <summary>A crashed Claude's marker outlives it, and Windows hands its pid out again: here to
    /// the launcher, whose own Claude is the terminal's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_marker_an_earlier_process_left_is_not_the_process_that_took_its_pid(bool recordsItsStart)
    {
        GivenLauncher("t14", launcher: 700);
        GivenMarker(700, "99999999-0000-0000-0000-000000000099");
        _processes.Started(700, 18716, "claude.exe");
        _reused[700] = MarkerStart + TimeSpan.TicksPerHour;

        if (!recordsItsStart)
        {
            var marker = Path.Combine(ClaudeHome, "sessions", "700.json");
            File.WriteAllText(marker, """{"pid":700,"sessionId":"99999999-0000-0000-0000-000000000099"}""");
            File.SetLastWriteTimeUtc(marker, DateTime.FromFileTimeUtc(MarkerStart));
        }

        var agents = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Null(agents.For("99999999-0000-0000-0000-000000000099"));
        Assert.Equal("t14", agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5")!.Terminal);
    }

    /// <summary>The remembered pid too: the terminal is asked again once another process has it.</summary>
    [Fact]
    public async Task A_remembered_pid_another_process_took_is_asked_again()
    {
        var reader = Reader();
        await reader.ReadAsync(TestContext.Current.CancellationToken);

        _reused[18716] = MarkerStart + TimeSpan.TicksPerHour;
        GivenTerminal("t14", pid: 18800, session: "33333333-0000-0000-0000-000000000014");

        var agents = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Null(agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal("t14", agents.For("33333333-0000-0000-0000-000000000014")!.Terminal);
    }

    [Fact]
    public async Task A_marked_claude_beside_one_without_a_marker_yet_is_not_guessed_at()
    {
        GivenLauncher("t14", launcher: 700);
        _processes.Started(700, 18716, "claude.exe");
        _processes.Started(700, 900, "claude.exe");

        Assert.Equal(3, (await Reader().ReadAsync(TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public void A_process_older_than_its_recorded_parent_is_not_its_child()
    {
        var starts = new Dictionary<int, long> { [700] = 50, [701] = 60, [702] = 40 };
        var tree = new ProcessTree([(700, new RunningProcess(701, "claude.exe")), (700, new RunningProcess(702, "claude.exe"))], pid => starts[pid]);

        Assert.Equal(701, Assert.Single(tree.ChildrenOf(700)).Id);
    }

    /// <summary>The machine's own tree, over a process this test starts.</summary>
    [Fact]
    public void The_process_tree_names_a_child_this_process_started()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "herdr runs on Windows.");

        using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;

        try
        {
            var found = Assert.Single(ProcessTree.Take().ChildrenOf(Environment.ProcessId), process => process.Id == child.Id);

            Assert.Equal("cmd.exe", found.Name, ignoreCase: true);
        }
        finally
        {
            child.Kill();
        }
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

    // --- Claude accounts (local ADR 0094 §19) --------------------------------------------------

    /// <summary>herdr starts a session under a Claude account with its config folder as
    /// CLAUDE_CONFIG_DIR, so the live marker is there, not under ~/.claude.</summary>
    [Fact]
    public async Task A_terminal_whose_claude_runs_under_another_account_is_read_from_that_accounts_folder()
    {
        GivenTerminal("t14", pid: 18716, session: "2ac0de0c-58a4-4e61-853c-20c7cc1161b5", home: WorkHome);
        File.Delete(Path.Combine(ClaudeHome, "sessions", "18716.json"));

        Assert.Null((await Reader().ReadAsync(TestContext.Current.CancellationToken)).For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));

        var agents = await new HerdrSessionReader(_hc, ClaudeHome, StartOf)
            .ReadAsync([ClaudeHome, WorkHome], TestContext.Current.CancellationToken);

        Assert.Equal(new HerdrAgent("t14", HerdrAgentState.Waiting), agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
        Assert.Equal(4, agents.Count);
    }

    /// <summary>A crashed Claude's marker left in ~/.claude, its pid reused by a Claude herdr
    /// started under an account: the newer marker names the terminal's session.</summary>
    [Fact]
    public async Task A_stale_marker_in_one_folder_loses_to_a_newer_one_for_the_same_pid()
    {
        File.SetLastWriteTimeUtc(Path.Combine(ClaudeHome, "sessions", "18716.json"), Noon.AddHours(-3).UtcDateTime);
        GivenMarker(18716, "66666666-0000-0000-0000-000000000066", home: WorkHome);
        File.SetLastWriteTimeUtc(Path.Combine(WorkHome, "sessions", "18716.json"), Noon.UtcDateTime);

        var agents = await Reader().ReadAsync([ClaudeHome, WorkHome], TestContext.Current.CancellationToken);

        Assert.Equal("t14", agents.For("66666666-0000-0000-0000-000000000066")!.Terminal);
        Assert.Null(agents.For("2ac0de0c-58a4-4e61-853c-20c7cc1161b5"));
    }

    /// <summary>The source lists the second account's sessions beside ~/.claude's, a live one
    /// stamped by herdr and an ended one Finished — which is what the failure pause needs to
    /// count it.</summary>
    [Fact]
    public async Task The_source_reads_a_second_accounts_sessions_and_the_failure_pause_counts_one_that_ended()
    {
        GivenClaudeLiveSession("11111111-0000-0000-0000-000000000020", 20020);
        File.Delete(Path.Combine(ClaudeHome, "sessions", "18716.json"));
        GivenTerminal("t14", pid: 18716, session: "2ac0de0c-58a4-4e61-853c-20c7cc1161b5", home: WorkHome);
        GivenClaudeLiveSession("2ac0de0c-58a4-4e61-853c-20c7cc1161b5", 18716, home: WorkHome);
        GivenEndedTranscript("44444444-0000-0000-0000-000000000044", home: WorkHome);
        GivenAccounts(WorkHome);

        var catalog = await new LocalAgentSessionSource(
                ClaudeHome,
                Path.Combine(_temp.Path, ".copilot"),
                MachineId,
                Machine,
                new FakeTimeProvider(Noon),
                hc: _hc,
                processStart: StartOf,
                claudeFolders: new HerdrClaudeFolders(ClaudeHome, HerdrAppHome).Current)
            .GetSessionsAsync(TestContext.Current.CancellationToken);
        var byId = catalog.Sessions.ToDictionary(session => session.Id);

        Assert.Empty(catalog.Unreadable);
        Assert.Equal("t20", byId["11111111-0000-0000-0000-000000000020"].Herdr!.Terminal);
        Assert.Equal(new HerdrAgent("t14", HerdrAgentState.Waiting), byId["2ac0de0c-58a4-4e61-853c-20c7cc1161b5"].Herdr);
        Assert.Equal(AgentSessionState.Finished, byId["44444444-0000-0000-0000-000000000044"].State);

        var ended = SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon)
            with { State = SessionRequestState.Started, SessionId = "44444444-0000-0000-0000-000000000044" };

        Assert.Equal(DispatchedSessionOutcome.Failed, AgentLimits.OutcomeOf(ended, [], catalog.Sessions));
    }

    /// <summary>The folders are one profile: a session filed under two is one row and one
    /// session found, its newer transcript speaking for it.</summary>
    [Fact]
    public async Task A_session_two_folders_hold_is_one_session_found_once()
    {
        GivenEndedTranscript("55555555-0000-0000-0000-000000000055", home: ClaudeHome, writtenAt: Noon.AddHours(-2));
        GivenEndedTranscript("55555555-0000-0000-0000-000000000055", home: WorkHome, writtenAt: Noon.AddHours(-1));
        GivenAccounts(WorkHome);

        var catalog = await AccountSource(AgentSessionQuery.Since(Noon.AddDays(-1)));

        var session = Assert.Single(catalog.Sessions, session => session.Id == "55555555-0000-0000-0000-000000000055");
        Assert.Equal(Noon.AddHours(-1), session.LastActivityAt);
        Assert.Equal(catalog.Sessions.Count, catalog.Discovered);
        Assert.False(catalog.Capped);
    }

    /// <summary>One cap over every folder: the newest sessions of the two together, never the
    /// newest of each.</summary>
    [Fact]
    public async Task The_session_limit_holds_over_every_folder_together()
    {
        foreach (var marker in Directory.EnumerateFiles(Path.Combine(ClaudeHome, "sessions"))) File.Delete(marker);

        for (var n = 0; n < AgentSessionLimits.PerAgent; n++)
        {
            GivenEndedTranscript($"old-{n:D3}", home: ClaudeHome, writtenAt: Noon.AddDays(-2).AddMinutes(n));
            GivenEndedTranscript($"new-{n:D3}", home: WorkHome, writtenAt: Noon.AddDays(-1).AddMinutes(n));
        }

        GivenAccounts(WorkHome);

        var catalog = await AccountSource(AgentSessionQuery.Newest);

        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Sessions.Count);
        Assert.All(catalog.Sessions, session => Assert.StartsWith("new-", session.Id, StringComparison.Ordinal));
        Assert.Equal(2 * AgentSessionLimits.PerAgent, catalog.Discovered);
    }

    [Fact]
    public async Task With_no_account_configured_the_source_reads_claude_home_alone()
    {
        GivenClaudeLiveSession("2ac0de0c-58a4-4e61-853c-20c7cc1161b5", 18716);
        GivenEndedTranscript("44444444-0000-0000-0000-000000000044", home: WorkHome);

        var catalog = await new LocalAgentSessionSource(
                ClaudeHome,
                Path.Combine(_temp.Path, ".copilot"),
                MachineId,
                Machine,
                new FakeTimeProvider(Noon),
                claudeFolders: new HerdrClaudeFolders(ClaudeHome, HerdrAppHome).Current)
            .GetSessionsAsync(TestContext.Current.CancellationToken);

        // The five markers ~/.claude holds, and nothing of the account folder no setting names.
        Assert.Equal(5, catalog.Sessions.Count);
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == "44444444-0000-0000-0000-000000000044");
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>The recorded pids are not this machine's processes, so the reader is told
    /// they run unless a test says otherwise.</summary>
    private readonly HashSet<int> _crashed = [];

    /// <summary>When a later process took a pid whose Claude ended.</summary>
    private readonly Dictionary<int, long> _reused = [];

    private readonly FakeProcesses _processes = new();

    private HerdrSessionReader Reader() => new(_hc, ClaudeHome, StartOf, _processes.Take);

    private long? StartOf(int pid) => _crashed.Contains(pid) ? null : _reused.GetValueOrDefault(pid, MarkerStart);

    private Task<AgentSessionCatalog> Source(IHcCommand hc) =>
        new LocalAgentSessionSource(
                ClaudeHome,
                Path.Combine(_temp.Path, ".copilot"),
                MachineId,
                Machine,
                new FakeTimeProvider(Noon),
                hc: hc,
                processStart: StartOf)
            .GetSessionsAsync(TestContext.Current.CancellationToken);

    /// <summary><c>hc get &lt;t&gt; --json</c> as hc 0.1.23 printed it for t14 — the task's
    /// text shortened — and Claude Code's live marker for its foreground process.</summary>
    private void GivenTerminal(string address, int pid, string session, string? home = null)
    {
        _hc.Answer($"get {address} --json", $$"""
            {"address":"{{address}}","argv":["C:\\Program Files\\PowerShell\\7\\pwsh.exe","-NoExit","-Command","& 'claude' '--permission-mode' 'acceptEdits' 'Run git status.'"],"cols":71,"created_ms":1796337643394,"cwd":"D:/worktrees/herdr/Backlog/trial","die_with_parent":false,"exit_code":null,"finished_ms":null,"foreground":{"argv":["C:\\Users\\person\\.local\\bin\\claude.exe","--permission-mode","acceptEdits","Run git status."],"cwd":"D:\\worktrees\\herdr\\Backlog\\trial","name":"claude.exe","pid":{{pid}}},"identity":"ghostty 1.3.2-dev","keep":true,"labels":{"herdr.seen":"0","herdr.space":"sp3e96e46b807be42202003e9b3a33b320","herdr.tab":"tb8957d3fd85063f3d6b57b57326668e1a","where":"devbook / trial"},"name":null,"notify":true,"parent":null,"pid":52412,"reason":null,"reported":true,"rm":false,"rows":41,"screen":"exact","signal":null,"state":"live","status":{"app":"claude-code","kind":"permission","msg":"approve Bash: hc run --bg claude","state":"blocked"},"status_ms":1796337788581,"template":null,"title":"Git status and colour preference","turn":3}
            """);

        GivenMarker(pid, session, home);
    }

    /// <summary>The terminal's answer with PowerShell in the foreground, as herdr answers for an
    /// account's terminal.</summary>
    private void GivenLauncher(string address, int launcher) =>
        _hc.Answer($"get {address} --json", $$"""
            {"address":"{{address}}","foreground":{"argv":["C:\\Program Files\\PowerShell\\7\\pwsh.exe","-NoLogo","-File","start.ps1"],"cwd":"D:\\Repos\\Backlog","name":"pwsh.exe","pid":{{launcher}}},"pid":52412,"state":"live"}
            """);

    /// <summary>Claude Code 2.1.335's live marker, as written for t14's process.</summary>
    private void GivenMarker(int pid, string session, string? home = null)
    {
        var sessions = Directory.CreateDirectory(Path.Combine(home ?? ClaudeHome, "sessions"));

        File.WriteAllText(Path.Combine(sessions.FullName, $"{pid}.json"), $$"""
            {"pid":{{pid}},"sessionId":"{{session}}","cwd":"D:\\worktrees\\herdr\\Backlog\\trial","startedAt":1796337701170,"procStart":"134408112439611255","version":"2.1.335","peerProtocol":1,"kind":"interactive","entrypoint":"cli","name":"trial-78","nameSource":"derived","status":"waiting","updatedAt":1796337788582,"waitingFor":"permission prompt"}
            """);
    }

    /// <summary>A live marker the Claude reader reads as a running session, written now.</summary>
    private void GivenClaudeLiveSession(string session, int pid, string? home = null)
    {
        GivenMarker(pid, session, home);
        File.SetLastWriteTimeUtc(Path.Combine(home ?? ClaudeHome, "sessions", $"{pid}.json"), Noon.AddMinutes(-1).UtcDateTime);
    }

    /// <summary>A transcript with no live marker beside it: a session that ended.</summary>
    private static void GivenEndedTranscript(string session, string home, DateTimeOffset? writtenAt = null)
    {
        var project = Directory.CreateDirectory(Path.Combine(home, "projects", "D--worktrees-herdr-Backlog-e"));
        var path = Path.Combine(project.FullName, $"{session}.jsonl");

        File.WriteAllLines(path,
        [
            $$"""{"type":"user","sessionId":"{{session}}","cwd":"D:\\worktrees\\herdr\\Backlog\\e","gitBranch":"herdr/e"}"""
        ]);
        File.SetLastWriteTimeUtc(path, (writtenAt ?? Noon.AddHours(-1)).UtcDateTime);
    }

    /// <summary>The source as a host composes it, over this test's ~/.claude and herdr app home.</summary>
    private Task<AgentSessionCatalog> AccountSource(AgentSessionQuery query) =>
        new LocalAgentSessionSource(
                ClaudeHome,
                Path.Combine(_temp.Path, ".copilot"),
                MachineId,
                Machine,
                new FakeTimeProvider(Noon),
                claudeFolders: new HerdrClaudeFolders(ClaudeHome, HerdrAppHome).Current)
            .GetSessionsAsync(query, TestContext.Current.CancellationToken);

    /// <summary>herdr's Backlog settings, as the Agents tab writes them, with one account.</summary>
    private void GivenAccounts(string configDir)
    {
        var backlog = Directory.CreateDirectory(Path.Combine(HerdrAppHome, "backlog"));

        File.WriteAllText(Path.Combine(backlog.FullName, "agent-settings.json"), $$"""
            {
              "folders": {},
              "accounts": [{ "id": "work", "name": "Work", "provider": "claude", "configDir": "{{configDir.Replace('\\', '/')}}" }],
              "agentAccounts": {},
              "repositories": { "JSdotNet/Backlog": "work" },
              "agents": { "mode": "acceptEdits", "pluginCache": false, "account": null },
              "entries": { "mode": "acceptEdits", "pluginCache": false, "account": null }
            }
            """);
    }

    /// <summary>A process tree a test builds, counting how often the reader takes it.</summary>
    private sealed class FakeProcesses : IProcessTree
    {
        private readonly List<(int Parent, RunningProcess Process)> _started = [];

        public int Taken { get; private set; }

        public void Started(int parent, int pid, string name) => _started.Add((parent, new RunningProcess(pid, name)));

        public void Ended(int parent, int pid) => _started.RemoveAll(entry => entry.Parent == parent && entry.Process.Id == pid);

        public IProcessTree Take()
        {
            Taken++;

            return this;
        }

        public IReadOnlyList<RunningProcess> ChildrenOf(int pid) =>
            [.. _started.Where(entry => entry.Parent == pid).Select(entry => entry.Process)];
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
