using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Setup;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The setup run (.devbook/domain/dev-pc-management/features.md#setup-run): the check groups the list's
/// rows, the steps run in the order their needs give, a failure holds back only the steps that need it,
/// and a run saved before a restart continues after it.
/// </summary>
public sealed class SetupRunTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("devpcs-setup-run");

    public void Dispose() => _temp.Dispose();

    // ---- The check ------------------------------------------------------------------------------

    [Fact]
    public void The_check_groups_the_rows_into_installs_administrator_and_by_hand()
    {
        var review = SetupPlan.Review(
        [
            Missing("Git.Git"),
            Missing("Docker.DockerDesktop", admin: true),
            Manual("dev-drive"),
            Missing("Microsoft.VisualStudio.Enterprise", installable: false),
            Current("Microsoft.PowerShell"),
            Missing("GitHub.GitHubDesktop", enabled: false)
        ], wingetAvailable: true);

        Assert.Equal(["app:Git.Git"], Keys(review.Steps.Where(step => step.Group is SetupStepGroup.Installs)));
        Assert.Equal(["app:Docker.DockerDesktop"], Keys(review.Steps.Where(step => step.Group is SetupStepGroup.Administrator)));
        Assert.Equal(["app:dev-drive", "app:Microsoft.VisualStudio.Enterprise"], review.ByHand.Select(hand => hand.Key));
        Assert.Equal(["Microsoft.PowerShell"], review.AlreadyDone);
    }

    [Fact]
    public void The_check_says_whether_winget_answered()
    {
        Assert.False(SetupPlan.Review([Missing("Git.Git")], wingetAvailable: false).WingetAvailable);
    }

    [Fact]
    public void A_need_on_a_row_already_done_or_not_in_the_list_is_met_already()
    {
        var review = SetupPlan.Review([Current("Git.Git"), Missing("git-settings", needs: ["Git.Git", "not-in-the-list"])], true);

        Assert.Empty(Assert.Single(review.Steps).Needs);
    }

    [Fact]
    public void A_row_the_app_installs_is_a_step_after_the_program_that_is_still_to_come()
    {
        var review = SetupPlan.Review([Extension("csharp", needs: "code"), Missing("code")], true);

        Assert.Equal(["app:code", "app:csharp"], Keys(review.Steps));
        Assert.Equal(["app:code"], review.Steps[1].Needs);
        Assert.Empty(review.ByHand);
    }

    [Fact]
    public void A_row_whose_program_is_switched_off_stays_by_hand()
    {
        var review = SetupPlan.Review([Extension("csharp", needs: "code"), Missing("code", enabled: false)], true);

        Assert.Empty(review.Steps);
        Assert.Equal(["app:csharp"], review.ByHand.Select(hand => hand.Key));
    }

    // ---- The order ------------------------------------------------------------------------------

    [Fact]
    public void Steps_run_in_the_order_their_needs_give_and_the_lists_order_otherwise()
    {
        var review = SetupPlan.Review(
        [
            Missing("docker", needs: ["wsl"]),
            Missing("git"),
            Missing("wsl", needs: ["features"]),
            Missing("features")
        ], true);

        Assert.Equal(["app:git", "app:features", "app:wsl", "app:docker"], Keys(review.Steps));
    }

    [Fact]
    public async Task The_run_takes_each_step_only_once_every_step_it_needs_is_done()
    {
        var runner = new ScriptedSteps();
        var run = Coordinator(runner, [Missing("docker", needs: ["wsl"]), Missing("wsl"), Missing("git")]);

        await StartAndWaitAsync(run);

        Assert.Equal(["app:wsl", "app:docker", "app:git"], runner.Ran);
        Assert.True(run.Current!.Finished);
        Assert.All(run.Current.Steps, step => Assert.Equal(SetupStepStatus.Done, step.Status));
    }

    [Fact]
    public void Steps_whose_needs_go_round_in_a_circle_are_held_back_last()
    {
        var review = SetupPlan.Review([Missing("a", needs: ["b"]), Missing("b", needs: ["a"]), Missing("c")], true);

        Assert.Equal("app:c", review.Steps[0].Key);
        Assert.All(review.Steps.Skip(1), step => Assert.Equal(SetupStepStatus.HeldBack, step.Status));
    }

    // ---- Holding back after a failure ----------------------------------------------------------

    [Fact]
    public async Task A_failed_step_holds_back_only_the_steps_that_need_it_however_far_down()
    {
        var runner = new ScriptedSteps { Failing = { "app:wsl" } };
        var run = Coordinator(runner,
        [
            Missing("wsl"),
            Missing("docker", needs: ["wsl"]),
            Missing("docker-disk", needs: ["docker"]),
            Missing("git"),
            Missing("git-settings", needs: ["git"])
        ]);

        await StartAndWaitAsync(run);

        var steps = run.Current!.Steps.ToDictionary(step => step.Key);
        Assert.Equal(["app:wsl", "app:git", "app:git-settings"], runner.Ran);
        Assert.Equal(SetupStepStatus.Failed, steps["app:wsl"].Status);
        Assert.Equal(SetupStepStatus.HeldBack, steps["app:docker"].Status);
        Assert.Equal("Waits for wsl, which failed.", steps["app:docker"].Message);
        Assert.Equal(SetupStepStatus.HeldBack, steps["app:docker-disk"].Status);
        Assert.Equal(SetupStepStatus.Done, steps["app:git-settings"].Status);
        Assert.True(run.Current.Finished);
    }

    [Fact]
    public async Task Trying_a_failed_step_again_runs_the_steps_it_held_back()
    {
        var runner = new ScriptedSteps { Failing = { "app:wsl" } };
        var run = Coordinator(runner, [Missing("wsl"), Missing("docker", needs: ["wsl"])]);
        await StartAndWaitAsync(run);

        runner.Failing.Clear();
        await run.RetryAsync("app:wsl", Ct);
        await run.Completion;

        Assert.Equal(["app:wsl", "app:wsl", "app:docker"], runner.Ran);
        Assert.All(run.Current!.Steps, step => Assert.Equal(SetupStepStatus.Done, step.Status));
    }

    [Fact]
    public async Task A_step_waiting_for_a_step_by_hand_runs_once_the_person_ticks_it()
    {
        var runner = new ScriptedSteps();
        var run = Coordinator(runner, [Manual("dev-drive"), Missing("caches", needs: ["dev-drive"]), Missing("cache-check", needs: ["caches"]), Missing("git")]);
        await StartAndWaitAsync(run);

        var caches = run.Current!.Steps.Single(step => step.Key == "app:caches");
        Assert.Equal(SetupStepStatus.HeldBack, caches.Status);
        Assert.Equal("Waits for you: dev-drive.", caches.Message);
        Assert.Equal("Waits for caches, which is held back.", run.Current.Steps.Single(step => step.Key == "app:cache-check").Message);

        await run.SetHandDoneAsync("app:dev-drive", true, Ct);
        await run.Completion;

        Assert.Equal(["app:git", "app:caches", "app:cache-check"], runner.Ran);
    }

    // ---- The restart and resuming a saved run ---------------------------------------------------

    [Fact]
    public async Task A_step_that_asks_for_a_restart_stops_the_run_with_its_place_saved()
    {
        var runner = new ScriptedSteps { Restarting = { "app:features" } };
        var restart = new FakeRestart(Noon.AddHours(-2));
        var run = Coordinator(runner, [Missing("features"), Missing("wsl", needs: ["features"]), Missing("git")], restart);

        await StartAndWaitAsync(run);

        Assert.Equal(["app:features"], runner.Ran);
        var saved = new SetupRunStore(Folders.SetupRunPath).Load()!;
        Assert.NotNull(saved.RestartRequestedAt);
        Assert.Equal(SetupStepStatus.RestartNeeded, saved.Steps.Single(step => step.Key == "app:features").Status);
        Assert.False(saved.Finished);
    }

    [Fact]
    public async Task Restarting_later_runs_the_steps_that_do_not_need_the_restart()
    {
        var runner = new ScriptedSteps { Restarting = { "app:features" } };
        var run = Coordinator(runner, [Missing("features"), Missing("wsl", needs: ["features"]), Missing("git")]);
        await StartAndWaitAsync(run);

        await run.RestartLaterAsync(Ct);
        await run.Completion;

        Assert.Equal(["app:features", "app:git"], runner.Ran);
        Assert.Equal(SetupStepStatus.Waiting, run.Current!.Steps.Single(step => step.Key == "app:wsl").Status);
        Assert.False(run.Current.Finished);
    }

    [Fact]
    public async Task A_saved_run_continues_after_the_restart_where_it_stopped()
    {
        var runner = new ScriptedSteps { Restarting = { "app:features" } };
        var tools = ToolsPaneTests.FakeDevToolService.With([Missing("features"), Missing("wsl", needs: ["features"]), Missing("git", needs: ["wsl"])]);
        var restart = new FakeRestart(Noon.AddHours(-2));
        var before = Coordinator(runner, tools, restart);
        await StartAndWaitAsync(before);

        var (restarting, _) = await before.RestartNowAsync(Ct);
        Assert.True(restarting);
        Assert.True(restart.StartsAfterSignIn);

        // The PC restarts: a new app process over the same folder, on a PC that booted after the run asked.
        var after = Coordinator(runner, tools, new FakeRestart(Noon.AddMinutes(5)) { StartsAfterSignIn = true }, out var restarted);
        Assert.True(await after.ResumeAsync(Ct));
        await after.Completion;

        Assert.Equal(["app:features", "app:wsl", "app:git"], runner.Ran);
        Assert.Equal("Done, restarted", after.Current!.Steps.Single(step => step.Key == "app:features").Message);
        Assert.All(after.Current.Steps, step => Assert.Equal(SetupStepStatus.Done, step.Status));
        Assert.True(after.Current.Finished);
        Assert.False(restarted.StartsAfterSignIn);
    }

    [Fact]
    public async Task A_step_that_could_not_finish_before_the_restart_runs_again_after_it()
    {
        var runner = new ScriptedSteps { Restarting = { "app:runtime" }, RunsAgain = true };
        var tools = ToolsPaneTests.FakeDevToolService.With([Missing("runtime"), Missing("tool", needs: ["runtime"])]);
        await StartAndWaitAsync(Coordinator(runner, tools, new FakeRestart(Noon.AddHours(-2))));

        var after = Coordinator(runner, tools, new FakeRestart(Noon.AddMinutes(5)));
        await after.ResumeAsync(Ct);
        await after.Completion;

        Assert.Equal(["app:runtime", "app:runtime", "app:tool"], runner.Ran);
        Assert.True(after.Current!.Finished);
    }

    [Fact]
    public async Task A_step_that_asks_for_a_restart_again_after_the_one_it_asked_for_ends_failed_with_its_output()
    {
        var runner = new ScriptedSteps { Restarting = { "app:runtime" }, RunsAgain = true };
        var tools = ToolsPaneTests.FakeDevToolService.With([Missing("runtime"), Missing("tool", needs: ["runtime"])]);
        await StartAndWaitAsync(Coordinator(runner, tools, new FakeRestart(Noon.AddHours(-2))));
        runner.Restarting.Add("app:runtime");

        var after = Coordinator(runner, tools, new FakeRestart(Noon.AddMinutes(5)), out var restart);
        await after.ResumeAsync(Ct);
        await after.Completion;

        var step = after.Current!.Find("app:runtime")!;
        Assert.Equal(SetupStepStatus.Failed, step.Status);
        Assert.Equal("Restart, then try again.", step.Output);
        Assert.Equal(SetupStepStatus.HeldBack, after.Current.Find("app:tool")!.Status);
        Assert.True(after.Current.Finished);
        Assert.False(restart.StartsAfterSignIn);
    }

    [Fact]
    public async Task A_run_saved_without_saying_whether_a_step_runs_again_counts_it_as_done_after_the_restart()
    {
        var runner = new ScriptedSteps { Restarting = { "app:features" } };
        var tools = ToolsPaneTests.FakeDevToolService.With([Missing("features")]);
        await StartAndWaitAsync(Coordinator(runner, tools, new FakeRestart(Noon.AddHours(-2))));
        var saved = JsonNode.Parse(await File.ReadAllTextAsync(Folders.SetupRunPath, Ct))!;
        var step = saved.AsObject().Single(pair => pair.Key.Equals("steps", StringComparison.OrdinalIgnoreCase)).Value![0]!.AsObject();
        Assert.True(step.Remove(step.Single(pair => pair.Key.Equals("runsAgainAfterRestart", StringComparison.OrdinalIgnoreCase)).Key));
        await File.WriteAllTextAsync(Folders.SetupRunPath, saved.ToJsonString(), Ct);

        var after = Coordinator(runner, tools, new FakeRestart(Noon.AddMinutes(5)));
        await after.ResumeAsync(Ct);
        await after.Completion;

        Assert.Equal(["app:features"], runner.Ran);
        Assert.Equal(SetupStepStatus.Done, Assert.Single(after.Current!.Steps).Status);
    }

    [Fact]
    public async Task A_saved_run_opened_before_the_restart_keeps_waiting_for_it()
    {
        var runner = new ScriptedSteps { Restarting = { "app:features" } };
        var tools = ToolsPaneTests.FakeDevToolService.With([Missing("features"), Missing("wsl", needs: ["features"])]);
        await StartAndWaitAsync(Coordinator(runner, tools, new FakeRestart(Noon.AddHours(-2))));

        var reopened = Coordinator(runner, tools, new FakeRestart(Noon.AddHours(-2)));

        Assert.True(await reopened.ResumeAsync(Ct));
        await reopened.Completion;
        Assert.Equal(["app:features"], runner.Ran);
        Assert.True(SetupRunEngine.AwaitsRestart(reopened.Current!));
    }

    [Fact]
    public void A_step_the_app_closed_on_runs_again_when_the_run_resumes()
    {
        var state = SetupRunEngine.Start(SetupPlan.Review([Missing("git")], true), [], Noon);
        state = SetupRunEngine.Begin(state, "app:git", Noon);

        var (resumed, restarted) = SetupRunEngine.Resume(state, Noon.AddHours(-1));

        Assert.False(restarted);
        Assert.Equal("app:git", SetupRunEngine.Next(resumed)?.Key);
    }

    [Fact]
    public void A_saved_run_reads_back_as_it_was_written()
    {
        var store = new SetupRunStore(Folders.SetupRunPath);
        var state = SetupRunEngine.Complete(
            SetupRunEngine.Start(SetupPlan.Review([Missing("features", admin: true, restart: true), Missing("wsl", needs: ["features"])], true), [], Noon),
            "app:features",
            new SetupStepOutcome(SetupStepResult.RestartNeeded, "Done, restart needed", "output"),
            Noon);
        state = state with { Steps = [state.Steps[0], state.Steps[1] with { InPlace = true }], NotChecked = ["Docker Desktop"] };

        Assert.True(store.Save(state));
        var read = store.Load()!;

        Assert.Equal(state.RestartRequestedAt, read.RestartRequestedAt);
        Assert.Equal(state.Steps.Select(step => (step.Key, step.Status, step.Group, step.NeedsRestart, step.Output)),
            read.Steps.Select(step => (step.Key, step.Status, step.Group, step.NeedsRestart, step.Output)));
        Assert.Equal(["app:features"], read.Steps[1].Needs);
        Assert.Equal([false, true], read.Steps.Select(step => step.InPlace));
        Assert.Equal(["Docker Desktop"], read.NotChecked);
    }

    [Fact]
    public async Task A_run_saved_without_saying_what_was_not_checked_names_nothing_as_not_checked()
    {
        var store = new SetupRunStore(Folders.SetupRunPath);
        store.Save(SetupRunEngine.Start(SetupPlan.Review([Missing("git")], true), [], Noon));
        var saved = JsonNode.Parse(await File.ReadAllTextAsync(Folders.SetupRunPath, Ct))!.AsObject();
        Assert.True(saved.Remove("notChecked"));
        await File.WriteAllTextAsync(Folders.SetupRunPath, saved.ToJsonString(), Ct);

        Assert.Empty(store.Load()!.NotChecked);
    }

    [Fact]
    public void Leaving_a_step_out_drops_it_and_meets_the_needs_on_it()
    {
        var state = SetupRunEngine.Start(SetupPlan.Review([Missing("docker"), Missing("docker-disk", needs: ["docker"])], true), ["app:docker"], Noon);

        Assert.Equal("app:docker-disk", Assert.Single(state.Steps).Key);
        Assert.Equal("app:docker-disk", SetupRunEngine.Next(state)?.Key);
    }

    // ---- A step that restarts the PC -------------------------------------------------------------

    [Fact]
    public async Task A_step_the_list_says_restarts_the_pc_asks_for_it_whatever_its_exit_code()
    {
        var restart = new FakeRestart(Noon.AddHours(-2));
        var run = Coordinator(new ScriptedSteps(), [Missing("features", restart: true), Missing("wsl", needs: ["features"])], restart);

        await StartAndWaitAsync(run);

        Assert.Equal(SetupStepStatus.RestartNeeded, run.Current!.Steps[0].Status);
        Assert.True(restart.StartsAfterSignIn);
    }

    [Fact]
    public async Task The_start_after_sign_in_is_arranged_before_a_step_that_may_restart_the_pc_itself()
    {
        var restart = new FakeRestart(Noon.AddHours(-2));
        var arranged = false;
        var runner = new ScriptedSteps { OnRun = _ => arranged = restart.StartsAfterSignIn };

        await StartAndWaitAsync(Coordinator(runner, [Missing("features", restart: true)], restart));

        Assert.True(arranged);
    }

    [Fact]
    public void A_step_that_restarted_the_pc_itself_runs_again_without_asking_for_a_second_restart()
    {
        var state = SetupRunEngine.Start(SetupPlan.Review([Missing("features", restart: true)], true), [], Noon);
        state = SetupRunEngine.Begin(state, "app:features", Noon);

        var (resumed, _) = SetupRunEngine.Resume(state, Noon.AddMinutes(5));
        var done = SetupRunEngine.Complete(resumed, "app:features", new SetupStepOutcome(SetupStepResult.Done, "Done"), Noon.AddMinutes(6));

        Assert.True(done.Finished);
    }

    [Fact]
    public async Task Asking_to_stop_ends_the_run_after_the_step_that_is_running()
    {
        SetupRunCoordinator? run = null;
        var runner = new ScriptedSteps { OnRun = _ => run!.RequestStop() };
        run = Coordinator(runner, [Missing("git"), Missing("node")]);

        await StartAndWaitAsync(run);

        Assert.Equal(["app:git"], runner.Ran);
        Assert.Equal(SetupStepStatus.Done, run.Current!.Steps[0].Status);
        Assert.Equal(SetupStepStatus.Waiting, run.Current.Steps[1].Status);
        Assert.False(run.IsRunning);
    }

    // ---- Script steps (.devbook/domain/dev-pc-management/features.md#script-steps) -----------------

    [Fact]
    public async Task A_row_whose_check_answers_done_is_done_already_and_does_not_run()
    {
        var runner = new ScriptedSteps { CheckedDone = { "already" } };
        var run = Coordinator(runner, [Scripted("folders", check: "already"), Scripted("caches", check: "not-yet")], ReadScripts("folders.ps1", "caches.ps1"));

        var review = await run.ReviewAsync(Ct);

        Assert.Equal(["folders"], review.AlreadyDone);
        Assert.Equal(["app:caches"], Keys(review.Steps));
        Assert.Equal(["already", "not-yet"], runner.Checked);
    }

    [Fact]
    public async Task A_check_that_runs_a_script_not_read_yet_does_not_run_and_shows_the_script()
    {
        var runner = new ScriptedSteps { CheckedDone = { "powershell" } };
        var scripts = ReadScripts("herdr.ps1");
        scripts.Content["test-pc.ps1"] = "Test-Path D:\\";
        var run = Coordinator(runner, [Scripted("herdr", check: "powershell", checkArgs: ["-File", "test-pc.ps1", "-Step", "herdr"])], scripts);

        var review = await run.ReviewAsync(Ct);

        Assert.Empty(runner.Checked);
        Assert.Equal(["app:herdr"], Keys(review.Steps));
        Assert.Equal(["test-pc.ps1"], review.ScriptsToRead.Select(read => read.Script.Name));
    }

    [Fact]
    public async Task The_review_shows_a_script_before_its_first_run_and_again_after_it_changed()
    {
        var scripts = new FakeScripts { Content = { ["wsl.ps1"] = "dism /enable" } };
        var run = Coordinator(new ScriptedSteps(), [Scripted("wsl")], scripts);

        var first = await run.ReviewAsync(Ct);
        await run.StartAsync(first, [], Ct);
        await run.Completion;
        await run.DiscardAsync(Ct);
        var unchanged = await run.ReviewAsync(Ct);
        scripts.Content["wsl.ps1"] = "dism /enable /all";
        var changed = await run.ReviewAsync(Ct);

        Assert.False(Assert.Single(first.ScriptsToRead).Changed);
        Assert.Empty(unchanged.ScriptsToRead);
        Assert.True(Assert.Single(changed.ScriptsToRead).Changed);
    }

    [Fact]
    public async Task A_script_changed_since_it_was_read_fails_its_step_without_running()
    {
        var runner = new ScriptedSteps();
        var scripts = ReadScripts("wsl.ps1");
        var run = Coordinator(runner, [Scripted("wsl")], scripts);
        var review = await run.ReviewAsync(Ct);
        scripts.Content["wsl.ps1"] = "Restart-Computer";

        await run.StartAsync(review, [], Ct);
        await run.Completion;

        var step = Assert.Single(run.Current!.Steps);
        Assert.Empty(runner.Ran);
        Assert.Equal(SetupStepStatus.Failed, step.Status);
        Assert.StartsWith("Its script wsl.ps1 changed since you read it", step.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_its_check_finds_done_before_it_runs_ends_done_without_running_or_a_restart()
    {
        var runner = new ScriptedSteps();
        var restart = new FakeRestart(Noon.AddHours(-2));
        var tools = ToolsPaneTests.FakeDevToolService.With(Missing("wsl", restart: true) with
        {
            Setup = new DevToolSetupStep([], false, true, "wsl.ps1", new DevToolCommandSpec("wsl-check", []), null)
        });
        var run = new SetupRunCoordinator(tools, new SetupRunStore(Folders.SetupRunPath), runner, restart, restart, ReadScripts("wsl.ps1"), new FakeTimeProvider(Noon));
        var review = await run.ReviewAsync(Ct);
        runner.CheckedDone.Add("wsl-check");

        await run.StartAsync(review, [], Ct);
        await run.Completion;

        var step = Assert.Single(run.Current!.Steps);
        Assert.Empty(runner.Ran);
        Assert.Equal(SetupStepStatus.Done, step.Status);
        Assert.Null(run.Current.RestartRequestedAt);
        Assert.False(restart.StartsAfterSignIn);
    }

    [Fact]
    public void A_script_only_a_left_out_step_runs_is_not_shown_to_read()
    {
        var review = SetupPlan.Review([Scripted("wsl"), Scripted("docker")], true) with
        {
            ScriptsToRead = [new(new SetupScript("wsl.ps1", "", "a"), false), new(new SetupScript("docker.ps1", "", "b"), false)]
        };

        Assert.Equal(["docker.ps1"], review.ScriptsToReadFor(["app:wsl"]).Select(read => read.Script.Name));
        Assert.Empty(review.ScriptsToReadFor(["app:wsl", "app:docker"]));
    }

    [Fact]
    public void A_script_step_says_whether_its_row_has_a_check()
    {
        var review = SetupPlan.Review([Scripted("with", check: "check"), Scripted("without")], true);

        Assert.True(review.Steps.Single(step => step.Key == "app:with").HasCheck);
        Assert.False(review.Steps.Single(step => step.Key == "app:without").HasCheck);
    }

    /// <summary>herdr answers its detect command and has no published version, so only its check can say
    /// that something is left to do.</summary>
    [Fact]
    public async Task An_installed_program_whose_check_fails_is_a_step_that_runs_its_script()
    {
        var herdr = Answering(Scripted("herdr", check: "check"));

        var review = await Coordinator(new ScriptedSteps(), [herdr], ReadScripts("herdr.ps1")).ReviewAsync(Ct);

        Assert.Equal("herdr.ps1", Assert.Single(review.Steps).Script);
        Assert.Empty(review.ByHand);
        Assert.Empty(review.AlreadyDone);
    }

    [Fact]
    public async Task An_installed_program_whose_check_script_is_not_read_yet_is_a_step_that_shows_the_script()
    {
        var herdr = Answering(Scripted("herdr", check: "powershell", checkArgs: ["-File", "test-pc.ps1"]));
        var scripts = ReadScripts("herdr.ps1");
        scripts.Content["test-pc.ps1"] = "Test-Path D:\\";

        var review = await Coordinator(new ScriptedSteps(), [herdr], scripts).ReviewAsync(Ct);

        Assert.Equal(["app:herdr"], Keys(review.Steps));
        Assert.Equal(["test-pc.ps1"], review.ScriptsToRead.Select(read => read.Script.Name));
    }

    [Fact]
    public void An_installed_program_without_a_check_is_no_step()
    {
        var review = SetupPlan.Review([Answering(Scripted("tool"))], true);

        Assert.Empty(review.Steps);
        Assert.Empty(review.ByHand);
    }

    // ---- Rows the listing finds in place: their check decides ------------------------------------

    [Fact]
    public async Task A_row_in_place_whose_check_fails_is_a_step_that_runs_its_script()
    {
        var runner = new ScriptedSteps();
        var run = Coordinator(runner, [UpToDate(Scripted("caches", check: "check"))], ReadScripts("caches.ps1"));

        var review = await run.ReviewAsync(Ct);
        await run.StartAsync(review, [], Ct);
        await run.Completion;

        Assert.Equal(["app:caches"], Keys(review.Steps));
        Assert.Empty(review.AlreadyDone);
        Assert.Equal(["app:caches"], runner.Ran);
    }

    [Fact]
    public async Task A_row_in_place_whose_check_passes_is_done_already()
    {
        var runner = new ScriptedSteps { CheckedDone = { "check" } };

        var review = await Coordinator(runner, [UpToDate(Scripted("caches", check: "check"))], ReadScripts("caches.ps1")).ReviewAsync(Ct);

        Assert.Equal(["check"], runner.Checked);
        Assert.Empty(review.Steps);
        Assert.Equal(["caches"], review.AlreadyDone);
        Assert.Empty(review.NotChecked);
    }

    [Fact]
    public async Task A_row_in_place_whose_check_did_not_run_stays_done_and_is_named_as_not_checked()
    {
        var runner = new ScriptedSteps { NotRunning = { "hangs" } };
        var run = Coordinator(
            runner,
            [UpToDate(Scripted("docker", check: "hangs")), UpToDate(Scripted("folders", check: "powershell", checkArgs: ["-File", "gone.ps1"])), Current("git")],
            ReadScripts("docker.ps1", "folders.ps1"));

        var review = await run.ReviewAsync(Ct);

        Assert.Empty(review.Steps);
        Assert.Equal(["docker", "folders", "git"], review.AlreadyDone);
        Assert.Equal(["docker", "folders"], review.NotChecked);
    }

    [Fact]
    public async Task A_row_in_place_whose_check_script_is_not_read_yet_is_a_step_that_shows_the_script()
    {
        var runner = new ScriptedSteps();
        var scripts = ReadScripts("caches.ps1");
        scripts.Content["test-pc.ps1"] = "Test-Path D:\\";

        var review = await Coordinator(runner, [UpToDate(Scripted("caches", check: "powershell", checkArgs: ["-File", "test-pc.ps1"]))], scripts).ReviewAsync(Ct);

        Assert.Empty(runner.Checked);
        Assert.True(Assert.Single(review.Steps).InPlace);
        Assert.Empty(review.AlreadyDone);
        Assert.Equal(["test-pc.ps1"], review.ScriptsToRead.Select(read => read.Script.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_step_in_place_whose_check_does_not_run_ends_done_without_running(bool versionKnown)
    {
        var runner = new ScriptedSteps { NotRunning = { "powershell" } };
        var scripts = ReadScripts("tool.ps1");
        scripts.Content["test-pc.ps1"] = "Test-Path D:\\";
        var row = Scripted("tool", check: "powershell", checkArgs: ["-File", "test-pc.ps1"]);
        var run = Coordinator(runner, [versionKnown ? UpToDate(row) : Answering(row)], scripts);

        await StartAndWaitAsync(run);

        var step = Assert.Single(run.Current!.Steps);
        Assert.Equal(["powershell"], runner.Checked);
        Assert.Empty(runner.Ran);
        Assert.Equal(SetupStepStatus.Done, step.Status);
        Assert.Equal("Done, not checked: it is on this PC, but its check could not run", step.Message);
    }

    [Fact]
    public async Task A_failed_step_in_place_tried_again_is_not_called_done_by_a_check_that_does_not_run()
    {
        var runner = new ScriptedSteps { NotRunning = { "check" }, Failing = { "app:tool" } };
        var run = Coordinator(runner, [Answering(Scripted("tool", check: "check"))], ReadScripts("tool.ps1"));
        var review = await run.ReviewAsync(Ct);
        runner.NotRunning.Clear();
        await run.StartAsync(review, [], Ct);
        await run.Completion;

        runner.NotRunning.Add("check");
        await run.RetryAsync("app:tool", Ct);
        await run.Completion;

        Assert.Equal(["app:tool", "app:tool"], runner.Ran);
        Assert.Equal(SetupStepStatus.Failed, Assert.Single(run.Current!.Steps).Status);
    }

    [Fact]
    public async Task A_step_in_place_the_app_closed_on_is_not_called_done_by_a_check_that_does_not_run()
    {
        SetupRunState? saved = null;
        var store = new SetupRunStore(Folders.SetupRunPath);
        var runner = new ScriptedSteps { NotRunning = { "check" }, OnRun = _ => saved ??= store.Load() };
        var row = Answering(Scripted("tool", check: "check"));
        var run = Coordinator(runner, [row], ReadScripts("tool.ps1"));
        var review = await run.ReviewAsync(Ct);
        runner.NotRunning.Clear();
        await run.StartAsync(review, [], Ct);
        await run.Completion;

        store.Save(saved!);
        runner.NotRunning.Add("check");
        var reopened = Coordinator(runner, [row], ReadScripts("tool.ps1"));
        await reopened.ResumeAsync(Ct);
        await reopened.Completion;

        Assert.Equal(["app:tool", "app:tool"], runner.Ran);
    }

    [Fact]
    public async Task A_step_in_place_that_waits_for_the_person_is_still_checked_and_holds_nothing_back()
    {
        var runner = new ScriptedSteps { CheckedDone = { "powershell" } };
        var run = Coordinator(runner, [Manual("bios"), UncheckedInPlace("docker", needs: "bios"), Missing("pc-check", needs: ["docker"])], UnreadCheck("docker.ps1"));

        await StartAndWaitAsync(run);

        var docker = run.Current!.Find("app:docker")!;
        Assert.Equal((SetupStepStatus.Done, false), (docker.Status, docker.InPlace));
        Assert.Equal(["app:pc-check"], runner.Ran);
        Assert.True(run.Current.Finished);
    }

    [Fact]
    public async Task A_step_in_place_left_to_do_waits_for_the_person_before_its_script_runs()
    {
        var runner = new ScriptedSteps();
        var run = Coordinator(runner, [Manual("bios"), UncheckedInPlace("docker", needs: "bios")], UnreadCheck("docker.ps1"));

        await StartAndWaitAsync(run);
        var held = Assert.Single(run.Current!.Steps);
        var ranBefore = runner.Ran.ToList();
        await run.SetHandDoneAsync("app:bios", done: true, Ct);
        await run.Completion;

        Assert.Equal((SetupStepStatus.HeldBack, "Waits for you: bios."), (held.Status, held.Message));
        Assert.Empty(ranBefore);
        Assert.Equal(["app:docker"], runner.Ran);
    }

    [Theory]
    [InlineData(true, SetupStepStatus.Done)]
    [InlineData(false, SetupStepStatus.HeldBack)]
    public async Task A_step_in_place_whose_need_failed_ends_as_its_check_answers_without_running(bool done, SetupStepStatus status)
    {
        var runner = new ScriptedSteps { Failing = { "app:wsl" } };
        if (done) runner.CheckedDone.Add("powershell");
        var run = Coordinator(runner, [Missing("wsl"), UncheckedInPlace("docker", needs: "wsl")], UnreadCheck("docker.ps1"));

        await StartAndWaitAsync(run);

        Assert.Equal(["powershell"], runner.Checked);
        Assert.Equal(["app:wsl"], runner.Ran);
        Assert.Equal(status, run.Current!.Find("app:docker")!.Status);
        Assert.True(run.Current.Finished);
    }

    [Fact]
    public async Task A_step_in_place_is_checked_only_after_the_step_it_needs_ran()
    {
        var runner = new ScriptedSteps();
        var checkedBefore = new List<int>();
        runner.OnRun = _ => checkedBefore.Add(runner.Checked.Count);
        var run = Coordinator(runner, [UncheckedInPlace("docker", needs: "wsl"), Missing("wsl")], UnreadCheck("docker.ps1"));

        await StartAndWaitAsync(run);

        Assert.Equal(["app:wsl", "app:docker"], runner.Ran);
        Assert.Equal([0, 1], checkedBefore);
    }

    [Fact]
    public async Task A_step_in_place_that_needs_a_restart_put_off_waits_for_it_without_its_check()
    {
        var runner = new ScriptedSteps { Restarting = { "app:wsl" } };
        var run = Coordinator(runner, [Missing("wsl"), UncheckedInPlace("docker", needs: "wsl")], UnreadCheck("docker.ps1"));

        await StartAndWaitAsync(run);
        await run.RestartLaterAsync(Ct);
        await run.Completion;

        Assert.Empty(runner.Checked);
        Assert.Equal(SetupStepStatus.Waiting, run.Current!.Find("app:docker")!.Status);
    }

    [Fact]
    public async Task A_row_confirmed_by_hand_is_done_without_its_check()
    {
        var runner = new ScriptedSteps();
        var row = Scripted("rules", check: "check") with { ConfirmedByHand = true, Acknowledged = true, Installable = false };

        var review = await Coordinator(runner, [row], ReadScripts("rules.ps1")).ReviewAsync(Ct);

        Assert.Empty(runner.Checked);
        Assert.Empty(review.Steps);
        Assert.Equal(["rules"], review.AlreadyDone);
    }

    [Fact]
    public void A_checklist_row_with_a_script_is_a_step_of_the_run()
    {
        var review = SetupPlan.Review([Manual("pc-check") with { Setup = new DevToolSetupStep([], false, false, "test-pc.ps1", null, null) }], true);

        Assert.Equal("test-pc.ps1", Assert.Single(review.Steps).Script);
        Assert.Empty(review.ByHand);
    }

    // ---- Helpers --------------------------------------------------------------------------------

    /// <summary>A missing row whose step runs <c>&lt;id&gt;.ps1</c>, with a check command when one is named.</summary>
    private static DevToolInfo Scripted(string id, string? check = null, IReadOnlyList<string>? checkArgs = null) =>
        Missing(id) with
        {
            Setup = new DevToolSetupStep([], false, false, $"{id}.ps1", check is null ? null : new DevToolCommandSpec(check, checkArgs ?? []), null)
        };

    /// <summary><paramref name="row"/> as a program that answers, with no version to compare it with.</summary>
    private static DevToolInfo Answering(DevToolInfo row) =>
        row with { Installed = true, InstalledVersion = DevToolOutput.Installed, AvailableVersion = DevToolOutput.Unknown };

    /// <summary><paramref name="row"/> as a program the listing finds on this PC in its newest version.</summary>
    private static DevToolInfo UpToDate(DevToolInfo row) =>
        row with { Installed = true, InstalledVersion = "1.0", AvailableVersion = "1.0" };

    /// <summary>A row in place that is a step of the run, because its check's script is not read yet.</summary>
    private static DevToolInfo UncheckedInPlace(string id, string needs)
    {
        var row = UpToDate(Scripted(id, check: "powershell", checkArgs: ["-File", "test-pc.ps1"]));
        return row with { Setup = row.Setup! with { Needs = [needs] } };
    }

    /// <summary><see cref="ReadScripts"/>, with the check's own script not read yet.</summary>
    private static FakeScripts UnreadCheck(params string[] read)
    {
        var scripts = ReadScripts(read);
        scripts.Content["test-pc.ps1"] = "Test-Path D:\\";
        return scripts;
    }

    /// <summary>A scripts folder holding <paramref name="names"/>, each read already in its present content.</summary>
    private static FakeScripts ReadScripts(params string[] names)
    {
        var scripts = new FakeScripts();
        foreach (var name in names)
        {
            scripts.Content[name] = $"# {name}";
            scripts.ReadHashes[name] = $"hash:# {name}";
        }

        return scripts;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    private static IReadOnlyList<string> Keys(IEnumerable<SetupStepRecord> steps) => [.. steps.Select(step => step.Key)];

    private SetupRunCoordinator Coordinator(ScriptedSteps runner, IReadOnlyList<DevToolInfo> tools, FakeRestart? restart = null) =>
        Coordinator(runner, ToolsPaneTests.FakeDevToolService.With([.. tools]), restart ?? new FakeRestart(Noon.AddHours(-2)), out _);

    private SetupRunCoordinator Coordinator(ScriptedSteps runner, IReadOnlyList<DevToolInfo> tools, FakeScripts scripts) =>
        new(ToolsPaneTests.FakeDevToolService.With([.. tools]), new SetupRunStore(Folders.SetupRunPath), runner, new FakeRestart(Noon.AddHours(-2)), new FakeRestart(Noon.AddHours(-2)), scripts, new FakeTimeProvider(Noon));

    private SetupRunCoordinator Coordinator(ScriptedSteps runner, ToolsPaneTests.FakeDevToolService tools, FakeRestart restart) =>
        Coordinator(runner, tools, restart, out _);

    private SetupRunCoordinator Coordinator(ScriptedSteps runner, ToolsPaneTests.FakeDevToolService tools, FakeRestart restart, out FakeRestart used)
    {
        used = restart;
        return new SetupRunCoordinator(tools, new SetupRunStore(Folders.SetupRunPath), runner, restart, restart, new FakeScripts(), new FakeTimeProvider(Noon));
    }

    private static async Task StartAndWaitAsync(SetupRunCoordinator run)
    {
        await run.StartAsync(await run.ReviewAsync(Ct), [], Ct);
        await run.Completion;
    }

    private static DevToolInfo Missing(string id, bool admin = false, bool restart = false, bool installable = true, bool enabled = true, IReadOnlyList<string>? needs = null) =>
        Row(id, installed: false, enabled) with
        {
            Installable = installable,
            Setup = new DevToolSetupStep(needs ?? [], admin, restart, null, null, null)
        };

    /// <summary>A row the app installs through a program that is not on this PC yet.</summary>
    private static DevToolInfo Extension(string id, string needs) => Missing(id, installable: false, needs: [needs]) with { InstalledByApp = true };

    private static DevToolInfo Current(string id) => Row(id, installed: true, enabled: true) with { InstalledVersion = "1.0", AvailableVersion = "1.0" };

    private static DevToolInfo Manual(string id) => Row(id, installed: false, enabled: true) with { ConfirmedByHand = true, Installable = false };

    private static DevToolInfo Row(string id, bool installed, bool enabled) =>
        new($"app:{id}", DevToolKind.Application, id, "winget", enabled, installed, installed ? "1.0" : "not installed", "1.0", installed ? "Up to date" : "Not installed")
        {
            Hosts = DevToolHosts.None
        };

    /// <summary>Runs every step done, except the ones it is told fail or ask for a restart (once each).</summary>
    private sealed class ScriptedSteps : ISetupStepRunner
    {
        public HashSet<string> Failing { get; } = [];

        public HashSet<string> Restarting { get; } = [];

        /// <summary>Whether a step that asks for a restart runs again after it.</summary>
        public bool RunsAgain { get; init; }

        public List<string> Ran { get; } = [];

        public Action<SetupStepRecord>? OnRun { get; set; }

        /// <summary>The checks that answer done, by their command; every other check answers not done.</summary>
        public HashSet<string> CheckedDone { get; } = [];

        /// <summary>The checks that give no answer, by their command.</summary>
        public HashSet<string> NotRunning { get; } = [];

        public List<string> Checked { get; } = [];

        public Task<SetupCheckResult> CheckAsync(DevToolCommandSpec check, CancellationToken ct = default)
        {
            Checked.Add(check.Command);
            return Task.FromResult(
                NotRunning.Contains(check.Command) ? SetupCheckResult.NotRun
                : CheckedDone.Contains(check.Command) ? SetupCheckResult.Done
                : SetupCheckResult.NotDone);
        }

        public Task<SetupStepOutcome> RunAsync(SetupStepRecord step, CancellationToken ct = default)
        {
            lock (Ran)
            {
                Ran.Add(step.Key);
            }

            OnRun?.Invoke(step);

            return Task.FromResult(
                Failing.Contains(step.Key) ? new SetupStepOutcome(SetupStepResult.Failed, "Failed with exit code 1")
                : Restarting.Remove(step.Key) ? new SetupStepOutcome(SetupStepResult.RestartNeeded, "Done, restart needed", "Restart, then try again.") { RunsAgainAfterRestart = RunsAgain }
                : new SetupStepOutcome(SetupStepResult.Done, "Done"));
        }
    }

    /// <summary>A scripts folder held in memory, and which content of each script was read.</summary>
    private sealed class FakeScripts : ISetupScripts
    {
        public Dictionary<string, string> Content { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> ReadHashes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public SetupScript? Read(string name) =>
            Content.TryGetValue(name, out var text) ? new SetupScript(name, text, $"hash:{text}") : null;

        public string? LastRead(string name) => ReadHashes.GetValueOrDefault(name);

        public void MarkRead(IReadOnlyCollection<SetupScript> scripts)
        {
            foreach (var script in scripts)
            {
                ReadHashes[script.Name] = script.Hash;
            }
        }
    }

    private sealed class FakeRestart(DateTimeOffset bootedAt) : ISetupRestart, IWingetCheck
    {
        public DateTimeOffset BootedAt { get; } = bootedAt;

        public bool StartsAfterSignIn { get; set; }

        public Task<bool> StartAfterSignInAsync(CancellationToken ct = default)
        {
            StartsAfterSignIn = true;
            return Task.FromResult(true);
        }

        public Task CancelStartAfterSignInAsync(CancellationToken ct = default)
        {
            StartsAfterSignIn = false;
            return Task.CompletedTask;
        }

        public Task<bool> RestartAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(true);
    }
}
