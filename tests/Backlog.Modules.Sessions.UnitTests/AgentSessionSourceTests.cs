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
using System.Globalization;
using Backlog.Infrastructure.Claude.Transcripts;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// What the two agents leave on disk, and what a row ends up saying. This is the
/// seam worth testing directly rather than only through the pane: a timestamp read
/// out of the wrong field, a repository guessed from a path, or a finished session
/// reported as running are all wrong in a way that renders perfectly.
/// <para>
/// Fixture folders rather than this machine's own profile. The real folders are what
/// the surface is validated against, but a test that read them would assert
/// whatever the person running it had been doing that morning.
/// </para>
/// </summary>
public sealed class AgentSessionSourceTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 19, 12, 0, 0, TimeSpan.Zero);

    private const string Machine = "DEV-TOWER";

    /// <summary>The device id every session read here is stamped with. A Guid in the
    /// form the store writes, because that is what a host actually passes in and an id
    /// spelled two ways is the failure this stamp exists to prevent.</summary>
    private const string MachineId = "6b8e6f0c-1a4f-4a2e-9f4b-6a2c0f5d3a71";

    private readonly TemporaryDirectory _temp = new("backlog-agent-session-tests");
    private string _root => _temp.Path;

    private string ClaudeHome => Path.Combine(_root, ".claude");

    private string CopilotHome => Path.Combine(_root, ".copilot");

    [Fact]
    public async Task A_running_claude_session_is_read_from_its_live_file()
    {
        GivenClaudeLiveSession(
            "5905cf2d-28a0-4e71-86c8-2ecd270f404a",
            @"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825",
            name: "keen-bose-667825-b7",
            startedAt: Noon.AddHours(-2),
            lastWrite: Noon.AddMinutes(-4));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal("5905cf2d-28a0-4e71-86c8-2ecd270f404a", session.Id);
        Assert.Equal(AgentSessionKind.Claude, session.Kind);
        // Both, and they are two different facts: the id says which environment and
        // the name says what it is called. A session found here ran here.
        Assert.Equal(MachineId, session.EnvironmentId);
        Assert.Equal(Machine, session.Environment);

        // The name the agent gave itself, because it is the only human-chosen thing
        // in the file.
        Assert.Equal("keen-bose-667825-b7", session.Title);
        Assert.Equal(@"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825", session.WorkingFolder);
        Assert.Equal(Noon.AddHours(-2), session.StartedAt);
        Assert.Equal(Noon.AddMinutes(-4), session.LastActivityAt);
        Assert.Equal(AgentSessionState.Running, session.State);

        // Claude records neither, and a repository guessed from a path leaf would be
        // a wrong fact rather than a missing one.
        Assert.Null(session.Repository);
    }

    /// <summary>
    /// A live file that has not moved for longer than the threshold. Still
    /// registered as running — the file is there — but nothing has happened, which is
    /// what Stalled means and why it is not Finished.
    /// </summary>
    [Fact]
    public async Task A_live_file_that_has_gone_quiet_is_stalled()
    {
        GivenClaudeLiveSession(
            "quiet",
            @"D:\Repos\Backlog",
            name: "left open",
            startedAt: Noon.AddHours(-9),
            lastWrite: Noon - AgentSessionStates.StaleAfter - TimeSpan.FromMinutes(1));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal(AgentSessionState.Stalled, session.State);
    }

    [Fact]
    public async Task A_transcript_becomes_a_finished_session_with_the_folder_it_states()
    {
        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-bold-bell-1f9ca7",
            "25554c05-3745-4632-af58-9eba10b62743",
            folder: @"D:\Repos\Backlog\.claude\worktrees\bold-bell-1f9ca7",
            branch: "claude/bold-bell-1f9ca7",
            lastWrite: Noon.AddDays(-4));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal("25554c05-3745-4632-af58-9eba10b62743", session.Id);

        // A session out of the history is stamped with this device too — the machine
        // that holds the transcript is the machine it ran on.
        Assert.Equal(MachineId, session.EnvironmentId);
        Assert.Equal(Machine, session.Environment);

        // The folder is read out of the transcript rather than decoded from the
        // slug. The slug flattens separators, colons and dots all to hyphens, so
        // several paths produce the same one and only one of them is right.
        Assert.Equal(@"D:\Repos\Backlog\.claude\worktrees\bold-bell-1f9ca7", session.WorkingFolder);
        Assert.Equal("claude/bold-bell-1f9ca7", session.Branch);

        // The folder's leaf, which for this product's sessions is the worktree name.
        Assert.Equal("bold-bell-1f9ca7", session.Title);
        Assert.Equal(AgentSessionState.Finished, session.State);
        Assert.Equal(Noon.AddDays(-4), session.LastActivityAt);
    }

    /// <summary>
    /// The transcript's first lines are queued prompts and hooks, which state no
    /// folder. Stopping at the first line would leave every session's folder empty.
    /// </summary>
    [Fact]
    public async Task The_folder_is_found_past_the_lines_that_do_not_state_one()
    {
        var project = Directory.CreateDirectory(Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog"));
        var path = Path.Combine(project.FullName, "late.jsonl");

        await File.WriteAllLinesAsync(path,
        [
            """{"type":"queue-operation","operation":"enqueue","content":"do the thing"}""",
            "not json at all",
            """{"type":"hook","name":"SessionStart"}""",
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main"}"""
        ], TestContext.Current.CancellationToken);

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal(@"D:\Repos\Backlog", session.WorkingFolder);
        Assert.Equal("main", session.Branch);
    }

    /// <summary>
    /// A running session also has a transcript. Listing both would show one session
    /// twice, once as running and once as finished — and the finished one would be a
    /// lie about a session that is still going.
    /// </summary>
    [Fact]
    public async Task A_session_that_is_both_live_and_transcribed_is_listed_once_as_live()
    {
        GivenClaudeLiveSession("shared", @"D:\Repos\Backlog", "live one", Noon.AddHours(-1), Noon.AddMinutes(-3));
        GivenClaudeTranscript("D--Repos-Backlog", "shared", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-3));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal(AgentSessionState.Running, session.State);
        Assert.Equal("live one", session.Title);
    }

    /// <summary>
    /// The live folder holds a file per process, not per session, so a resumed session
    /// comes back under a new process id while the old file is still sitting there.
    /// <para>
    /// Two rows for one session is wrong on its own terms, and it was worse than wrong
    /// on screen: the pane keys its rows by session id, two siblings with the same key
    /// corrupt Blazor's keyed diff, and the circuit went down. Found on a real profile,
    /// where one of seventeen live files was a leftover — which is why this test exists
    /// with a fixture rather than as a comment.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Two_live_files_claiming_one_session_are_one_row()
    {
        GivenClaudeLiveSession(
            "4e9507af-255b-440e-98cf-76b677327dd2",
            @"D:\Repos\Backlog",
            name: "the leftover",
            startedAt: Noon.AddHours(-9),
            lastWrite: Noon.AddHours(-8),
            pid: 1111);

        GivenClaudeLiveSession(
            "4e9507af-255b-440e-98cf-76b677327dd2",
            @"D:\Repos\Backlog",
            name: "the live one",
            startedAt: Noon.AddHours(-9),
            lastWrite: Noon.AddMinutes(-2),
            pid: 2222);

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        // The most recently written file wins, because that is the process actually
        // running.
        Assert.Equal("the live one", session.Title);
        Assert.Equal(AgentSessionState.Running, session.State);

        // One session discovered, not two: the leftover was never a second session.
        Assert.Equal(1, catalog.Discovered);
    }

    /// <summary>
    /// A transcript is filed under the folder the session ran in, so a session whose
    /// working folder changed — resumed in a worktree it did not start in — leaves a
    /// transcript under each folder it touched. One id, two files, one session.
    /// <para>
    /// The same defect as the two live files above, and the same consequence: the pane
    /// keys its rows by session id, two siblings with one key corrupt Blazor's keyed
    /// diff, and the circuit goes down. Found on a real profile, where one of 377
    /// transcripts was filed under two worktrees.
    /// </para>
    /// </summary>
    [Fact]
    public async Task One_session_filed_under_two_folders_is_one_row_not_two()
    {
        const string id = "8c2e93b2-1210-4626-8ee3-c5d8c41ce94c";

        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-where-it-started",
            id,
            folder: @"D:\Repos\Backlog\.claude\worktrees\where-it-started",
            branch: "claude/where-it-started",
            lastWrite: Noon.AddHours(-9));

        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-where-it-carried-on",
            id,
            folder: @"D:\Repos\Backlog\.claude\worktrees\where-it-carried-on",
            branch: "claude/where-it-carried-on",
            lastWrite: Noon.AddHours(-2));

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        // The more recently written transcript wins. It is the more current record of
        // the one session, and the folder it names is where that session ended up.
        Assert.Equal(@"D:\Repos\Backlog\.claude\worktrees\where-it-carried-on", session.WorkingFolder);
        Assert.Equal("claude/where-it-carried-on", session.Branch);
        Assert.Equal("where-it-carried-on", session.Title);
        Assert.Equal(Noon.AddHours(-2), session.LastActivityAt);

        // One session discovered, not two. The second file was never a second session,
        // and a subtitle counting it would overstate what this machine has.
        Assert.Equal(1, catalog.Discovered);
        Assert.False(catalog.Capped);
    }

    /// <summary>
    /// The live file and both of that session's transcripts at once. The two dedupes
    /// have to compose: dropping the transcript that matches a live session does not
    /// on its own stop the session's other transcript becoming a second row.
    /// </summary>
    [Fact]
    public async Task A_live_session_with_two_transcripts_is_still_one_row()
    {
        GivenClaudeLiveSession(
            "carried",
            @"D:\Repos\Backlog\.claude\worktrees\second",
            name: "the live one",
            startedAt: Noon.AddHours(-9),
            lastWrite: Noon.AddMinutes(-1));

        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-first",
            "carried",
            @"D:\Repos\Backlog\.claude\worktrees\first",
            "main",
            Noon.AddHours(-6));

        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-second",
            "carried",
            @"D:\Repos\Backlog\.claude\worktrees\second",
            "main",
            Noon.AddMinutes(-1));

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        // The live file is still the better record of the three.
        Assert.Equal("the live one", session.Title);
        Assert.Equal(AgentSessionState.Running, session.State);
        Assert.Equal(1, catalog.Discovered);
    }

    /// <summary>
    /// The cap counts sessions, not files. A duplicate transcript must not consume a
    /// place in the capped list, or a machine with duplicates would show fewer sessions
    /// than the cap allows while claiming to have hit it.
    /// </summary>
    [Fact]
    public async Task A_duplicate_transcript_does_not_take_up_a_place_under_the_cap()
    {
        for (var index = 0; index < AgentSessionLimits.PerAgent; index++)
        {
            GivenClaudeTranscript(
                "D--Repos-Backlog",
                $"session-{index:000}",
                @"D:\Repos\Backlog",
                "main",
                Noon.AddMinutes(-index));
        }

        // The oldest of them, filed a second time under another worktree.
        GivenClaudeTranscript(
            "D--Repos-Backlog--claude-worktrees-elsewhere",
            $"session-{AgentSessionLimits.PerAgent - 1:000}",
            @"D:\Repos\Backlog\.claude\worktrees\elsewhere",
            "main",
            Noon.AddMinutes(-1));

        var catalog = await ReadAsync();

        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Sessions.Count);
        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Discovered);
        Assert.False(catalog.Capped);

        // Deduped before the cap, not after: the collapsed session is the newer file's
        // record of it, and it is still one of the hundred.
        var collapsed = Assert.Single(
            catalog.Sessions,
            session => session.Id == $"session-{AgentSessionLimits.PerAgent - 1:000}");

        Assert.Equal(@"D:\Repos\Backlog\.claude\worktrees\elsewhere", collapsed.WorkingFolder);
    }

    [Fact]
    public async Task A_copilot_descriptor_becomes_a_session_with_its_repository_and_branch()
    {
        GivenCopilotSession(
            "0012e2c7-aa39-4e43-9e57-e74a0ab62517",
            folder: @"C:\Users\jobsc\.copilot\repos\project-guidelines-mcp",
            repository: "JSdotNet/Project-Guidelines-MCP",
            branch: "main",
            created: Noon.AddDays(-22),
            updated: Noon.AddDays(-22).AddMinutes(1));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal("0012e2c7-aa39-4e43-9e57-e74a0ab62517", session.Id);
        Assert.Equal(AgentSessionKind.Copilot, session.Kind);

        // The same stamp as Claude's, from the same source: both readers are handed
        // this device's identity rather than each deciding what an environment is.
        Assert.Equal(MachineId, session.EnvironmentId);
        Assert.Equal(Machine, session.Environment);

        // Copilot records the repository, so this column is filled from what it
        // wrote rather than left empty as Claude's is.
        Assert.Equal("JSdotNet/Project-Guidelines-MCP", session.Repository);
        Assert.Equal("main", session.Branch);
        Assert.Equal("JSdotNet/Project-Guidelines-MCP", session.Title);
        Assert.Equal(@"C:\Users\jobsc\.copilot\repos\project-guidelines-mcp", session.WorkingFolder);
        Assert.Equal(Noon.AddDays(-22), session.StartedAt);
        Assert.Equal(Noon.AddDays(-22).AddMinutes(1), session.LastActivityAt);

        // Copilot leaves the folder exactly as it is when a session ends, so an old
        // descriptor is over. There is no evidence on disk that would make it
        // Stalled instead, and inventing some would be the wrong kind of helpful.
        Assert.Equal(AgentSessionState.Finished, session.State);
    }

    [Fact]
    public async Task A_copilot_session_updated_moments_ago_is_running()
    {
        GivenCopilotSession(
            "recent",
            folder: @"D:\Repos\Backlog",
            repository: "JSdotNet/Backlog",
            branch: "main",
            created: Noon.AddHours(-1),
            updated: Noon.AddMinutes(-5));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Equal(AgentSessionState.Running, session.State);
    }

    [Fact]
    public async Task Both_agents_answer_into_one_list()
    {
        GivenClaudeLiveSession("c1", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenCopilotSession("p1", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));

        var catalog = await ReadAsync();

        Assert.Equal(2, catalog.Sessions.Count);
        Assert.Empty(catalog.Unreadable);
        Assert.Equal(
            [AgentSessionKind.Claude, AgentSessionKind.Copilot],
            catalog.Sessions.Select(session => session.Kind).Order());
    }

    /// <summary>
    /// The source places each session inside a registered clone where it can:
    /// a Claude session under the Backlog clone — a worktree, here — resolves to
    /// the repository that clone was registered against, while what the agent
    /// recorded stays exactly as read. Claude recorded none, and still records
    /// none.
    /// </summary>
    [Fact]
    public async Task A_session_under_a_registered_clone_carries_the_resolved_repository_beside_the_recorded_one()
    {
        GivenClaudeLiveSession("c1", @"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenCopilotSession("p1", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));

        var catalog = await ReadAsync(new ClonesAt(("JSdotNet/Backlog", @"D:\Repos\Backlog")));

        var claude = Assert.Single(catalog.Sessions, session => session.Kind == AgentSessionKind.Claude);
        Assert.Null(claude.Repository);
        Assert.Equal("JSdotNet/Backlog", claude.ResolvedRepository);

        // Both fields, for a session whose agent did record one: the two answer
        // different questions and the source never consults one to fill the other.
        var copilot = Assert.Single(catalog.Sessions, session => session.Kind == AgentSessionKind.Copilot);
        Assert.Equal("JSdotNet/Backlog", copilot.Repository);
        Assert.Equal("JSdotNet/Backlog", copilot.ResolvedRepository);
    }

    [Fact]
    public async Task A_session_outside_every_registered_clone_is_placed_nowhere()
    {
        GivenClaudeLiveSession("c1", @"C:\Users\someone\scratch", "scratch", Noon.AddHours(-1), Noon.AddMinutes(-2));

        var session = Assert.Single((await ReadAsync(new ClonesAt(("JSdotNet/Backlog", @"D:\Repos\Backlog")))).Sessions);

        Assert.Null(session.Repository);
        Assert.Null(session.ResolvedRepository);
    }

    /// <summary>A head that composed no repository list composes no resolver, and
    /// the reading is what it always was: nothing placed, nothing failed.</summary>
    [Fact]
    public async Task Without_a_resolver_nothing_is_placed()
    {
        GivenClaudeLiveSession("c1", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Null(session.ResolvedRepository);
    }

    /// <summary>
    /// A machine with only one of the two agents installed is the ordinary case, not
    /// a failure. An absent folder must not be reported as unreadable, or the pane
    /// would carry a permanent warning on every machine that has never run Copilot.
    /// </summary>
    [Fact]
    public async Task An_agent_that_was_never_installed_is_not_an_unreadable_source()
    {
        GivenClaudeLiveSession("only", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));

        var catalog = await ReadAsync();

        Assert.Single(catalog.Sessions);
        Assert.Empty(catalog.Unreadable);
    }

    [Fact]
    public async Task Nothing_on_the_machine_is_an_empty_catalog_rather_than_a_throw()
    {
        var catalog = await ReadAsync();

        Assert.Empty(catalog.Sessions);
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>
    /// A live file being rewritten by the agent while it is read, or one that is not
    /// what this reader expects, costs its own row and nothing else.
    /// </summary>
    [Fact]
    public async Task A_live_file_that_is_not_a_session_is_skipped_rather_than_fatal()
    {
        var folder = Directory.CreateDirectory(Path.Combine(ClaudeHome, "sessions"));

        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "half-written.json"), "{\"pid\":123,\"sess", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "not-a-session.json"), "[]", TestContext.Current.CancellationToken);
        GivenClaudeLiveSession("good", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));

        var catalog = await ReadAsync();

        var session = Assert.Single(catalog.Sessions);
        Assert.Equal("good", session.Id);
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>
    /// A live file held open by the process that owns it. The same event as the
    /// half-written one above and it has to cost the same: one row. It is the
    /// <em>open</em> rather than the parse that fails here, which is why the two are
    /// separate tests — a guard around only the parse leaves this one blanking every
    /// Claude session and reporting the agent as unreadable.
    /// </summary>
    [Fact]
    public async Task A_locked_claude_live_file_costs_its_own_row_and_no_more()
    {
        GivenClaudeLiveSession("locked", @"D:\Repos\Other", "other", Noon.AddHours(-2), Noon.AddMinutes(-9), pid: 4242);
        GivenClaudeLiveSession("good", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));

        await using var _ = new FileStream(
            Path.Combine(ClaudeHome, "sessions", "4242.json"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.None);

        var catalog = await ReadAsync();

        var session = Assert.Single(catalog.Sessions);
        Assert.Equal("good", session.Id);
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>A Copilot descriptor open for writing, for the same reason and with
    /// the same answer.</summary>
    [Fact]
    public async Task A_locked_copilot_descriptor_costs_its_own_row_and_no_more()
    {
        GivenCopilotSession("locked", @"D:\Repos\Other", "JSdotNet/Other", "main", Noon.AddHours(-4), Noon.AddHours(-3));
        GivenCopilotSession("good", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));

        await using var _ = new FileStream(
            Path.Combine(CopilotHome, "session-state", "locked", "workspace.yaml"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.None);

        var catalog = await ReadAsync();

        var session = Assert.Single(catalog.Sessions);
        Assert.Equal("good", session.Id);
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>
    /// The cap is on work and on the length of a list, not on truth: every transcript
    /// costs an open and a few reads, and a developer's profile holds hundreds. What
    /// is dropped is the oldest history, which is the part a reader scanning a session
    /// list is least likely to be after — and the count of what existed comes back
    /// beside what was kept, so the surface can say so.
    /// </summary>
    [Fact]
    public async Task Only_the_most_recent_claude_sessions_are_read_and_the_rest_are_counted()
    {
        const int extra = 5;

        for (var index = 0; index < AgentSessionLimits.PerAgent + extra; index++)
        {
            GivenClaudeTranscript(
                "D--Repos-Backlog",
                $"session-{index:000}",
                @"D:\Repos\Backlog",
                "main",
                Noon.AddMinutes(-index));
        }

        var catalog = await ReadAsync();

        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Sessions.Count);
        Assert.Equal(AgentSessionLimits.PerAgent + extra, catalog.Discovered);
        Assert.True(catalog.Capped);

        // The newest survived and the oldest did not, which is the half of the cap
        // worth asserting: a cap that dropped an arbitrary set would pass a count.
        Assert.Contains(catalog.Sessions, session => session.Id == "session-000");
        Assert.DoesNotContain(
            catalog.Sessions,
            session => session.Id == $"session-{AgentSessionLimits.PerAgent + extra - 1:000}");
    }

    /// <summary>
    /// Copilot keeps a folder per session forever, so it is the agent that overruns
    /// first — on the machine this was validated against, 705 folders against Claude's
    /// 137. Its own cap is what stops one agent's history crowding the other's
    /// sessions out of a surface whose whole point is showing both.
    /// </summary>
    [Fact]
    public async Task Only_the_most_recent_copilot_sessions_are_read_and_the_rest_are_counted()
    {
        const int extra = 7;

        for (var index = 0; index < AgentSessionLimits.PerAgent + extra; index++)
        {
            GivenCopilotSession(
                $"copilot-{index:000}",
                @"D:\Repos\Backlog",
                "JSdotNet/Backlog",
                "main",
                Noon.AddDays(-2),
                Noon.AddDays(-2).AddMinutes(-index),
                descriptorWritten: Noon.AddMinutes(-index));
        }

        var catalog = await ReadAsync();

        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Sessions.Count);
        Assert.Equal(AgentSessionLimits.PerAgent + extra, catalog.Discovered);
        Assert.Contains(catalog.Sessions, session => session.Id == "copilot-000");
    }

    /// <summary>
    /// A live session is never what the cap drops. It is the row a reader opened this
    /// surface for, and there are only ever as many of them as the machine is running.
    /// </summary>
    [Fact]
    public async Task The_cap_never_costs_a_running_session()
    {
        GivenClaudeLiveSession("running-now", @"D:\Repos\Backlog", "live", Noon.AddHours(-1), Noon.AddMinutes(-1));

        for (var index = 0; index < AgentSessionLimits.PerAgent + 20; index++)
        {
            GivenClaudeTranscript(
                "D--Repos-Backlog",
                $"old-{index:000}",
                @"D:\Repos\Backlog",
                "main",
                Noon.AddMinutes(-index - 5));
        }

        var catalog = await ReadAsync();

        Assert.Contains(catalog.Sessions, session => session.Id == "running-now");
        Assert.Equal(AgentSessionLimits.PerAgent, catalog.Sessions.Count);
    }

    [Fact]
    public async Task A_list_that_fits_is_not_reported_as_capped()
    {
        GivenClaudeLiveSession("only", @"D:\Repos\Backlog", "worktree", Noon.AddHours(-1), Noon.AddMinutes(-2));

        var catalog = await ReadAsync();

        Assert.Single(catalog.Sessions);
        Assert.Equal(1, catalog.Discovered);
        Assert.False(catalog.Capped);
    }

    /// <summary>
    /// The cap is the inventory's shape and not a count's. The Dashboard asked this
    /// source with no horizon and counted what came back, and every machine with more
    /// than a hundred sessions per agent in twelve weeks showed exactly 200 — the page
    /// size, presented as a total. A reading since a horizon is everything inside it,
    /// however many that is, and is not capped by the per-agent limit at all.
    /// </summary>
    [Fact]
    public async Task A_reading_since_a_horizon_is_every_claude_session_inside_it_and_not_the_newest_hundred()
    {
        const int inside = AgentSessionLimits.PerAgent + 25;

        for (var index = 0; index < inside; index++)
        {
            GivenClaudeTranscript("D--Repos-Backlog", $"session-{index:000}", @"D:\Repos\Backlog", "main", Noon.AddHours(-index));
        }

        // One the horizon excludes, so the reading is "since" and not "everything".
        GivenClaudeTranscript("D--Repos-Backlog", "ancient", @"D:\Repos\Backlog", "main", Noon.AddDays(-30));

        var catalog = await ReadAsync(AgentSessionQuery.Since(Noon.AddDays(-7)));

        Assert.Equal(inside, catalog.Sessions.Count);
        Assert.Equal(inside, catalog.Discovered);
        Assert.False(catalog.Capped);
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == "ancient");
    }

    [Fact]
    public async Task A_reading_since_a_horizon_is_every_copilot_session_inside_it_and_not_the_newest_hundred()
    {
        const int inside = AgentSessionLimits.PerAgent + 25;

        for (var index = 0; index < inside; index++)
        {
            GivenCopilotSession(
                $"copilot-{index:000}",
                @"D:\Repos\Backlog",
                "JSdotNet/Backlog",
                "main",
                Noon.AddDays(-2),
                Noon.AddHours(-index),
                descriptorWritten: Noon.AddHours(-index));
        }

        GivenCopilotSession(
            "ancient",
            @"D:\Repos\Backlog",
            "JSdotNet/Backlog",
            "main",
            Noon.AddDays(-31),
            Noon.AddDays(-30),
            descriptorWritten: Noon.AddDays(-30));

        var catalog = await ReadAsync(AgentSessionQuery.Since(Noon.AddDays(-7)));

        Assert.Equal(inside, catalog.Sessions.Count);
        Assert.Equal(inside, catalog.Discovered);
        Assert.False(catalog.Capped);
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == "ancient");
    }

    /// <summary>A file's timestamp is the instant the horizon is decided on, and a
    /// transcript written exactly at the horizon is inside it — a window's start is
    /// closed, and a reading that excluded it would disagree with the surface's own
    /// scoping by one session on the boundary.</summary>
    [Fact]
    public async Task A_transcript_written_exactly_at_the_horizon_is_inside_it()
    {
        var horizon = Noon.AddDays(-7);

        GivenClaudeTranscript("D--Repos-Backlog", "on-the-edge", @"D:\Repos\Backlog", "main", horizon);
        GivenClaudeTranscript("D--Repos-Backlog", "just-before", @"D:\Repos\Backlog", "main", horizon.AddSeconds(-1));

        var catalog = await ReadAsync(AgentSessionQuery.Since(horizon));

        var session = Assert.Single(catalog.Sessions);
        Assert.Equal("on-the-edge", session.Id);
    }

    /// <summary>The parameterless read is the inventory's reading, exactly as before:
    /// a caller that never learned about horizons gets the newest per agent.</summary>
    [Fact]
    public async Task The_parameterless_read_is_the_newest_per_agent()
    {
        for (var index = 0; index < AgentSessionLimits.PerAgent + 1; index++)
        {
            GivenClaudeTranscript("D--Repos-Backlog", $"session-{index:000}", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-index));
        }

        var plain = await ReadAsync();
        var newest = await ReadAsync(AgentSessionQuery.Newest);

        Assert.Equal(AgentSessionLimits.PerAgent, plain.Sessions.Count);
        Assert.Equal(plain.Sessions.Select(session => session.Id), newest.Sessions.Select(session => session.Id));
        Assert.True(plain.Capped);
    }

    /// <summary>
    /// The turn count is how many human turns the person took
    /// (<c>.devbook/domain/sessions/domain.md#human-turn</c>), and this fixture is built
    /// so that every cheaper way of arriving at a number gets a different one.
    /// <para>
    /// A substring count over-reads on the assistant line quoting a transcript back.
    /// Counting root user lines over-reads on the tool results, the injected skill body
    /// and the subagent's task prompt. Counting prompts — <c>promptSource</c> present —
    /// over-reads on the one automation sent and the task notification, and under-reads
    /// on the answer to the agent's question, which carries no prompt source. A question
    /// the tool refused before it reached the person is not answered, and a scheduled
    /// run's opening prompt is not the person's though the app marks it <c>human</c>.
    /// </para>
    /// <para>
    /// What survives is three: the typed prompt, the one with a pasted image beside its
    /// text, and the answer. The count is the same classification the activity record
    /// lifts its human turns with, so the two are asserted equal.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_transcript_counts_its_human_turns_and_nothing_else()
    {
        string[] lines =
        [
            """{"type":"queue-operation","operation":"enqueue","content":"a queued prompt"}""",
            """{"parentUuid":null,"isSidechain":false,"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","promptSource":"sdk","origin":{"kind":"human"},"timestamp":"2026-03-02T09:00:00Z","message":{"role":"user","content":"the first prompt"},"uuid":"1"}""",
            """{"type":"assistant","timestamp":"2026-03-02T09:00:05Z","message":{"role":"assistant","content":[{"type":"text","text":"a transcript line looks like {\"type\":\"user\",\"message\":{}} and that is why"}]}}""",
            """{"type":"user","isSidechain":false,"timestamp":"2026-03-02T09:00:10Z","toolUseResult":{"files":2},"message":{"role":"user","content":[{"tool_use_id":"toolu_01","type":"tool_result","content":"src/one.cs"}]}}""",
            """{"type":"user","isSidechain":false,"promptSource":"sdk","timestamp":"2026-03-02T09:01:00Z","message":{"role":"user","content":"a prompt automation sent"}}""",
            """{"type":"user","isSidechain":false,"promptSource":"system","origin":{"kind":"task-notification"},"timestamp":"2026-03-02T09:02:00Z","message":{"role":"user","content":"<task-notification>a background task finished</task-notification>"}}""",
            """{"type":"assistant","timestamp":"2026-03-02T09:03:00Z","message":{"role":"assistant","content":[{"type":"tool_use","id":"toolu_ask","name":"AskUserQuestion","input":{}}]}}""",
            """{"type":"user","isSidechain":false,"timestamp":"2026-03-02T09:05:00Z","message":{"role":"user","content":[{"tool_use_id":"toolu_ask","type":"tool_result","content":"the person's answer"}]}}""",
            """{"type":"assistant","timestamp":"2026-03-02T09:06:00Z","message":{"role":"assistant","content":[{"type":"tool_use","id":"toolu_refused","name":"AskUserQuestion","input":{}}]}}""",
            """{"type":"user","isSidechain":false,"timestamp":"2026-03-02T09:06:00Z","message":{"role":"user","content":[{"tool_use_id":"toolu_refused","type":"tool_result","content":"<tool_use_error>no person to ask</tool_use_error>"}]}}""",
            """{"type":"attachment","timestamp":"2026-03-02T09:07:00Z","attachment":{"type":"user","content":"an attached file, filed under a line that is not a turn"}}""",
            """{"type":"user","isMeta":true,"isSidechain":false,"timestamp":"2026-03-02T09:08:00Z","message":{"role":"user","content":[{"type":"text","text":"Base directory for this skill: C:\\Users\\x"}]}}""",
            """{"type":"user","isSidechain":false,"promptSource":"sdk","origin":{"kind":"human"},"timestamp":"2026-03-02T09:10:00Z","message":{"role":"user","content":[{"type":"image","source":{"type":"base64","media_type":"image/png","data":"iVBOR"}},{"type":"text","text":"the second prompt"}]}}""",
            """{"type":"user","isSidechain":true,"timestamp":"2026-03-02T09:11:00Z","message":{"role":"user","content":"a subagent's own task prompt, written by an agent"}}""",
            """{"type":"user","isSidechain":false,"promptSource":"sdk","origin":{"kind":"human"},"timestamp":"2026-03-02T09:12:00Z","message":{"role":"user","content":"<scheduled-task name=\"nightly\">run the sweep</scheduled-task>"}}"""
        ];

        GivenClaudeTranscriptOf("D--Repos-Backlog", "counted", Noon.AddHours(-1), lines);

        var session = Assert.Single((await ReadAsync()).Sessions);

        var events = new ClaudeTranscriptEvents();
        foreach (var line in lines) events.Observe(line);
        var humanTurns = events.Events.Where(turn => turn.IsHumanTurn).Select(turn => turn.At).Distinct().Count();

        Assert.Equal(3, humanTurns);
        Assert.Equal(humanTurns, session.TurnCount);
    }

    /// <summary>
    /// A transcript that records prompts but none the person made — automation's, and a
    /// build that wrote no <c>origin</c> to say who made a turn. No human turn is recorded,
    /// so the count is absent like the activity record's human turns, never a 0 the
    /// transcript did not state.
    /// </summary>
    [Fact]
    public async Task A_transcript_that_records_no_human_turn_has_no_turn_count()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "automated",
            Noon.AddHours(-2),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","promptSource":"sdk","timestamp":"2026-03-02T09:00:00Z","message":{"role":"user","content":"a headless probe"}}""",
            """{"type":"assistant","timestamp":"2026-03-02T09:00:05Z","message":{"role":"assistant","content":[{"type":"text","text":"done"}]}}""",
            """{"type":"user","promptSource":"system","origin":{"kind":"task-notification"},"timestamp":"2026-03-02T09:01:00Z","message":{"role":"user","content":"<task-notification>done</task-notification>"}}""");

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Null(session.TurnCount);
    }

    /// <summary>
    /// A transcript the person never spoke in — a prompt queued and never sent, a
    /// session that opened and closed. Null rather than 0, because 0 is a count and a
    /// count is a claim: it would say someone sat here and said nothing, when what the
    /// file supports is that there is nothing here to count.
    /// </summary>
    [Fact]
    public async Task A_transcript_with_nothing_the_person_said_has_no_turn_count()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "silent",
            Noon.AddHours(-2),
            """{"type":"queue-operation","operation":"enqueue","content":"never sent"}""",
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main"}""",
            """{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"hello"}]}}""");

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Null(session.TurnCount);
    }

    /// <summary>
    /// A file of things that are not JSON at all. The count is null and the session is
    /// still a row: a transcript this reader cannot make sense of costs the facts it
    /// would have read out of it, and nothing else.
    /// </summary>
    [Fact]
    public async Task A_malformed_transcript_has_no_turn_count_and_is_still_a_session()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "malformed",
            Noon.AddHours(-3),
            "not json at all",
            "{ truncated because the disk filled",
            "\"type\":\"user\" but not an object");

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        Assert.Equal("malformed", session.Id);
        Assert.Null(session.TurnCount);
        Assert.Empty(catalog.Unreadable);
    }

    /// <summary>
    /// A transcript held open by the agent still appending to it. Counting turns reads
    /// the whole file where the folder needed only its head, so this reader now runs a
    /// race it used to run a fortieth of — and the answer has to stay the size of the
    /// problem. One row keeps its place with a null count, the other rows are
    /// untouched, and Claude is not named as an unreadable source, which is what would
    /// happen if the count were allowed to throw out of here.
    /// <para>
    /// A partial count is the wrong answer rather than a nearly-right one: a file
    /// interrupted at line nine of ninety reports a number lower than the truth with
    /// nothing on the row to say so, and a reader comparing two sessions would be
    /// comparing one real number against one artefact of a lost race.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_locked_transcript_has_no_turn_count_and_costs_no_other_row()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "locked",
            Noon.AddHours(-1),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"the prompt nobody can read"}}""");

        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "readable",
            Noon.AddHours(-2),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","origin":{"kind":"human"},"timestamp":"2026-03-02T09:00:00Z","message":{"role":"user","content":"a prompt"}}""");

        await using var _ = new FileStream(
            Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog", "locked.jsonl"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.None);

        var catalog = await ReadAsync();

        Assert.Equal(2, catalog.Sessions.Count);
        Assert.Empty(catalog.Unreadable);
        Assert.Null(Assert.Single(catalog.Sessions, session => session.Id == "locked").TurnCount);
        Assert.Equal(1, Assert.Single(catalog.Sessions, session => session.Id == "readable").TurnCount);
    }

    /// <summary>
    /// What a session spawned is not a session. Claude files a transcript at
    /// <c>projects/&lt;slug&gt;/&lt;id&gt;.jsonl</c> and gives that session a folder of its
    /// own beside it for everything it ran: a sidechain transcript per subagent, and a
    /// <c>journal.jsonl</c> of started/result records per Workflow run.
    /// <para>
    /// The journal is the one that shows: it states no <c>cwd</c> and no
    /// <c>gitBranch</c> anywhere, so it surfaced as a row called <c>journal</c> with a
    /// blank folder and no branch. The sidechain beside it is the same defect and the
    /// harder one to see — it states the <em>spawning</em> session's id, cwd and branch,
    /// so it renders as a plausible session that never existed, and there were 1,135 of
    /// those against 460 real transcripts on the profile this was found on.
    /// </para>
    /// <para>
    /// So the fixture asserts through <see cref="SessionReading.Discovered"/> as well as
    /// through the rows. Discovered is how many sessions there were before the cap, and
    /// it is read off the same set — a rule that filtered only what gets rendered would
    /// leave the subtitle counting files that no row is allowed to show.
    /// </para>
    /// <para>
    /// Both spellings are here on purpose. A Workflow's subagent is filed under
    /// <c>subagents/workflows/wf_&lt;id&gt;/</c> and a directly spawned one under
    /// <c>subagents/</c>, and a rule that recognised only the deeper path would pass this
    /// test while leaving the commoner case in the list.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Files_a_session_spawned_are_not_sessions_of_their_own()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "0d377e3f-9687-4e7b-9a64-15f7d8b19053",
            Noon.AddHours(-4),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"the prompt"}}""");

        // Written after the session's own transcript, so a walk that admits it puts it
        // at the top of the list rather than somewhere a lenient assertion could miss.
        GivenClaudeFileSpawnedBy(
            "D--Repos-Backlog",
            "0d377e3f-9687-4e7b-9a64-15f7d8b19053",
            "subagents/workflows/wf_b0b8ae23-828/journal.jsonl",
            Noon.AddHours(-1),
            """{"type":"started","key":"v2:d68dfac77245080a","agentId":"a16156d26373fd0e8"}""",
            """{"type":"result","key":"v2:d68dfac77245080a","agentId":"a16156d26373fd0e8","result":{"summary":"the finding"}}""");

        GivenClaudeFileSpawnedBy(
            "D--Repos-Backlog",
            "0d377e3f-9687-4e7b-9a64-15f7d8b19053",
            "subagents/workflows/wf_b0b8ae23-828/agent-a16156d26373fd0e8.jsonl",
            Noon.AddHours(-2),
            """{"parentUuid":null,"isSidechain":true,"agentId":"a16156d26373fd0e8","sessionId":"0d377e3f-9687-4e7b-9a64-15f7d8b19053","cwd":"D:\\Repos\\Backlog","gitBranch":"main","type":"user","message":{"role":"user","content":"the task prompt, written by an agent"}}""");

        GivenClaudeFileSpawnedBy(
            "D--Repos-Backlog",
            "0d377e3f-9687-4e7b-9a64-15f7d8b19053",
            "subagents/agent-ae40b7e4276d8b85d.jsonl",
            Noon.AddHours(-3),
            """{"parentUuid":null,"isSidechain":true,"agentId":"ae40b7e4276d8b85d","sessionId":"0d377e3f-9687-4e7b-9a64-15f7d8b19053","cwd":"D:\\Repos\\Backlog","gitBranch":"main","type":"user","message":{"role":"user","content":"another task prompt"}}""");

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        Assert.Equal("0d377e3f-9687-4e7b-9a64-15f7d8b19053", session.Id);
        Assert.Equal(@"D:\Repos\Backlog", session.WorkingFolder);
        Assert.Equal(1, catalog.Discovered);
    }

    /// <summary>
    /// A running session's own file says nothing about how much has been said in it or
    /// which branch it is on, so both come from the transcript the dedupe has already
    /// matched to it. The row stays the live one — that file is still the better record
    /// of what the session is called and where it is — carrying the two facts only the
    /// transcript holds.
    /// <para>
    /// The branch is asserted here rather than left to the history tests, because a
    /// running session is the row a reader opened this surface for and it is the one
    /// whose branch was silently dropped: the transcript was already being opened for
    /// the count, and the branch it also answered went on the floor. It is not a
    /// cosmetic loss — <c>SessionRecordMapping.ToRecord</c> puts this field on the wire,
    /// so a null here is a null in every other machine's session log.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_live_session_takes_its_turn_count_and_branch_from_its_own_transcript()
    {
        GivenClaudeLiveSession("shared", @"D:\Repos\Backlog", "live one", Noon.AddHours(-1), Noon.AddMinutes(-3));

        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "shared",
            Noon.AddMinutes(-3),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","origin":{"kind":"human"},"timestamp":"2026-03-02T09:00:00Z","message":{"role":"user","content":"the first prompt"}}""",
            """{"type":"user","timestamp":"2026-03-02T09:00:10Z","message":{"role":"user","content":[{"tool_use_id":"toolu_01","type":"tool_result","content":"a file"}]}}""",
            """{"type":"user","origin":{"kind":"human"},"timestamp":"2026-03-02T09:05:00Z","message":{"role":"user","content":"the second prompt"}}""");

        var catalog = await ReadAsync();
        var session = Assert.Single(catalog.Sessions);

        Assert.Equal(AgentSessionState.Running, session.State);
        Assert.Equal("live one", session.Title);
        Assert.Equal(2, session.TurnCount);
        Assert.Equal("main", session.Branch);

        // The folder still comes from the live file. Both files state one, and the live
        // file's is the current one: a session resumed somewhere else keeps the folder
        // its transcript's header stated, which is where it started rather than where
        // it is.
        Assert.Equal(@"D:\Repos\Backlog", session.WorkingFolder);

        // Still one session. Taking a fact off the transcript must not also list it.
        Assert.Equal(1, catalog.Discovered);
    }

    /// <summary>
    /// A session registered as live before it has written a transcript. Null on both
    /// counts, because the live file holds nothing to count and states no branch, and
    /// this reader does not answer a question it was not told the answer to.
    /// <para>
    /// The branch is the one worth asserting rather than assuming: a folder is right
    /// there on the live file and a leaf that looks like a worktree name is the obvious
    /// thing to reach for, but a branch derived from a path is a guess that arrives on
    /// another machine indistinguishable from a recorded one.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_live_session_with_no_transcript_yet_has_no_turn_count_or_branch()
    {
        GivenClaudeLiveSession("fresh", @"D:\Repos\Backlog", "just started", Noon.AddMinutes(-1), Noon);

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Null(session.TurnCount);
        Assert.Null(session.Branch);
    }

    /// <summary>
    /// Copilot records no turn or message count anywhere this reader looks, so a
    /// Copilot row's count is absent — Copilot's silence rather than this reader's
    /// laziness, the same shape as the liveness marker it also does not write.
    /// <para>
    /// Asserted rather than left implicit, because "no count" is a fact about the
    /// source that a later reader will otherwise take for a gap to be filled in from
    /// timestamps or file sizes. Either of those would be an invented number wearing a
    /// real one's name.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_copilot_session_has_no_turn_count()
    {
        GivenCopilotSession(
            "0012e2c7-aa39-4e43-9e57-e74a0ab62517",
            folder: @"D:\Repos\Backlog",
            repository: "JSdotNet/Backlog",
            branch: "main",
            created: Noon.AddHours(-4),
            updated: Noon.AddMinutes(-5));

        var session = Assert.Single((await ReadAsync()).Sessions);

        Assert.Null(session.TurnCount);
    }

    /// <summary>
    /// Everything this source produces was read off this machine's own disk, so every
    /// row says <see cref="AgentSessionOrigin.Local"/> — the live file, the transcript
    /// and the Copilot descriptor alike. A row here saying otherwise would have come
    /// from a source that is not this one.
    /// </summary>
    [Fact]
    public async Task Every_session_this_source_produces_is_stamped_local()
    {
        GivenClaudeLiveSession("live", @"D:\Repos\Backlog", "running", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenClaudeTranscript("D--Repos-Backlog", "past", @"D:\Repos\Backlog", "main", Noon.AddHours(-5));
        GivenCopilotSession("copilot", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));

        var catalog = await ReadAsync();

        Assert.Equal(3, catalog.Sessions.Count);
        Assert.All(catalog.Sessions, session => Assert.Equal(AgentSessionOrigin.Local, session.Origin));
    }

    // --- The timestamps reading -----------------------------------------------

    /// <summary>
    /// The reading for a consumer that needs to know when and in what state, and
    /// nothing a transcript has to be opened for: the same sessions, the same ids,
    /// states and times as a full reading of the same profile — and not one transcript
    /// opened, live or past.
    /// </summary>
    [Fact]
    public async Task A_timestamps_reading_opens_no_transcript_and_answers_the_same_times_and_states()
    {
        GivenClaudeLiveSession("live", @"D:\Repos\Backlog", "running", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "live",
            Noon.AddMinutes(-2),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"a prompt"}}""");
        GivenClaudeTranscript("D--Repos-Backlog", "past", @"D:\Repos\Backlog", "main", Noon.AddHours(-5));
        GivenClaudeTranscript("D--Repos-Backlog", "older", @"D:\Repos\Backlog", "feature", Noon.AddHours(-9));
        GivenCopilotSession("copilot", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));

        var opens = 0;
        var source = new LocalAgentSessionSource(
            ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon), facts: null, repositories: null,
            path =>
            {
                opens++;

                return TranscriptTail.OpenShared(path);
            });

        var full = await ReadAsync(AgentSessionQuery.Newest);
        var timestamps = await source.GetSessionsAsync(AgentSessionQuery.Newest.TimestampsOnly(), TestContext.Current.CancellationToken);

        Assert.Equal(0, opens);
        Assert.Equal(full.Discovered, timestamps.Discovered);
        Assert.Equal(
            full.Sessions.Select(Timing).Order(StringComparer.Ordinal),
            timestamps.Sessions.Select(Timing).Order(StringComparer.Ordinal));

        static string Timing(AgentSession session) =>
            $"{session.Id} {session.Kind} {session.State} {session.StartedAt:O} {session.LastActivityAt:O}";
    }

    /// <summary>What only a transcript knows is absent from a timestamps reading, never
    /// guessed: no folder, branch, count, entry point or work, and the short id for a
    /// title where the folder would have named it.</summary>
    [Fact]
    public async Task A_timestamps_reading_states_nothing_only_a_transcript_knows()
    {
        GivenClaudeLiveSession("live", @"D:\Repos\Backlog", "running", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "live",
            Noon.AddMinutes(-2),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"a prompt"}}""");
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "5f1c9a2e-past",
            Noon.AddHours(-5),
            """{"type":"system","entrypoint":"cli"}""",
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"a prompt"}}""");

        var catalog = await ReadAsync(AgentSessionQuery.Since(Noon.AddDays(-1)).TimestampsOnly());

        var live = Assert.Single(catalog.Sessions, session => session.Id == "live");
        Assert.Null(live.Branch);
        Assert.Null(live.TurnCount);
        Assert.Equal("running", live.Title);

        var past = Assert.Single(catalog.Sessions, session => session.Id == "5f1c9a2e-past");
        Assert.Equal(string.Empty, past.WorkingFolder);
        Assert.Equal("5f1c9a2e", past.Title);
        Assert.Null(past.Branch);
        Assert.Null(past.TurnCount);
        Assert.Null(past.Entrypoint);
        Assert.Null(past.PullRequests);
        Assert.Null(past.ModelUsage);
    }

    /// <summary>The depth is a property of a reading and not a third shape: either
    /// shape can be asked for thinly, keeping its horizon, and nothing asked for the
    /// usual way is thin.</summary>
    [Fact]
    public void The_timestamps_depth_keeps_the_shape_it_was_asked_of()
    {
        var horizon = Noon.AddDays(-7);

        Assert.Equal(AgentSessionDetail.Full, AgentSessionQuery.Newest.Detail);
        Assert.Equal(AgentSessionDetail.Full, AgentSessionQuery.Since(horizon).Detail);

        var newest = AgentSessionQuery.Newest.TimestampsOnly();
        Assert.True(newest.IsNewest);
        Assert.Equal(AgentSessionDetail.Timestamps, newest.Detail);

        var since = AgentSessionQuery.Since(horizon).TimestampsOnly();
        Assert.Equal(horizon, since.Horizon);
        Assert.Equal(AgentSessionDetail.Timestamps, since.Detail);
    }

    // --- The Claude desktop app's session store --------------------------------

    /// <summary>
    /// The desktop app keeps sessions open in its sidebar long after they stop being
    /// among the newest hundred, and an open session is never dropped by the cap — the
    /// rule live sessions already have. An archived one beyond the cap is dropped like
    /// any other, and both are counted.
    /// </summary>
    [Fact]
    public async Task An_open_session_beyond_the_cap_is_still_listed_and_an_archived_one_is_not()
    {
        for (var index = 0; index < AgentSessionLimits.PerAgent; index++)
        {
            GivenClaudeTranscript("D--Repos-Backlog", $"session-{index:000}", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-index));
        }

        GivenClaudeTranscript("D--Repos-Backlog", "open-old", @"D:\Repos\Backlog", "main", Noon.AddDays(-30));
        GivenClaudeTranscript("D--Repos-Backlog", "archived-old", @"D:\Repos\Backlog", "main", Noon.AddDays(-31));
        GivenDesktopRecord("local_open", "open-old", archived: false);
        GivenDesktopRecord("local_archived", "archived-old", archived: true);

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        var open = Assert.Single(catalog.Sessions, session => session.Id == "open-old");
        Assert.Equal(false, open.Archived);
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == "archived-old");

        // Every one of the hundred newest is still there: the open session took no
        // place from them.
        Assert.Equal(AgentSessionLimits.PerAgent + 1, catalog.Sessions.Count);
        Assert.Equal(AgentSessionLimits.PerAgent + 2, catalog.Discovered);
        Assert.True(catalog.Capped);
    }

    /// <summary>
    /// The catalog says how many open sessions it lists past the cap: those older than
    /// a session the cap dropped. An open session newer than everything dropped is among
    /// the most recent anyway and is not counted; nothing is counted without a cap.
    /// </summary>
    [Fact]
    public async Task The_catalog_counts_the_open_sessions_listed_only_because_they_are_open()
    {
        for (var index = 0; index < AgentSessionLimits.PerAgent; index++)
        {
            GivenClaudeTranscript("D--Repos-Backlog", $"session-{index:000}", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-index));
        }

        GivenClaudeTranscript("D--Repos-Backlog", "dropped", @"D:\Repos\Backlog", "main", Noon.AddDays(-10));
        GivenClaudeTranscript("D--Repos-Backlog", "open-recent", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-30));
        GivenClaudeTranscript("D--Repos-Backlog", "open-old", @"D:\Repos\Backlog", "main", Noon.AddDays(-30));
        GivenDesktopRecord("local_recent", "open-recent", archived: false);
        GivenDesktopRecord("local_old", "open-old", archived: false);

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        Assert.True(catalog.Capped);
        Assert.Equal(AgentSessionLimits.PerAgent + 2, catalog.Sessions.Count);
        Assert.Equal(1, catalog.OpenBeyondCap);
    }

    [Fact]
    public async Task Without_a_cap_no_open_session_is_counted_beyond_it()
    {
        GivenClaudeTranscript("D--Repos-Backlog", "open-old", @"D:\Repos\Backlog", "main", Noon.AddDays(-30));
        GivenDesktopRecord("local_old", "open-old", archived: false);

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        Assert.False(catalog.Capped);
        Assert.Equal(0, catalog.OpenBeyondCap);
    }

    /// <summary>Unknown is never open. A Claude session the desktop app holds no record
    /// of reads null, and so does every Copilot session, whatever the store says about
    /// an id that happens to match.</summary>
    [Fact]
    public async Task A_session_with_no_desktop_record_is_neither_archived_nor_open()
    {
        GivenClaudeTranscript("D--Repos-Backlog", "cli-only", @"D:\Repos\Backlog", "main", Noon.AddHours(-2));
        GivenClaudeTranscript("D--Repos-Backlog", "desktop", @"D:\Repos\Backlog", "main", Noon.AddHours(-3));
        GivenCopilotSession("copilot", @"D:\Repos\Backlog", "JSdotNet/Backlog", "main", Noon.AddHours(-3), Noon.AddHours(-2));
        GivenDesktopRecord("local_desktop", "desktop", archived: true, scheduledTask: "nightly-sweep");
        GivenDesktopRecord("local_copilot", "copilot", archived: false);

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        var cliOnly = Assert.Single(catalog.Sessions, session => session.Id == "cli-only");
        Assert.Null(cliOnly.Archived);
        Assert.Null(cliOnly.ScheduledTask);
        Assert.Null(cliOnly.DesktopTitle);
        Assert.Null(cliOnly.DesktopSessionId);

        var desktop = Assert.Single(catalog.Sessions, session => session.Id == "desktop");
        Assert.Equal(true, desktop.Archived);
        Assert.Equal("nightly-sweep", desktop.ScheduledTask);
        Assert.Equal("a title", desktop.DesktopTitle);
        Assert.Equal("local_desktop", desktop.DesktopSessionId);
        Assert.NotEqual("a title", desktop.Title);

        var copilot = Assert.Single(catalog.Sessions, session => session.Kind == AgentSessionKind.Copilot);
        Assert.Null(copilot.Archived);
        Assert.Null(copilot.ScheduledTask);
        Assert.Null(copilot.DesktopTitle);
    }

    /// <summary>A session another started carries the sidebar name of the one that
    /// started it, from the record the desktop app names as <c>spawnedFrom</c>; a parent
    /// the store holds no record of names nothing.</summary>
    [Fact]
    public async Task A_started_session_carries_its_parents_sidebar_title()
    {
        GivenClaudeTranscript("D--Repos-Backlog", "run", @"D:\Repos\Backlog", "main", Noon.AddHours(-3));
        GivenClaudeTranscript("D--Repos-Backlog", "entry", @"D:\Repos\Backlog", "main", Noon.AddHours(-2));
        GivenClaudeTranscript("D--Repos-Backlog", "orphan", @"D:\Repos\Backlog", "main", Noon.AddHours(-2));
        GivenDesktopRecord("local_run", "run", archived: false, title: "+knowledge-events:execute-plan");
        GivenDesktopRecord("local_entry", "entry", archived: false, title: "13 - Move the Events layer", spawnedFrom: "local_run");
        GivenDesktopRecord("local_orphan", "orphan", archived: false, title: "2 - Gone", spawnedFrom: "local_gone");

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        Assert.Equal("+knowledge-events:execute-plan", Assert.Single(catalog.Sessions, session => session.Id == "entry").ParentDesktopTitle);
        Assert.Null(Assert.Single(catalog.Sessions, session => session.Id == "orphan").ParentDesktopTitle);
        Assert.Null(Assert.Single(catalog.Sessions, session => session.Id == "run").ParentDesktopTitle);
    }

    /// <summary>
    /// Open is not live. An open session whose process the desktop app ended has no
    /// live marker and reads Finished; one with a marker keeps the state its marker
    /// gives it. The desktop record moves neither.
    /// </summary>
    [Fact]
    public async Task An_open_session_keeps_the_state_its_liveness_evidence_gives_it()
    {
        GivenClaudeTranscript("D--Repos-Backlog", "idle", @"D:\Repos\Backlog", "main", Noon.AddHours(-5));
        GivenClaudeLiveSession("running", @"D:\Repos\Backlog", "running", Noon.AddHours(-1), Noon.AddMinutes(-2));
        GivenClaudeLiveSession("stalled", @"D:\Repos\Backlog", "stalled", Noon.AddHours(-9), Noon.AddHours(-2));
        GivenDesktopRecord("local_idle", "idle", archived: false);
        GivenDesktopRecord("local_running", "running", archived: false);
        GivenDesktopRecord("local_stalled", "stalled", archived: false);

        var catalog = await ReadWithDesktopAsync(AgentSessionQuery.Newest);

        Assert.Equal(
            ["idle Finished False", "running Running False", "stalled Stalled False"],
            catalog.Sessions
                .Select(session => $"{session.Id} {session.State} {session.Archived}")
                .Order(StringComparer.Ordinal));
    }

    /// <summary>A live marker names its desktop record too, as <c>hostSessionId</c>. A
    /// running session no record names by its CLI id is found by that before it is
    /// concluded to have no record.</summary>
    [Fact]
    public async Task A_running_session_is_matched_to_its_desktop_record_by_its_host_session()
    {
        GivenClaudeLiveSession("resumed", @"D:\Repos\Backlog", "resumed", Noon.AddHours(-1), Noon.AddMinutes(-2), hostSessionId: "local_host");
        GivenDesktopRecord("local_host", "an-earlier-cli-id", archived: false, scheduledTask: "morning-brief");

        var session = Assert.Single((await ReadWithDesktopAsync(AgentSessionQuery.Newest)).Sessions, session => session.Id == "resumed");

        Assert.Equal(false, session.Archived);
        Assert.Equal("morning-brief", session.ScheduledTask);
    }

    /// <summary>The depth decides which fields a session carries and never which
    /// sessions are listed: a timestamps reading lists the open sessions the cap would
    /// otherwise drop, stamped as a full one stamps them.</summary>
    [Fact]
    public async Task A_timestamps_reading_lists_the_same_sessions_open_ones_included()
    {
        for (var index = 0; index < AgentSessionLimits.PerAgent; index++)
        {
            GivenClaudeTranscript("D--Repos-Backlog", $"session-{index:000}", @"D:\Repos\Backlog", "main", Noon.AddMinutes(-index));
        }

        GivenClaudeTranscript("D--Repos-Backlog", "open-old", @"D:\Repos\Backlog", "main", Noon.AddDays(-30));
        GivenDesktopRecord("local_open", "open-old", archived: false, scheduledTask: "nightly-sweep");

        var full = await ReadWithDesktopAsync(AgentSessionQuery.Newest);
        var timestamps = await ReadWithDesktopAsync(AgentSessionQuery.Newest.TimestampsOnly());

        Assert.Equal(full.Discovered, timestamps.Discovered);
        Assert.Equal(
            full.Sessions.Select(Stamped).Order(StringComparer.Ordinal),
            timestamps.Sessions.Select(Stamped).Order(StringComparer.Ordinal));
        Assert.Contains(timestamps.Sessions, session => session.Id == "open-old" && session.Archived == false);

        static string Stamped(AgentSession session) => $"{session.Id} {session.Archived} {session.ScheduledTask}";
    }

    private string DesktopHome => Path.Combine(_root, "claude-code-sessions");

    private Task<AgentSessionCatalog> ReadWithDesktopAsync(AgentSessionQuery query) =>
        new LocalAgentSessionSource(ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon), desktopHome: DesktopHome)
            .GetSessionsAsync(query, TestContext.Current.CancellationToken);

    /// <summary>A record in the desktop app's store, in the store's own layout and with
    /// the keys it writes — a blob among them, because a real record is mostly blob.</summary>
    private void GivenDesktopRecord(
        string desktopId,
        string cliSessionId,
        bool? archived,
        string? scheduledTask = null,
        string title = "a title",
        string? spawnedFrom = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(DesktopHome, "account", "org"));
        var path = Path.Combine(folder.FullName, $"{desktopId}.json");
        var flag = archived is { } value ? $""","isArchived":{(value ? "true" : "false")}""" : string.Empty;
        var task = scheduledTask is null ? string.Empty : $""","scheduledTaskId":"{scheduledTask}" """.TrimEnd();
        var parent = spawnedFrom is null ? string.Empty : $$""","spawnedFrom":{"sessionId":"{{spawnedFrom}}","taskId":"task_1"}""";

        File.WriteAllText(path, $$"""
            {"sessionId":"{{desktopId}}","cliSessionId":"{{cliSessionId}}","cwd":"D:\\Repos\\Backlog","toolSurfaceSnapshot":{"tools":[{"name":"a","isArchived":true}]},"lastActivityAt":{{Noon.AddHours(-1).ToUnixTimeMilliseconds()}}{{flag}}{{task}}{{parent}},"title":"{{title}}"}
            """);
        File.SetLastWriteTimeUtc(path, Noon.UtcDateTime.AddHours(-1));
    }

    // --- The transcript facts cache ------------------------------------------

    /// <summary>
    /// The saving the cache exists for, proved the only way a unit test can: the
    /// remembered facts disagree with the file, and the remembered ones are what
    /// the row shows. Had the transcript been opened, the count would be one.
    /// </summary>
    [Fact]
    public async Task A_transcript_the_cache_remembers_is_not_opened()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "remembered",
            Noon.AddHours(-1),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"one prompt"}}""");

        var transcript = new FileInfo(Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog", "remembered.jsonl"));
        var facts = new RememberingFacts();
        facts.Write(
            transcript.FullName,
            transcript.Length,
            new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero),
            new TranscriptFacts(@"D:\Repos\Elsewhere", "feature/remembered", 42));

        var session = Assert.Single((await ReadAsync(facts)).Sessions);

        Assert.Equal(42, session.TurnCount);
        Assert.Equal("feature/remembered", session.Branch);
        Assert.Equal(@"D:\Repos\Elsewhere", session.WorkingFolder);
    }

    /// <summary>A transcript that grew since it was remembered is read again, and
    /// what was read replaces what was remembered.</summary>
    [Fact]
    public async Task A_transcript_that_changed_since_it_was_remembered_is_read_again()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "grown",
            Noon.AddHours(-1),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","origin":{"kind":"human"},"timestamp":"2026-03-02T09:00:00Z","message":{"role":"user","content":"one prompt"}}""",
            """{"type":"user","isSidechain":false,"origin":{"kind":"human"},"timestamp":"2026-03-02T09:05:00Z","message":{"role":"user","content":"another"}}""");

        var transcript = new FileInfo(Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog", "grown.jsonl"));
        var facts = new RememberingFacts();

        // Remembered at a shorter length: the file has been appended to since.
        facts.Write(
            transcript.FullName,
            transcript.Length - 10,
            new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero),
            new TranscriptFacts(@"D:\Repos\Backlog", "main", 1));

        var session = Assert.Single((await ReadAsync(facts)).Sessions);

        Assert.Equal(2, session.TurnCount);
        Assert.Equal(2, facts.TryRead(transcript.FullName, transcript.Length, new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero))!.Turns);
    }

    [Fact]
    public async Task A_transcript_read_in_full_is_remembered_for_next_time()
    {
        GivenClaudeTranscript("D--Repos-Backlog", "fresh", @"D:\Repos\Backlog", "main", Noon.AddHours(-5));

        var facts = new RememberingFacts();
        _ = await ReadAsync(facts);

        var transcript = new FileInfo(Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog", "fresh.jsonl"));
        var remembered = facts.TryRead(transcript.FullName, transcript.Length, new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero));

        Assert.NotNull(remembered);
        Assert.Equal(@"D:\Repos\Backlog", remembered.Folder);
        Assert.Equal("main", remembered.Branch);
        Assert.Null(remembered.Turns);
    }

    /// <summary>The one outcome that must not be written down: a read cut short by
    /// the agent holding the file. Its null is honest today and would be a lie
    /// tomorrow, when the file is readable and still answered from the cache.</summary>
    [Fact]
    public async Task An_interrupted_read_is_not_remembered()
    {
        GivenClaudeTranscriptOf(
            "D--Repos-Backlog",
            "locked",
            Noon.AddHours(-1),
            """{"type":"user","cwd":"D:\\Repos\\Backlog","gitBranch":"main","message":{"role":"user","content":"the prompt nobody can read"}}""");

        var transcript = new FileInfo(Path.Combine(ClaudeHome, "projects", "D--Repos-Backlog", "locked.jsonl"));
        var facts = new RememberingFacts();

        await using (var held = new FileStream(transcript.FullName, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _ = await ReadAsync(facts);
        }

        Assert.Null(facts.TryRead(transcript.FullName, transcript.Length, new DateTimeOffset(transcript.LastWriteTimeUtc, TimeSpan.Zero)));
    }

    private Task<AgentSessionCatalog> ReadAsync(ITranscriptFactsCache facts) =>
        new LocalAgentSessionSource(ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon), facts)
            .GetSessionsAsync();

    /// <summary>The facts cache, in memory: the reader's use of the port is what is
    /// pinned here, and the disk is the file-system project's test.</summary>
    private sealed class RememberingFacts : ITranscriptFactsCache
    {
        private readonly Dictionary<string, TranscriptFacts> _entries = new(StringComparer.OrdinalIgnoreCase);

        public TranscriptFacts? TryRead(string path, long length, DateTimeOffset writtenAt) =>
            _entries.GetValueOrDefault($"{path}|{length}|{writtenAt.UtcTicks}");

        public void Write(string path, long length, DateTimeOffset writtenAt, TranscriptFacts facts) =>
            _entries[$"{path}|{length}|{writtenAt.UtcTicks}"] = facts;

        public void Forget() => _entries.Clear();
    }

    private Task<AgentSessionCatalog> ReadAsync() =>
        new LocalAgentSessionSource(ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon))
            .GetSessionsAsync();

    private Task<AgentSessionCatalog> ReadAsync(AgentSessionQuery query) =>
        new LocalAgentSessionSource(ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon))
            .GetSessionsAsync(query);

    private Task<AgentSessionCatalog> ReadAsync(ISessionRepositoryResolver repositories) =>
        new LocalAgentSessionSource(ClaudeHome, CopilotHome, MachineId, Machine, new FakeTimeProvider(Noon), facts: null, repositories)
            .GetSessionsAsync();

    /// <summary>The port answered from a fixed list of clones, through the same
    /// containment rule the settings adapter uses — that rule has its own tests,
    /// and this pins that the source asks and stamps.</summary>
    private sealed class ClonesAt(params (string Repository, string Folder)[] clones) : ISessionRepositoryResolver
    {
        public string? RepositoryOf(string workingFolder) =>
            RegisteredClones.RepositoryContaining(
                workingFolder,
                clones.Select(clone => new RegisteredClone(clone.Repository, clone.Folder)));
    }

    private void GivenClaudeLiveSession(
        string id,
        string folder,
        string name,
        DateTimeOffset startedAt,
        DateTimeOffset lastWrite,
        int? pid = null,
        string? hostSessionId = null)
    {
        var sessions = Directory.CreateDirectory(Path.Combine(ClaudeHome, "sessions"));

        // The file is named after the process, not the session — which is the whole
        // reason two of them can claim one session id.
        var process = pid ?? Math.Abs(id.GetHashCode());
        var path = Path.Combine(sessions.FullName, $"{process}.json");
        var host = hostSessionId is null ? string.Empty : $$""","hostSessionId":"{{hostSessionId}}" """.TrimEnd();

        // The shape Claude Code actually writes, fields and all: a reader tested
        // against a tidied-up version of a file is a reader tested against nothing.
        File.WriteAllText(path, $$"""
            {"pid":{{process}},"sessionId":"{{id}}","cwd":"{{folder.Replace(@"\", @"\\")}}","startedAt":{{startedAt.ToUnixTimeMilliseconds()}},"version":"2.1.229","kind":"interactive","entrypoint":"claude-desktop"{{host}},"name":"{{name}}","nameSource":"derived"}
            """);

        File.SetLastWriteTimeUtc(path, lastWrite.UtcDateTime);
    }

    private void GivenClaudeTranscript(
        string slug,
        string id,
        string folder,
        string branch,
        DateTimeOffset lastWrite)
    {
        var project = Directory.CreateDirectory(Path.Combine(ClaudeHome, "projects", slug));
        var path = Path.Combine(project.FullName, $"{id}.jsonl");

        File.WriteAllLines(path,
        [
            $$"""{"type":"queue-operation","operation":"enqueue","sessionId":"{{id}}","content":"a queued prompt"}""",
            $$"""{"type":"user","sessionId":"{{id}}","cwd":"{{folder.Replace(@"\", @"\\")}}","gitBranch":"{{branch}}"}"""
        ]);

        File.SetLastWriteTimeUtc(path, lastWrite.UtcDateTime);
    }

    /// <summary>
    /// A transcript of exactly the lines a test hands it, for the tests that are about
    /// what is in the file rather than where it sits. The two-line fixture above stays
    /// as it is: it is the shape most of these tests need, and rewriting them in terms
    /// of this one would make every test that only cares about a folder carry a
    /// transcript's worth of JSON to say so.
    /// </summary>
    private void GivenClaudeTranscriptOf(
        string slug,
        string id,
        DateTimeOffset lastWrite,
        params string[] lines)
    {
        var project = Directory.CreateDirectory(Path.Combine(ClaudeHome, "projects", slug));
        var path = Path.Combine(project.FullName, $"{id}.jsonl");

        File.WriteAllLines(path, lines);
        File.SetLastWriteTimeUtc(path, lastWrite.UtcDateTime);
    }

    /// <summary>
    /// A file Claude wrote underneath a session's own folder rather than beside it. The
    /// path is given whole, because what this fixture is about is exactly where the file
    /// sits — naming the pieces would let a helper decide the shape the test is asserting
    /// on.
    /// </summary>
    private void GivenClaudeFileSpawnedBy(
        string slug,
        string sessionId,
        string relativePath,
        DateTimeOffset lastWrite,
        params string[] lines)
    {
        var path = Path.Combine(
            ClaudeHome,
            "projects",
            slug,
            sessionId,
            relativePath.Replace('/', Path.DirectorySeparatorChar));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines);
        File.SetLastWriteTimeUtc(path, lastWrite.UtcDateTime);
    }

    private void GivenCopilotSession(
        string id,
        string folder,
        string repository,
        string branch,
        DateTimeOffset created,
        DateTimeOffset updated,
        DateTimeOffset? descriptorWritten = null)
    {
        var session = Directory.CreateDirectory(Path.Combine(CopilotHome, "session-state", id));

        File.WriteAllText(Path.Combine(session.FullName, "workspace.yaml"), $"""
            id: {id}
            cwd: {folder}
            git_root: {folder}
            repository: {repository}
            host_type: github
            branch: {branch}
            client_name: github/autopilot
            user_named: false
            summary_count: 0
            created_at: {created.ToString("O", CultureInfo.InvariantCulture)}
            updated_at: {updated.ToString("O", CultureInfo.InvariantCulture)}
            """);

        // Which descriptors are read is decided by the file's own timestamp, because
        // that is knowable without opening it. Separable from updated_at so the cap
        // and the reported activity can be tested independently.
        if (descriptorWritten is { } written)
        {
            File.SetLastWriteTimeUtc(Path.Combine(session.FullName, "workspace.yaml"), written.UtcDateTime);
        }
    }

    public void Dispose() => _temp.Dispose();
}
