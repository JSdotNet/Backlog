using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;

using Backlog.Channel.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using JSdotNet.Results;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Channel.Mcp.UnitTests;

/// <summary>
/// A project manager's own grant (local ADR 0094 §16): the app makes one bound to each registered
/// repository; its token names that repository, read from the grant store; it reaches the read
/// tools, <c>list_needs_you</c>, <c>list_sessions</c>, <c>answer_question</c>, <c>decide_gate</c>,
/// <c>list_held_gates</c>, <c>transition</c>, its own <c>check_in</c>, its runs' <c>list_runs</c> and <c>get_run</c>,
/// <c>comment</c> on its entries, <c>notify</c> and its digest's <c>record_digest</c> and <c>list_digest</c> —
/// never <c>start_session</c> or anything else that starts, stops or edits —
/// and each call is refused for any repository but its own, or one it cannot name.
/// </summary>
public sealed class McpProjectManagerAccessTests : IDisposable
{
    private const string Mine = "JSdotNet/Backlog";
    private const string Theirs = "JSdotNet/Fincent";

    private readonly TemporaryDirectory _root = new("mcp-project-manager-access-tests");

    public void Dispose() => _root.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly IAuthorizationService Authorization = new ServiceCollection()
        .AddLogging()
        .AddMcpScopePolicies()
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    /// <summary>Written out rather than read off <see cref="McpProjectManagerAccess"/>.</summary>
    public static TheoryData<string> Reached =>
    [
        "list_entries", "find_item", "read_item", "get_plan_items", "list_goals", "devbook_list_chapters",
        "devbook_read_chapter", "list_needs_you", "list_sessions", "answer_question", "decide_gate", "list_held_gates", "transition",
        "check_in", "list_runs", "get_run", "comment", "notify", "record_digest", "list_digest",
    ];

    /// <summary>Tools its scopes or another grant's list would reach, that it never does.</summary>
    public static TheoryData<string> NeverReached =>
    [
        "start_session", "create_item", "import_plan", "set_blocked", "claim_session_request", "set_kill_switch",
        "resume_repository", "devbook_post_note", "request_access", "grant_agent", "link_change",
        "start_run", "update_stage", "finish_run", "close", "ask",
    ];

