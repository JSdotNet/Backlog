using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.Extensions;
using Backlog.Modules.Insights.UI;
using Backlog.Modules.Insights.UI.Parts;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The dashboard's Drift at a glance part: a bar of the last verdict per unit, the units
/// that need a look filtered by direction with the aligned ones behind Show all, the open
/// drift issues beside them, and the sync-failed ones called out.
/// <para>
/// Through the module's own derivation over scripted ports, so what is asserted is what a
/// host shows.
/// </para>
/// </summary>
public sealed class InsightsDriftPartTests
{
    private static readonly DateTimeOffset Checked = new(2026, 10, 5, 4, 30, 0, TimeSpan.Zero);

    private static readonly DriftUnit Sessions = new(
        "backlog", ".devbook/domain/sessions/domain.md#delivery-run", "aggregate", "push",
        ".devbook/domain/sessions/context.md", "spec-ahead", "pr", "https://github.com/JSdotNet/Backlog/pull/950", Checked);

    private static readonly DriftUnit Inbox = new(
        "backlog", ".devbook/domain/inbox/features.md#quick-capture", "feature", "pull",
        ".devbook/domain/inbox/context.md", "code-ahead", "failed", null, Checked);

    private static readonly DriftUnit Tasks = new(
        "backlog", ".devbook/domain/tasks/domain.md#task", "aggregate", "report",
        null, "aligned", "none", null, Checked);

    private static readonly DriftIssue InboxIssue = new(
        "backlog", 913, "[Devbook drift] .devbook/domain/inbox/features.md#quick-capture",
        "https://github.com/JSdotNet/Backlog/issues/913", SyncFailed: true);

    private static readonly DriftIssue OtherIssue = new(
        "backlog", 914, "[Devbook drift] .devbook/domain/tasks/domain.md#task-list",
        "https://github.com/JSdotNet/Backlog/issues/914", SyncFailed: false);

