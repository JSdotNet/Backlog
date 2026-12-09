using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

/// <summary>
/// One proving test per Session Log invariant whose rule this project's suites already
/// cover (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079):
/// the row, its title, the waiting reading and the merge of two surfaces' run files. Each
/// runs with its rule on and again knocked out, and passes only when the knockout turns it
/// red. None of these types is an aggregate, so each rule sits on the type its
/// <c>Enforced at:</c> line names.
/// </summary>
public sealed class SessionLogRuleProofs
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    [ProofFact("sessions.session-log.an-open-waiting-question-makes-a-live-session-waiting")]
    public void A_running_session_holding_an_open_question_reads_waiting()
    {
        Assert.Equal(AgentSessionState.Waiting, WaitingQuestions.StateWith(AgentSessionState.Running, holdsOpenQuestion: true));
        Assert.Equal(AgentSessionState.Finished, WaitingQuestions.StateWith(AgentSessionState.Finished, holdsOpenQuestion: true));
    }

    [ProofFact("sessions.session-log.a-run-that-names-no-trigger-was-attended")]
    public void A_run_that_names_no_trigger_is_not_scheduled()
    {
        var attended = SessionRowsTests.Run("run-1", "proven-rules-1a2b3c4d", Noon.AddHours(-1), Noon);

        Assert.False(attended.Scheduled);
        Assert.True((attended with { Trigger = DeliveryRunTriggers.Scheduled }).Scheduled);
    }

    [ProofFact("sessions.session-log.a-session-row-is-called-what-the-desktop-app-calls-it")]
    public void A_session_row_takes_the_sidebar_title_over_the_display_title()
    {
        var row = SessionRow.Of(Session("s1", "the display title") with { DesktopTitle = "the sidebar title" });

        Assert.Equal("the sidebar title", row.Title);
    }

    [ProofFact("sessions.session-log.a-run-only-row-speaks-with-its-runs-facts")]
    public void A_run_only_row_is_titled_by_its_worktree()
    {
        var row = new SessionRow(null, [SessionRowsTests.Run("run-1", "proven-rules-1a2b3c4d", Noon.AddHours(-1), Noon)]);

        Assert.Equal("proven-rules", row.Title);
    }

    [ProofFact("sessions.session-log.a-run-only-row-is-finished")]
    public void A_run_only_row_reads_finished()
    {
        var row = new SessionRow(null, [SessionRowsTests.Run("run-1", "proven-rules-1a2b3c4d", Noon.AddHours(-1), Noon, status: "in_progress")]);

        Assert.Equal(AgentSessionState.Finished, row.State);
    }

    [ProofFact("sessions.session-log.a-row-shows-its-title-less-its-prefix")]
    public void A_prefixed_title_is_shown_without_its_prefix_and_kept_whole_as_raw()
    {
        var reading = SessionTitles.Read("ARTIFACT: Proven rules");

        Assert.Equal("Proven rules", reading.Shown);
        Assert.Equal("ARTIFACT: Proven rules", reading.Raw);
    }

    [ProofFact("sessions.session-log.a-scheduled-row-is-scheduled-whatever-its-title-says")]
    public void A_scheduled_tasks_run_reads_scheduled_though_its_title_has_a_prefix()
    {
        var row = SessionRow.Of(Session("s1", "ARTIFACT: Nightly report") with { ScheduledTask = "nightly-report" });

        Assert.Equal(SessionPurpose.Scheduled, SessionTitles.Of(row).Purpose);
    }

    [ProofFact("sessions.session-log.plan-tags-match-ignoring-case-and-the-leading-plus")]
    public void Two_spellings_of_one_plan_tag_name_one_plan()
    {
        Assert.True(SessionTitles.SameTag("+Proven-Domain-Rules", "proven-domain-rules"));
    }

    [ProofFact("sessions.session-log.two-surfaces-reports-of-one-run-are-one-run")]
    public void Two_dashboards_files_of_one_run_merge_into_one()
    {
        var merged = DeliveryRunMerging.Merge(
        [
            Report("backlog-run", "backlog", "proven-rules-1a2b3c4d", Noon.AddMilliseconds(-224)),
            Report("dashboard-run", "orch-dashboard", "proven-rules-1a2b3c4d", Noon)
        ]);

        Assert.Single(merged);
    }

    [ProofFact("sessions.session-log.the-preferred-surfaces-file-is-a-merged-runs-record")]
    public void The_dashboards_file_is_the_record_though_backlog_sorts_first_by_name()
    {
        var merged = DeliveryRunMerging.Merge(
        [
            Report("backlog-run", "backlog", "proven-rules-1a2b3c4d", Noon.AddMilliseconds(-224)),
            Report("dashboard-run", "orch-dashboard", "proven-rules-1a2b3c4d", Noon)
        ]);

        Assert.Equal("dashboard-run", Assert.Single(merged).Id);
    }

    [ProofFact("sessions.session-log.a-merged-run-stays-in-the-worktree-the-flow-named")]
    public void A_merged_run_keeps_the_backlog_files_folder()
    {
        var merged = DeliveryRunMerging.Merge(
        [
            Report("backlog-run", "backlog", "proven-rules-1a2b3c4d", Noon.AddSeconds(-1)) with { SessionIds = ["s1"] },
            Report("dashboard-run", "orch-dashboard", "backlog-0f0f0f0f", Noon) with { SessionIds = ["s1"] }
        ]);

        var run = Assert.Single(merged);
        Assert.Equal("dashboard-run", run.Id);
        Assert.Equal("proven-rules-1a2b3c4d", run.Worktree);
    }

    private static DeliveryRun Report(string id, string dashboard, string worktree, DateTimeOffset startedAt) =>
        SessionRowsTests.Run(id, worktree, startedAt, startedAt) with { Dashboard = dashboard };

    private static AgentSession Session(string id, string title) =>
        new(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: title,
            WorkingFolder: @"D:\Repos\Backlog",
            Repository: null,
            Branch: null,
            StartedAt: Noon.AddHours(-1),
            LastActivityAt: Noon,
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local);
}