    [Fact]
    public void The_list_is_pinned_here_holds_no_start_session_and_each_tool_is_served()
    {
        Assert.Equal(Reached.Select(row => row.Data).Order(StringComparer.Ordinal), McpProjectManagerAccess.Tools.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("start_session", McpProjectManagerAccess.Tools);
        Assert.All(McpProjectManagerAccess.Tools, tool => Assert.Contains(tool, McpToolScopes.All.Keys));
    }

    [Theory]
    [MemberData(nameof(Reached))]
    public async Task A_bound_grant_token_reaches_each_tool_on_the_list(string tool)
    {
        var manager = await BoundTokenAsync(Mine);

        Assert.Equal(Mine, McpProjectManagerAccess.RepositoryOf(manager));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, manager, tool));
    }

    [Theory]
    [MemberData(nameof(NeverReached))]
    public async Task A_bound_grant_token_is_refused_every_other_tool_whatever_its_scopes(string tool)
    {
        // Every scope a person could switch on for it on the Agents card.
        var manager = await BoundTokenAsync(Mine, [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.RunsWrite, McpScopes.SessionsDispatch, McpScopes.NotifyAsk]);

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, manager, tool));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, null, new McpRepositoryReach(), Ct));
    }

    [Fact]
    public async Task A_grant_bound_to_no_repository_is_not_held_by_this_list()
    {
        var unbound = await TokenAsync(store => store.Create("Coding agent", [McpScopes.WorkRead, McpScopes.WorkWrite], McpAgents.CreatedInSettings));

        Assert.Null(McpProjectManagerAccess.RepositoryOf(unbound));
        Assert.False(McpProjectManagerAccess.Admits(unbound, "transition"));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(unbound, "create_item", null, null, Ct));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, unbound, "create_item"));
        Assert.Null(McpProjectManagerAccess.RepositoryOf(McpScopePolicies.SharedTokenCaller));
        Assert.Null(McpProjectManagerAccess.RepositoryOf(null));
    }

    [Fact]
    public void A_static_caller_carrying_the_claim_is_not_a_bound_grant()
    {
        var forged = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(McpScopePolicies.CallerClaim, "x"), new Claim(McpProjectManagerAccess.RepositoryClaim, Mine)],
            McpScopePolicies.StaticAuthenticationType));

        Assert.Null(McpProjectManagerAccess.RepositoryOf(forged));
    }

    [Theory]
    [InlineData("list_sessions")]
    [InlineData("list_needs_you")]
    [InlineData("list_held_gates")]
    [InlineData("list_entries")]
    [InlineData("devbook_list_chapters")]
    [InlineData("devbook_read_chapter")]
    [InlineData("record_digest")]
    [InlineData("list_digest")]
    public async Task A_tool_naming_a_repository_is_refused_for_another_or_none(string tool)
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("repository", Mine)), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("repository", "jsdotnet/backlog")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("repository", "backlog")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("repository", Theirs)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("repository", "#brain")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(), reach, Ct));
    }

    [Theory]
    [InlineData("transition")]
    [InlineData("read_item")]
    [InlineData("comment")]
    public async Task An_entry_tool_is_refused_for_another_repositorys_entry_or_an_unknown_one(string tool)
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("id", MyEntry.ToString()), ("status", "done")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("id", TheirEntry.ToString()), ("status", "done")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("id", UnfiledEntry.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("id", Guid.NewGuid().ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(), reach, Ct));
        // No backlog composed: nothing can be read, so nothing is admitted.
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("id", MyEntry.ToString())), new McpRepositoryReach(), Ct));
    }

    [Fact]
    public async Task Find_item_names_its_own_repository_or_an_entry_of_it()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("repository", Mine), ("title", "x")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("repoId", Mine), ("externalId", "12")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("id", MyEntry.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("repoId", Theirs), ("externalId", "12")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("repository", Mine), ("repoId", Theirs)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("title", "x")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "find_item", Args(("id", TheirEntry.ToString())), reach, Ct));
    }

    [Fact]
    public async Task A_plan_is_read_only_when_every_entry_of_it_is_its_repositorys()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "get_plan_items", Args(("planId", "+mine")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "get_plan_items", Args(("planId", "+mixed")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "get_plan_items", Args(("planId", "+nobody")), reach, Ct));
    }

    [Fact]
    public async Task It_answers_only_an_open_question_its_own_repositorys_session_asked_about_itself()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", MyQuestion.Id.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", TheirQuestion.Id.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", GateQuestion.Id.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", Guid.NewGuid().ToString())), reach, Ct));
    }

    /// <summary>A question Backlog still holds for the project manager (local ADR 0094 §17) is
    /// placed by its session, so the project manager of that session's repository answers it and
    /// no other does.</summary>
    [Fact]
    public async Task It_answers_a_question_held_for_it_only_when_its_own_repositorys_session_asked_it()
    {
        var manager = await BoundTokenAsync(Mine);
        var other = await BoundTokenAsync(Theirs);
        var mine = Held(MySession);
        var theirs = Held(TheirSession);
        var reach = Reach(new ListedHeld([mine, theirs]));

        Assert.Equal(Mine, await reach.RepositoryOfQuestionAsync(mine.Id, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", mine.Id.ToString())), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "answer_question", Args(("notificationId", theirs.Id.ToString())), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(other, "answer_question", Args(("notificationId", theirs.Id.ToString())), reach, Ct));
    }

    [Fact]
    public async Task It_decides_only_the_gates_of_its_own_repositorys_runs()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "decide_gate", Args(("runId", "run-stated"), ("gate", "personal-validation")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "decide_gate", Args(("runId", "run-in-my-session")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "decide_gate", Args(("runId", "run-theirs")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "decide_gate", Args(("runId", "run-nowhere")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "decide_gate", Args(("runId", "run-unknown")), reach, Ct));
    }

    [Fact]
    public async Task It_checks_in_only_as_a_project_manager_of_its_own_repository()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "check_in", Args(("kind", "project-manager"), ("repository", Mine)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "check_in", Args(("kind", "project-manager"), ("repository", Theirs)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "check_in", Args(("kind", "dispatcher")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "check_in", Args(("kind", "dispatcher"), ("repository", Mine)), reach, Ct));
    }

    /// <summary>Its runs are read by worktree: one whose runs and sessions are its repository's
    /// alone, never one another repository's work is recorded in, or one nothing names.</summary>
    [Theory]
    [InlineData("list_runs")]
    [InlineData("get_run")]
    public async Task A_run_read_is_refused_for_a_worktree_not_its_repositorys_alone(string tool)
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = WorktreeReach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\mine"), ("runId", "r1")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", "d:/worktrees/MINE/"), ("runId", "r1")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\my-session-only")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\theirs"), ("runId", "r2")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\shared")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\nobody")), reach, Ct));

        // Runs are filed under the worktree's dashboard key, with no session needed beside them.
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\runs-only")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", @"D:\worktrees\two-runs")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(), reach, Ct));
    }

    /// <summary>A worktree nothing is recorded in is placed by git: its clone is the one
    /// registered for the grant's repository.</summary>
    [Theory]
    [InlineData("list_runs")]
    [InlineData("get_run")]
    public async Task A_worktree_with_nothing_recorded_is_read_when_git_links_it_to_its_repositorys_clone(string tool)
    {
        var manager = await BoundTokenAsync(Mine);
        var (mine, theirs) = (Clone("mine"), Clone("theirs"));
        var worktree = Linked(mine, "quiet");
        var reach = GitReach([new(Mine, mine), new(Theirs, theirs)]);

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", worktree)), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", worktree.Replace('\\', '/') + "/")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", mine)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", Linked(theirs, "other"))), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, tool, Args(("worktree", theirs)), reach, Ct));
    }

    [Fact]
    public async Task A_folder_git_does_not_link_to_a_registered_clone_stays_refused()
    {
        var manager = await BoundTokenAsync(Mine);
        var mine = Clone("mine");
        var reach = GitReach([new(Mine, mine)]);

        // Points at a real worktree's git folder, which names another folder as its own.
        var forged = _root.Combine("forged");
        Directory.CreateDirectory(forged);
        File.Copy(Path.Combine(Linked(mine, "real"), ".git"), Path.Combine(forged, ".git"));

        // Points straight at the clone's git folder, which records no such worktree.
        var direct = _root.Combine("direct");
        Directory.CreateDirectory(direct);
        File.WriteAllText(Path.Combine(direct, ".git"), $"gitdir: {Path.Combine(mine, ".git")}\n");

        // Holds a git folder of its own that names the clone's and is named back by nothing in it.
        var invented = _root.Combine("invented");
        var meta = _root.Combine("meta");
        Directory.CreateDirectory(invented);
        Directory.CreateDirectory(meta);
        File.WriteAllText(Path.Combine(invented, ".git"), $"gitdir: {meta}\n");
        File.WriteAllText(Path.Combine(meta, "gitdir"), $"{Path.Combine(invented, ".git")}\n");
        File.WriteAllText(Path.Combine(meta, "commondir"), $"{Path.Combine(mine, ".git")}\n");

        var husk = _root.Combine("husk");
        Directory.CreateDirectory(husk);
        var inside = Path.Combine(mine, "src");
        Directory.CreateDirectory(inside);

        foreach (var folder in new[] { forged, direct, invented, husk, inside, _root.Combine("gone"), Linked(Clone("unregistered"), "stray"), "mine", @"\\server\share\mine" })
        {
            Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", folder)), reach, Ct));
        }

        // No registered clones composed: nothing to place it against.
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", Linked(mine, "quiet"))), new McpRepositoryReach(), Ct));
    }

    /// <summary>Git places only a worktree the records say nothing of: another repository's run
    /// there, a run nothing places, and a reading that failed or was partial still refuse.</summary>
    [Fact]
    public async Task Git_never_overrides_what_is_recorded_in_a_worktree_or_a_failed_reading()
    {
        var manager = await BoundTokenAsync(Mine);
        var clone = Clone("mine");
        var worktree = Linked(clone, "reused");
        IReadOnlyList<RegisteredClone> clones = [new(Mine, clone)];

        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, new ListedRuns([RunIn("r1", worktree, Theirs)])), Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, new UnreadableRuns()), Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, new ListedRuns([RunIn("r1", worktree, null)])), Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, new ListedRuns([], ["dashboard"])), Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, sessions: new StubSessionSource { Unreadable = ["Claude"] }), Ct));

        // A session there that this app could not place says nothing either way.
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "list_runs", Args(("worktree", worktree)), GitReach(clones, sessions: new StubSessionSource(SessionIn(MySession, worktree, null))), Ct));
    }

    /// <summary>The links written by hand above are the ones git itself writes.</summary>
    [Fact]
    public async Task A_worktree_git_added_is_placed_in_its_clone()
    {
        var clone = _root.Combine("real-clone");
        var worktree = _root.Combine("real-worktree");
        await GitAsync("init", "--quiet", clone);
        await GitAsync("-C", clone, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", "first");
        await GitAsync("-C", clone, "worktree", "add", "--quiet", "--detach", worktree);

        Assert.Equal([Mine], await GitReach([new(Mine, clone)]).RepositoriesOfWorktreeAsync(worktree, Ct));
    }

    /// <summary>It notifies the person about its own repository alone: a title that opens with
    /// it, and any session it names one of its repository's.</summary>
    [Fact]
    public async Task It_notifies_only_about_its_own_repository()
    {
        var manager = await BoundTokenAsync(Mine);
        var reach = Reach();

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "JSdotNet/Backlog · Entry 4 · Gate"), ("severity", "warning")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "Backlog · Entry 4 · Blocked")), reach, Ct));
        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "Backlog · Entry 4 · Gate"), ("sessionId", MySession)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "Fincent · Entry 2 · Gate")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "Something happened")), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(("title", "Backlog · Entry 4 · Gate"), ("sessionId", TheirSession)), reach, Ct));
        Assert.NotNull(await McpProjectManagerAccess.RefusalAsync(manager, "notify", Args(), reach, Ct));
    }

    [Fact]
    public async Task Its_goals_reach_no_repository_and_are_read()
    {
        var manager = await BoundTokenAsync(Mine);

        Assert.Null(await McpProjectManagerAccess.RefusalAsync(manager, "list_goals", Args(), Reach(), Ct));
    }

    [Fact]
    public async Task List_needs_you_narrowed_to_a_repository_holds_only_its_sessions_questions()
    {
        var reach = Reach();

        Assert.Equal(Mine, await reach.RepositoryOfAsync(MyQuestion, Ct));
        Assert.Equal(Theirs, await reach.RepositoryOfAsync(TheirQuestion, Ct));
        Assert.Null(await reach.RepositoryOfAsync(GateQuestion, Ct));
    }

    /// <summary>What <c>list_needs_you</c> asks of the host goes through
    /// <see cref="IQuestionRepositoryReader"/>, never the class.</summary>
    [Fact]
    public async Task Through_the_port_a_question_is_its_sessions_repositorys_and_a_gate_is_no_repositorys()
    {
        IQuestionRepositoryReader reader = Reach();

        Assert.Equal(Mine, await reader.RepositoryOfAsync(MyQuestion, Ct));
        Assert.Equal(Theirs, await reader.RepositoryOfAsync(TheirQuestion, Ct));
        Assert.Null(await reader.RepositoryOfAsync(GateQuestion, Ct));
    }

    /// <summary>The port's own answer for a session is null: the class has to replace it for a
    /// held question to be placed.</summary>
    [Fact]
    public async Task Through_the_port_a_session_is_placed_in_its_repository_not_left_unnamed()
    {
        IQuestionRepositoryReader reader = Reach();

        Assert.Equal(Mine, await reader.RepositoryOfSessionAsync(MySession, Ct));
        Assert.Equal(Theirs, await reader.RepositoryOfSessionAsync(TheirSession, Ct));
        Assert.Null(await reader.RepositoryOfSessionAsync("33333333-3333-4333-8333-333333333333", Ct));
    }

    /// <summary>The app makes one grant bound to each registered repository, records it under
    /// <c>mcpServer.grants.projectManagers</c>, adds one for a repository registered later, and
    /// never makes a revoked one again.</summary>
    [Fact]
    public void The_app_makes_one_bound_grant_per_repository_once()
    {
        var appData = _root.Combine("Backlog");
        Directory.CreateDirectory(appData);
        WorkspaceSettingsStore Settings() => new(appData, Path.Combine(appData, "settings.json"), _ => null);
        FileMcpGrantStore Grants() => new(Path.Combine(appData, FileMcpGrantStore.FileName));

        var made = McpTokenRetirement.EnsureGrants(Settings(), Grants(), [Mine]);
        var grant = Grants().Find(made.ProjectManagerOf(Mine)!)!;

        Assert.Equal("Project manager · JSdotNet/Backlog", grant.Name);
        Assert.Equal(Mine, grant.Repository);
        Assert.Equal(McpTokenRetirement.ProjectManagerScopes, grant.Scopes);
        Assert.Equal("Role: Project manager of JSdotNet/Backlog · created by Backlog, in place of the shared token · not used yet", McpAgents.Meta(grant, null, DateTimeOffset.UnixEpoch));
        Assert.Equal(made.ProjectManagerOf(Mine), Settings().McpServerGrants!.ProjectManagerOf("jsdotnet/backlog"));

        Grants().Revoke(grant.Id);
        var later = McpTokenRetirement.EnsureGrants(Settings(), Grants(), [Mine, Theirs, "  "]);

        Assert.Equal(grant.Id, later.ProjectManagerOf(Mine));
        Assert.True(Grants().Find(grant.Id)!.Revoked);
        Assert.Equal(Theirs, Grants().Find(later.ProjectManagerOf(Theirs)!)!.Repository);
        Assert.Equal(7, Grants().List().Count);

        var again = McpTokenRetirement.EnsureGrants(Settings(), Grants(), [Theirs, Mine]);

        Assert.Equal(2, again.ProjectManagers!.Count);
        Assert.Equal(7, Grants().List().Count);
    }

    // ---- Fixtures ----------------------------------------------------------------------------

    private static readonly Guid MyEntry = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid TheirEntry = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000002");
    private static readonly Guid UnfiledEntry = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000003");

    private const string MySession = "11111111-1111-4111-8111-111111111111";
    private const string TheirSession = "22222222-2222-4222-8222-222222222222";

    private static readonly NotificationView MyQuestion = Question(new NotificationSubject("sessions", "session", MySession));
    private static readonly NotificationView TheirQuestion = Question(new NotificationSubject("sessions", "session", TheirSession));
    private static readonly NotificationView GateQuestion = Question(new NotificationSubject("sessions", "run", "run-stated"));

    private static McpRepositoryReach Reach(IHeldQuestions? held = null) => Reach(
        new ListedTaskItems(
        [
            Entry(MyEntry, ["+mine", "+mixed"], Mine),
            Entry(Guid.NewGuid(), ["+mine"], "backlog"),
            Entry(TheirEntry, ["+mixed"], Theirs),
            Entry(UnfiledEntry, ["+nobody"]),
        ]),
        held);

    private static McpRepositoryReach Reach(ListedTaskItems tasks, IHeldQuestions? held) => new(
        tasks,
        tasks,
        new StubSessionSource(Session(MySession, resolved: Mine), Session(TheirSession, recorded: Theirs)),
        new ListedRuns([Run("run-stated", Mine), Run("run-in-my-session", null, MySession), Run("run-theirs", Theirs), Run("run-nowhere", null)]),
        new ListedCentre([MyQuestion, TheirQuestion, GateQuestion]).AsScreen(),
        new Registry(),
        held);

    private static McpRepositoryReach WorktreeReach() => new(
        null,
        null,
        new StubSessionSource(
            SessionIn(MySession, @"D:\worktrees\my-session-only", Mine),
            SessionIn(TheirSession, @"D:\worktrees\shared", Theirs)),
        new ListedRuns(
        [
            RunIn("r1", @"D:\worktrees\mine", Mine),
            RunIn("r2", @"D:\worktrees\theirs", Theirs),
            RunIn("r3", @"D:\worktrees\shared", Mine),
            RunIn("r4", @"D:\worktrees\runs-only", Mine),
            RunIn("r5", @"D:\worktrees\two-runs", Mine),
            RunIn("r6", @"D:\worktrees\two-runs", Theirs),
        ]),
        null,
        new Registry());

    /// <summary>A clone as git lays one out: a <c>.git</c> folder.</summary>
    private string Clone(string name)
    {
        var clone = _root.Combine("clones", name);
        Directory.CreateDirectory(Path.Combine(clone, ".git"));

        return clone;
    }

    /// <summary>A linked worktree of <paramref name="clone"/> outside it, with the three links git writes.</summary>
    private string Linked(string clone, string name)
    {
        var worktree = _root.Combine("worktrees", name);
        var linked = Path.Combine(clone, ".git", "worktrees", name);
        Directory.CreateDirectory(worktree);
        Directory.CreateDirectory(linked);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {linked.Replace('\\', '/')}\n");
        File.WriteAllText(Path.Combine(linked, "gitdir"), $"{worktree.Replace('\\', '/')}/.git\n");
        File.WriteAllText(Path.Combine(linked, "commondir"), "../..\n");

        return worktree;
    }

    private static async Task GitAsync(params string[] arguments)
    {
        using var git = Process.Start(new ProcessStartInfo("git", arguments) { RedirectStandardError = true, CreateNoWindow = true })!;
        var error = await git.StandardError.ReadToEndAsync(Ct);
        await git.WaitForExitAsync(Ct);
        Assert.True(git.ExitCode == 0, error);
    }

    private static McpRepositoryReach GitReach(IReadOnlyList<RegisteredClone> clones, IDeliveryRunSource? runs = null, StubSessionSource? sessions = null) =>
        new(sessions: sessions ?? new StubSessionSource(), runs: runs ?? new ListedRuns([]), directory: new Registry(), clones: new ListedClones(clones));

    private static AgentSession SessionIn(string id, string folder, string? resolved) =>
        new(id, AgentSessionKind.Claude, "tower", "DEV-TOWER", "A session", folder, null, null, null,
            DateTimeOffset.UnixEpoch, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        { ResolvedRepository = resolved };

    // Filed as the dashboard files a run: under its worktree's key, never the path.
    private static DeliveryRun RunIn(string id, string worktree, string? repository) =>
        new(id, "dashboard", DeliveryRunWorktrees.KeyOf(worktree)!, "tree", "tower", "DEV-TOWER", "flow-code", "A run", "in_progress", null, [],
            null, DateTimeOffset.UnixEpoch, [], null, null, [], [])
        { Repository = repository };

    private static HeldQuestion Held(string session) => new(
        Guid.NewGuid(), session, "A session asks", "Which database?", "Which database?", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5),
        new AnswerSpec([new AnswerChoice("option-1", "SQLite"), new AnswerChoice("option-2", "Postgres")]),
        new NotificationSource("sessions", Guid.NewGuid().ToString("D")),
        new NotificationSubject("sessions", "session", session),
        null);

    // Differs from the relay: holds what it was given and answers nothing.
    private sealed class ListedHeld(IReadOnlyList<HeldQuestion> held) : IHeldQuestions
    {
        public Task<IReadOnlyList<HeldQuestion>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult(held);

        public Task<Result<HeldAnswer>?> AnswerAsync(Guid id, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<HeldAnswer>?>(null);
    }

    private Task<ClaimsPrincipal> BoundTokenAsync(string repository, IReadOnlyList<string>? scopes = null) =>
        TokenAsync(store => store.Create(McpTokenRetirement.ProjectManagerGrantName(repository), scopes ?? McpTokenRetirement.ProjectManagerScopes, McpTokenRetirement.CreatedBy, repository));

    /// <summary>A validated token's principal for the grant <paramref name="make"/> creates.</summary>
    private async Task<ClaimsPrincipal> TokenAsync(Func<FileMcpGrantStore, McpGrant> make)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var store = new FileMcpGrantStore(_root.Combine(Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var grant = make(store);
        var tokens = new McpGrantTokens(store, clock);
        var minted = tokens.Mint(grant.Id);
        var validated = await tokens.ValidateAsync(minted.Token!.Value, Ct);

        return validated.Principal!;
    }

    private static Dictionary<string, JsonElement> Args(params (string Name, string Value)[] values) =>
        values.ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value.Value));

    private static TaskView Entry(Guid id, string[] tags, params string[] repoIds) =>
        new(id, "An entry", string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Ready, null, tags, 0, 0, 0, [], RepoIds: repoIds);

    private static AgentSession Session(string id, string? recorded = null, string? resolved = null) =>
        new(id, AgentSessionKind.Claude, "tower", "DEV-TOWER", "A session", @"D:\Repos\x", recorded, null, null,
            DateTimeOffset.UnixEpoch, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        { ResolvedRepository = resolved };

    private static DeliveryRun Run(string id, string? repository, params string[] sessions) =>
        new(id, "dashboard", "key", "tree", "tower", "DEV-TOWER", "flow-code", "A run", "in_progress", null, [],
            null, DateTimeOffset.UnixEpoch, [], null, null, [], [])
        { Repository = repository, SessionIds = sessions };

    private static NotificationView Question(NotificationSubject subject) =>
        new(
            Guid.NewGuid(), Guid.NewGuid(), new NotificationSource("sessions", "question-relay"), subject,
            NotificationKind.Question, NotificationSeverity.Info, "Which folder?", "", "",
            new AnswerSpec([new AnswerChoice("a", "A")]), null, false,
            new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero), NotificationState.Open, null, null, null);

    private sealed class Registry : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories { get; } =
            [new("backlog", "JSdotNet", "Backlog"), new("fincent", "JSdotNet", "Fincent")];

        public TasksRepositoryRef? Resolve(string name) =>
            Repositories.FirstOrDefault(repository =>
                string.Equals(repository.Alias, name, StringComparison.Ordinal)
                || string.Equals(repository.Id, name, StringComparison.OrdinalIgnoreCase));

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }

    private sealed class ListedRuns(IReadOnlyList<DeliveryRun> runs, IReadOnlyList<string>? unreadable = null) : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DeliveryRunCatalog(runs, unreadable ?? []));
    }

    private sealed class UnreadableRuns : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) => throw new IOException("The runs are held.");
    }

    private sealed class ListedClones(IReadOnlyList<RegisteredClone> clones) : IRegisteredClones
    {
        public IReadOnlyList<RegisteredClone> List() => clones;
    }

    private sealed class ListedCentre(IReadOnlyList<NotificationView> views) : IScreenDouble
    {
        public DeviceIdentity ThisDevice => throw new NotSupportedException();

        public event EventHandler<NotificationChanged>? Changed { add { } remove { } }

        public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult(views);

        public Task<Result<NotificationAnswer>> AnswerAsync(Guid notificationId, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>The backlog as a list; every write refused.</summary>
    // Differs from RecordingTaskItems: answers a fixed list of filed entries and refuses every write.
    private sealed class ListedTaskItems(IReadOnlyList<TaskView> tasks) : TaskHandlersDouble
    {
        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult(tasks);

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