    [Fact]
    public void The_units_that_need_a_look_read_with_their_last_verdict_and_the_aligned_are_folded_away()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues(OtherIssue, InboxIssue));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Equal("Last verdict per unit", part.Find("[data-testid='dashboard-drift'] .dashboard-part__title").TextContent);

        // One table, no per-direction sections: the direction is a column and a filter.
        var table = part.Find("[data-testid='dashboard-drift-units-table']");
        Assert.Empty(table.QuerySelectorAll(".data-table__group-name"));

        var verdicts = part.FindAll("[data-testid='dashboard-drift-unit-verdict']");
        Assert.Equal(["spec-ahead", "code-ahead"], verdicts.Select(badge => badge.TextContent));
        Assert.Contains("badge--sync-verdict-spec-ahead", verdicts[0].ClassName, StringComparison.Ordinal);

        // The badge leads to what the sweep opened, where there is something.
        Assert.Equal("https://github.com/JSdotNet/Backlog/pull/950", verdicts[0].GetAttribute("href"));
        Assert.Equal("SPAN", verdicts[1].TagName);

        // The shared folder is dropped from the label and kept in the title, with the kind.
        var first = table.QuerySelector("tbody tr td")!;
        Assert.StartsWith("domain/sessions/domain.md#delivery-run", first.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal($"{Sessions.Unit} (aggregate)", first.GetAttribute("title"));

        // The direction reads as the way the sweep carries the change.
        Assert.Equal(
            ["Chapter → code", "Code → chapter"],
            table.QuerySelectorAll("tbody tr").Select(row => row.QuerySelectorAll("td")[1].TextContent));

        Assert.Contains("3", part.Find("[data-testid='dashboard-drift-units']").TextContent, StringComparison.Ordinal);

        // The aligned unit is hidden behind Show all N, and Show all reveals it.
        var note = part.Find("[data-testid='dashboard-drift-aligned-note']");
        Assert.Contains("1 aligned unit hidden.", note.TextContent, StringComparison.Ordinal);
        Assert.Equal("Show all 3", part.Find("[data-testid='dashboard-drift-show-all']").TextContent);

        part.Find("[data-testid='dashboard-drift-show-all']").Click();

        part.WaitForAssertion(() => Assert.Equal(
            ["spec-ahead", "code-ahead", "aligned"],
            part.FindAll("[data-testid='dashboard-drift-unit-verdict']").Select(badge => badge.TextContent)));
        var toggle = part.Find("[data-testid='dashboard-drift-show-all']");
        Assert.Equal("Hide the 1 aligned", toggle.TextContent);
        Assert.Equal("true", toggle.GetAttribute("aria-expanded"));

        // And Hide folds it away again.
        toggle.Click();

        part.WaitForAssertion(() => Assert.Equal(
            ["spec-ahead", "code-ahead"],
            part.FindAll("[data-testid='dashboard-drift-unit-verdict']").Select(badge => badge.TextContent)));
        Assert.Equal("false", part.Find("[data-testid='dashboard-drift-show-all']").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void The_verdict_bar_counts_the_last_verdict_of_every_unit()
    {
        var conflict = Sessions with { Unit = ".devbook/domain/sync/domain.md#sync", Verdict = "conflict" };
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks, conflict), new ScriptedIssues());

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        // The legend names all five verdicts, in the vocabulary's order, with a count each.
        var legend = part.FindAll("[data-testid='dashboard-drift-verdict-count']");
        Assert.Equal(
            ["aligned", "code-ahead", "spec-ahead", "conflict", "unresolved"],
            legend.Select(item => item.GetAttribute("data-verdict")));
        Assert.Equal(
            ["1", "1", "1", "1", "0"],
            legend.Select(item => item.QuerySelector(".dashboard-drift__verdict-count")!.TextContent));

        // The bar draws only the verdicts some unit holds, each as wide as its count.
        var segments = part.FindAll("[data-testid='dashboard-drift-verdict-segment']");
        Assert.Equal(["aligned", "code-ahead", "spec-ahead", "conflict"], segments.Select(segment => segment.GetAttribute("data-verdict")));
        Assert.All(segments, segment => Assert.Equal("flex-grow: 1", segment.GetAttribute("style")));
        Assert.Equal("true", part.Find(".dashboard-drift__verdict-track").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void The_direction_filter_narrows_the_units_to_pull_or_push()
    {
        var reportDrift = Tasks with { Unit = ".devbook/domain/tasks/domain.md#plan", Verdict = "unresolved" };
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks, reportDrift), new ScriptedIssues());

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Equal("true", part.Find("[data-testid='dashboard-drift-direction-all']").GetAttribute("aria-checked"));
        Assert.Equal(3, part.FindAll("[data-testid='dashboard-drift-unit-verdict']").Count);

        // Code → chapter is the pull direction.
        part.Find("[data-testid='dashboard-drift-direction-pull']").Click();
        part.WaitForAssertion(() => Assert.Equal(
            ["code-ahead"],
            part.FindAll("[data-testid='dashboard-drift-unit-verdict']").Select(badge => badge.TextContent)));
        Assert.Equal("true", part.Find("[data-testid='dashboard-drift-direction-pull']").GetAttribute("aria-checked"));

        // Chapter → code is the push direction.
        part.Find("[data-testid='dashboard-drift-direction-push']").Click();
        part.WaitForAssertion(() => Assert.Equal(
            ["spec-ahead"],
            part.FindAll("[data-testid='dashboard-drift-unit-verdict']").Select(badge => badge.TextContent)));

        // The bar is every unit's whatever the filter says.
        Assert.Equal(4, part.FindAll("[data-testid='dashboard-drift-verdict-segment']").Count);
    }

    [Fact]
    public void A_direction_with_only_aligned_units_says_so_and_offers_them()
    {
        var pulledAligned = Inbox with { Verdict = "aligned" };
        using var context = Context(new ScriptedUnits(Sessions, pulledAligned), new ScriptedIssues());

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        part.Find("[data-testid='dashboard-drift-direction-pull']").Click();

        part.WaitForAssertion(() => Assert.Contains(
            "Every unit here is aligned with its code.",
            part.Find("[data-testid='dashboard-drift-units-table']").TextContent,
            StringComparison.Ordinal));
        Assert.Equal("Show all 1", part.Find("[data-testid='dashboard-drift-show-all']").TextContent);
    }

    [Fact]
    public void A_unit_whose_drift_issue_carries_sync_failed_says_so_and_the_issue_leads()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues(OtherIssue, InboxIssue));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        var failed = Assert.Single(part.FindAll("[data-testid='dashboard-drift-unit-failed']"));
        Assert.Contains("dashboard-drift__unit--failed", failed.Closest("tr")!.ClassName, StringComparison.Ordinal);

        Assert.Contains("2", part.Find("[data-testid='dashboard-drift-issues-open']").TextContent, StringComparison.Ordinal);
        Assert.Contains("1", part.Find("[data-testid='dashboard-drift-sync-failed']").TextContent, StringComparison.Ordinal);

        // A side list, sync-failed first: those are the ones waiting on a person.
        var list = part.Find("aside[data-testid='dashboard-drift-issues']");
        var links = list.QuerySelectorAll("[data-testid='dashboard-drift-issue-link']");
        Assert.Equal(["https://github.com/JSdotNet/Backlog/issues/913", "https://github.com/JSdotNet/Backlog/issues/914"], links.Select(link => link.GetAttribute("href")));

        // The failed one wears the badge and the tint; the title reads without its prefix.
        var badge = Assert.Single(list.QuerySelectorAll("[data-testid='dashboard-drift-issue-failed']"));
        Assert.Equal("sync-failed", badge.TextContent);
        var items = list.QuerySelectorAll("[data-testid='dashboard-drift-issue']");
        Assert.Contains("dashboard-drift__issue--failed", items[0].ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("dashboard-drift__issue--failed", items[1].ClassName, StringComparison.Ordinal);
        Assert.Contains("domain/inbox/features.md#quick-capture", items[0].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("[Devbook drift]", items[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Issues_github_cannot_read_show_a_dash_not_a_zero_and_the_units_stay()
    {
        using var context = Context(new ScriptedUnits(Sessions), new ScriptedIssues { Availability = InsightAvailability.Unavailable("GitHub is not signed in.") });

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Single(part.FindAll("[data-testid='dashboard-drift-unit-verdict']"));
        Assert.Contains("—", part.Find("[data-testid='dashboard-drift-issues-open']").TextContent, StringComparison.Ordinal);
        // One sentence, the reason, rather than a heading and a note disagreeing about how
        // much was read.
        var table = part.Find("[data-testid='dashboard-drift-issues']").TextContent;
        Assert.Contains("The drift issues could not be read: GitHub is not signed in.", table, StringComparison.Ordinal);
        Assert.DoesNotContain("Some repositories", table, StringComparison.Ordinal);

        // Said once: the tile keeps its dash and leaves the reason to the table.
        Assert.DoesNotContain("GitHub is not signed in.", part.Find("[data-testid='dashboard-drift-issues-open']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_partial_read_says_the_count_is_a_floor_in_plain_sight_under_the_tile()
    {
        using var context = Context(new ScriptedUnits(Sessions), new ScriptedIssues(OtherIssue) { Complete = false, Failure = "gh: Validation Failed (HTTP 422)" });

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        var floor = part.Find("[data-testid='dashboard-drift-issues-floor']");
        Assert.Contains("so the issues listed are a floor", floor.TextContent, StringComparison.Ordinal);
        Assert.Empty(floor.QuerySelectorAll(".info-hint__trigger"));
        Assert.Single(part.FindAll("[data-testid='dashboard-drift-issue-link']"));
    }

    [Fact]
    public void Neither_source_answering_is_unavailable_with_the_reason()
    {
        using var context = Context(new ScriptedUnits { Available = false }, new ScriptedIssues { Availability = InsightAvailability.Unavailable("GitHub is not signed in.") });

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        var status = part.Find("[data-testid='dashboard-drift-status']");
        Assert.Contains("keeps no devbook sync verdicts", status.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_window_asks_nothing_new_and_the_repository_chips_do()
    {
        var issues = new ScriptedIssues();
        using var context = Context(new ScriptedUnits(Sessions), issues);

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));
        Assert.Single(issues.Asked);

        part.Render(parameters => parameters.Add(p => p.Scope, InsightsScope.Default with { Period = InsightsPeriod.FourWeeks }));
        Assert.Single(issues.Asked);

        // The issues are kept per set of repositories asked about (entry 21): the one
        // configured repository in focus is the question already answered, and a focus
        // that narrows to a different set is a new one.
        part.Render(parameters => parameters.Add(p => p.Scope, InsightsScope.Default with { Repositories = RepositoryFocus.Of("backlog") }));
        Assert.Single(issues.Asked);

        part.Render(parameters => parameters.Add(p => p.Scope, InsightsScope.Default with { Repositories = RepositoryFocus.Of("elsewhere") }));
        part.WaitForAssertion(() => Assert.Equal(2, issues.Asked.Count));
    }

    /// <summary>The issues are kept between asks, so the part's refresh is what goes
    /// back to GitHub (entry 21).</summary>
    [Fact]
    public void Refreshing_the_part_reads_the_issues_again()
    {
        var issues = new ScriptedIssues();
        using var context = Context(new ScriptedUnits(Sessions), issues);

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));
        Assert.Single(issues.Asked);

        part.Find("[data-testid='dashboard-drift-refresh']").Click();

        part.WaitForAssertion(() => Assert.Equal(2, issues.Asked.Count));
    }

    /// <summary>A refresh reads again over figures already drawn: they stay on screen,
    /// under the frame's busy mark, until the new read lands
    /// (interaction-guidelines.md#scoped-loading, "Refresh").</summary>
    [Fact]
    public void A_refresh_keeps_the_figures_drawn_until_the_new_read_lands()
    {
        var issues = new ScriptedIssues(InboxIssue);
        using var context = Context(new ScriptedUnits(Sessions, Inbox), issues);

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));
        var before = part.Find("[data-testid='dashboard-drift'] .dashboard-part__content").TextContent;
        Assert.Contains("quick-capture", before, StringComparison.Ordinal);

        issues.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        part.Find("[data-testid='dashboard-drift-refresh']").Click();

        part.WaitForAssertion(() =>
        {
            Assert.Equal("true", part.Find("[data-testid='dashboard-drift-refresh']").GetAttribute("aria-busy"));
            var content = part.Find("[data-testid='dashboard-drift'] .dashboard-part__content");
            Assert.Equal("true", content.GetAttribute("aria-busy"));
            Assert.Equal(before, content.TextContent);
        });

        issues.Gate.SetResult();

        part.WaitForAssertion(() =>
            Assert.Null(part.Find("[data-testid='dashboard-drift-refresh']").GetAttribute("aria-busy")));
    }

    [Fact]
    public void The_part_sits_in_the_dashboards_devbook_section()
    {
        using var context = new BunitContext();
        context.Services.AddInsightsUseCases();
        _ = context.Services.AddUnavailableInsights("backlog");

        var pane = context.Render<InsightsPane>();

        var part = pane.Find("[data-testid='dashboard-devbook-section'] [data-testid='dashboard-drift']");
        Assert.Contains(InsightsTestHost.UnavailableReason, part.TextContent, StringComparison.Ordinal);
    }

    /// <summary>The frame's subtitle (board Devbook, AC23): units verified, drift issues
    /// open, and sync failed, in one line.</summary>
    [Fact]
    public void The_subtitle_counts_the_units_the_issues_and_the_failed_syncs()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues(OtherIssue, InboxIssue));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Equal(
            "3 units verified · 2 drift issues open · 1 sync failed",
            System.Text.RegularExpressions.Regex.Replace(part.Find("[data-testid='dashboard-drift-summary']").TextContent, @"\s+", " ").Trim());
    }

    /// <summary>"Checked" is how long ago, against the host's clock (AC24).</summary>
    [Fact]
    public void Checked_reads_as_how_long_ago_the_sweep_was()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues());
        context.Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Checked.AddHours(2)));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.All(part.FindAll("[data-testid='dashboard-drift-unit-checked']"), cell => Assert.Equal("2 h ago", cell.TextContent.Trim()));
    }

    /// <summary>The part can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. How long ago still moves on.</summary>
    [Fact]
    public async Task Checked_still_moves_on_once_the_windows_services_are_gone()
    {
        using var context = Context(new ScriptedUnits(Sessions), new ScriptedIssues());
        var window = new ClosingWindow();
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Checked.AddHours(2));
        window.Add<TimeProvider>(context.Services, clock);
        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));
        Assert.Equal("2 h ago", part.Find("[data-testid='dashboard-drift-unit-checked']").TextContent.Trim());

        window.Close();
        clock.Advance(TimeSpan.FromHours(1));
        part.Render();

        Assert.Equal("3 h ago", part.Find("[data-testid='dashboard-drift-unit-checked']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    /// <summary>
    /// Days are counted on the person's calendar (review, Batch D): east of UTC a check at
    /// 01:30 local is "8 h ago" at 10:00 the same morning, though UTC's date for it was the
    /// day before.
    /// </summary>
    [Fact]
    public void Checked_counts_days_on_the_persons_calendar()
    {
        var checkedAt = new DateTimeOffset(2026, 10, 11, 23, 30, 0, TimeSpan.Zero);
        var unit = Sessions with { RecordedAt = checkedAt };
        using var context = Context(new ScriptedUnits(unit), new ScriptedIssues());
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Plus two", TimeSpan.FromHours(2), "Plus two", "Plus two"));
        context.Services.AddSingleton<TimeProvider>(clock);

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Equal("8 h ago", part.Find("[data-testid='dashboard-drift-unit-checked']").TextContent.Trim());
    }

    /// <summary>Each issue says what it is in a sentence and offers the one act the board
    /// draws; both open the issue on GitHub, because the dashboard writes nothing (Q2).</summary>
    [Fact]
    public void Each_issue_has_a_sentence_and_an_action_that_opens_it()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues(OtherIssue, InboxIssue));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        var details = part.FindAll("[data-testid='dashboard-drift-issue-detail']").Select(detail => detail.TextContent).ToList();
        Assert.Equal("backlog #913 — a sweep will not retry until the label is cleared.", details[0]);
        Assert.StartsWith("backlog #914 — ", details[1], StringComparison.Ordinal);

        var actions = part.FindAll("[data-testid='dashboard-drift-issue-action']");
        Assert.Equal(["Clear the label", "Open issue"], actions.Select(action => action.TextContent));
        Assert.Equal(
            ["https://github.com/JSdotNet/Backlog/issues/913", "https://github.com/JSdotNet/Backlog/issues/914"],
            actions.Select(action => action.GetAttribute("href")));
        Assert.All(actions, action => Assert.Equal("_blank", action.GetAttribute("target")));
    }

    /// <summary>The verdict bar and its swatches are drawn in tokens, not literal sizes
    /// (entry 20, AC26).</summary>
    [Fact]
    public void The_verdict_bar_is_sized_in_tokens()
    {
        var css = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");

        foreach (var opening in new[] { ".dashboard-drift__verdict-track {", ".dashboard-drift__verdict-segment {", ".dashboard-drift__verdict-swatch {" })
        {
            var start = css.IndexOf(opening, StringComparison.Ordinal);
            var block = css[start..(css.IndexOf('}', start) + 1)];

            Assert.DoesNotContain("2px", block, StringComparison.Ordinal);
            Assert.DoesNotContain(" 1rem", block, StringComparison.Ordinal);
            Assert.DoesNotContain("0.625rem", block, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Verify measured the Devbook tab scrolling sideways at every width: a long chapter
    /// anchor in an issue title neither wrapped nor truncated, because the issue list and
    /// row were grids whose one auto column grew to the title's unbroken width. The column
    /// may shrink, the head may shrink, and the link gives way inside it - its title is
    /// the part that truncates, with the whole title on hover.
    /// </summary>
    [Fact]
    public void A_long_issue_title_truncates_inside_its_row_rather_than_widening_the_tab()
    {
        var css = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");

        foreach (var opening in new[] { ".dashboard-drift__issue-list {", ".dashboard-drift__issue {" })
        {
            Assert.Contains("grid-template-columns: minmax(0, 1fr);", Block(css, opening), StringComparison.Ordinal);
        }

        Assert.Contains("min-width: 0;", Block(css, ".dashboard-drift__issue-head {"), StringComparison.Ordinal);

        var link = Block(css, ".dashboard-drift__issue-head > .integration-link {");
        Assert.Contains("min-width: 0;", link, StringComparison.Ordinal);
        Assert.Contains("max-width: 100%;", link, StringComparison.Ordinal);
    }

    [Fact]
    public void An_issue_link_carries_its_whole_title_on_hover()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues(OtherIssue));

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        part.WaitForAssertion(() => Assert.NotEmpty(part.FindAll("[data-testid='dashboard-drift-issue-link']")));

        Assert.Contains(
            "domain/tasks/domain.md#task-list",
            part.Find("[data-testid='dashboard-drift-issue-link']").GetAttribute("title"),
            StringComparison.Ordinal);
    }

    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");
        return css[start..(css.IndexOf('}', start) + 1)];
    }

    [Fact]
    public void The_direction_filter_is_one_choice()
    {
        using var context = Context(new ScriptedUnits(Sessions, Inbox, Tasks), new ScriptedIssues());

        var part = context.Render<DriftPart>(parameters => parameters.Add(p => p.Scope, InsightsScope.Default));

        Assert.Equal("radiogroup", part.Find("[data-testid='dashboard-drift-direction']").GetAttribute("role"));
    }

    private static BunitContext Context(IDriftUnitSource units, IDriftIssueSource issues)
    {
        var context = new BunitContext();
        context.Services.AddInsightsUseCases();

        _ = context.Services.AddUnavailableInsights("backlog");
        context.Services.AddSingleton(units);
        context.Services.AddSingleton(issues);
        context.Services.AddInsightsModule();

        return context;
    }

    private sealed class ScriptedUnits(params DriftUnit[] units) : IDriftUnitSource
    {
        public bool Available { get; init; } = true;

        public bool IsAvailable => Available;

        public IReadOnlyList<DriftUnit> Units(InsightsRepository repository) =>
            [.. units.Where(unit => unit.RepositoryAlias == repository.Alias)];
    }

    private sealed class ScriptedIssues(params DriftIssue[] issues) : IDriftIssueSource
    {
        public InsightAvailability Availability { get; init; } = InsightAvailability.Available;

        public bool Complete { get; init; } = true;

        public string? Failure { get; init; }

        public List<IReadOnlyList<InsightsRepository>> Asked { get; } = [];

        public Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Availability);

        /// <summary>Holds the next read until released, so a test can look at the part
        /// while it waits.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<DriftIssueRead> GetOpenAsync(
            IReadOnlyList<InsightsRepository> repositories,
            CancellationToken cancellationToken = default)
        {
            Asked.Add(repositories);

            if (Gate is { } gate) await gate.Task;

            return new DriftIssueRead(issues, Complete, Failure);
        }
    }
}
