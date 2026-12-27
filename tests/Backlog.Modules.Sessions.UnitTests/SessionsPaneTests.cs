using Backlog.Modules.Sessions.UI;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The pane asks its port and renders the answer. What is asserted here is the part
/// that is the pane's own: that it opens on the live sessions and says so in both
/// numbers, that the grouping control rearranges the rows without removing any
/// while the view and the environment are the controls that do remove them, that a source which could
/// not be read is named rather than swallowed, and that "no sessions", "nothing
/// live" and "could not read" do not look alike.
/// <para>
/// And, since records started arriving from other environments: that a replicated
/// row says where it came from rather than passing itself off as one this PC read
/// for itself, while a local row is left exactly as it was.
/// </para>
/// </summary>
public sealed class SessionsPaneTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Every_live_session_is_a_row_saying_what_the_agent_recorded()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var rows = pane.FindAll("[data-testid='sessions-row']");

            // The two the machine has liveness evidence for, out of four records.
            Assert.Equal(2, rows.Count);

            // Most recently active first, before any grouping is asked for.
            var first = rows[0];

            Assert.Contains("keen-bose-667825", first.TextContent);
            Assert.Contains("Claude", first.TextContent);
            Assert.Contains("DEV-TOWER", first.TextContent);

            // The mark and the word together: the library draws Claude's and
            // Copilot's own monochrome marks, and the word is beside it.
            Assert.NotEmpty(first.QuerySelectorAll(".provider-mark"));

            // The state arrives as the library's chip, so colour is never the only
            // carrier of it.
            Assert.NotEmpty(first.QuerySelectorAll(".badge--integration-running"));
        });
    }

    /// <summary>
    /// What Claude does not record shows as an em dash rather than as a blank cell or
    /// a repository guessed from the folder. A wrong repository renders exactly as
    /// well as a right one.
    /// </summary>
    [Fact]
    public void What_an_agent_did_not_record_is_an_em_dash()
    {
        using var context = Context([Sample[0]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.Contains("—", pane.Find("[data-testid='sessions-row']").TextContent));
    }

    /// <summary>
    /// The badge answers to the view, and it names both numbers whenever the view
    /// is hiding any. "2 sessions" over a catalog of four would be the badge
    /// agreeing with the rows and lying about the machine.
    /// </summary>
    [Fact]
    public void The_count_beside_the_title_says_how_many_of_how_many()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));

        pane.Find("[data-testid='sessions-view-all']").Click();

        // Nothing hidden, so nothing to qualify.
        pane.WaitForAssertion(() =>
            Assert.Equal("4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));
    }

    [Fact]
    public void Grouping_by_environment_is_a_section_per_machine()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        // All first, deliberately: this test is about the grouping, and measuring it
        // through the live view would make it an assertion about the filter instead.
        ShowAll(pane);
        GroupBy(pane, "machine");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["DEV-LAPTOP", "DEV-TOWER"],
                pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim()));

            Assert.Equal(
                ["1", "3"],
                pane.FindAll("[data-testid='sessions-group-size']").Select(count => count.TextContent.Trim()));

            // The bare number on screen, and what it counts in its title.
            Assert.Equal("3 sessions", pane.FindAll("[data-testid='sessions-group-size']")[1].GetAttribute("title"));
        });
    }

    /// <summary>A section per repository, named as the workspace calls it, and the
    /// rows that name none in a section of their own, last.</summary>
    [Fact]
    public void Grouping_by_repository_is_a_section_per_repository_with_the_unplaced_last()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters.Add(p => p.RepositoryAlias, AliasFor));

        ShowAll(pane);
        GroupBy(pane, "repository");

        pane.WaitForAssertion(() => Assert.Equal(
            ["almanac", "backlog", "JSdotNet/Project-Guidelines-MCP", "No repository"],
            pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim())));
    }

    /// <summary>When puts the live sessions first and the finished ones under the day
    /// they were last active; the sample's finished ones are long past.</summary>
    [Fact]
    public void Grouping_by_when_puts_the_live_sessions_first()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["Live now", "Older"],
                pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim()));
            Assert.Equal(["2", "2"], pane.FindAll("[data-testid='sessions-group-size']").Select(count => count.TextContent.Trim()));
        });
    }

    /// <summary>
    /// Grouping rearranges and never filters. The view is the control that removes
    /// rows, so this holds the view still and moves only the grouping — over the
    /// whole list and over one narrowed to an environment, since a second filter
    /// beside Show must not give the grouping a way to look like it hides a row.
    /// A narrowed list grouped by environment has one section, the environment it
    /// was narrowed to, under the name the option had.
    /// </summary>
    [Theory]
    [InlineData(null, 4, "4 sessions", null)]
    [InlineData("tower", 3, "3 of 4 sessions", "DEV-TOWER")]
    public void Grouping_moves_rows_and_removes_none(string? machine, int rows, string count, string? onlyMachineSection)
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        if (machine is not null)
        {
            pane.Find("[data-testid='sessions-machine-filter'] select").Change(machine);
        }

        pane.WaitForAssertion(() => Assert.Equal(rows, pane.FindAll("[data-testid='sessions-row']").Count));

        foreach (var grouping in new[] { "repository", "machine", "when" })
        {
            GroupBy(pane, grouping);

            pane.WaitForAssertion(() =>
            {
                Assert.Equal(rows, pane.FindAll("[data-testid='sessions-row']").Count);
                Assert.Equal(count, pane.Find("[data-testid='sessions-count']").TextContent.Trim());
            });
        }

        if (onlyMachineSection is not null)
        {
            GroupBy(pane, "machine");
            pane.WaitForAssertion(() =>
                Assert.Equal(onlyMachineSection, Assert.Single(pane.FindAll("[data-testid='sessions-group-name']")).TextContent.Trim()));
        }
    }

    /// <summary>
    /// What the pane opens on: grouped by When, the Live view, and every
    /// environment. Nothing is narrowed by machine yet, so the two rows hidden are
    /// the view's doing alone, and the count is the one Live over four has always
    /// said.
    /// </summary>
    [Fact]
    public void The_pane_opens_grouped_by_when_on_live_across_all_environments()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("when", pane.Find("[data-testid='sessions-grouping-filter'] select").GetAttribute("value"));
            Assert.Equal(
                ["When", "Plan", "Purpose", "Repository", "Machine"],
                pane.FindAll("[data-testid='sessions-grouping-filter'] option").Select(option => option.TextContent.Trim()));
            Assert.Equal("Live now", Assert.Single(pane.FindAll("[data-testid='sessions-group-name']")).TextContent.Trim());

            Assert.Equal("true", pane.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed"));
            Assert.Equal("false", pane.Find("[data-testid='sessions-view-all']").GetAttribute("aria-pressed"));

            AssertAllEnvironments(pane);
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    // --- The view ---------------------------------------------------------

    /// <summary>
    /// Stalled is silence, not an ending. A session nobody has typed at for
    /// three quarters of an hour is still registered on the machine, and a live
    /// view that dropped it would be answering a question about typing rather than
    /// about what is running.
    /// </summary>
    [Fact]
    public void A_stalled_session_is_live_because_silence_is_not_an_ending()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var stalled = pane.FindAll("[data-testid='sessions-row']")
                .Single(row => row.TextContent.Contains("JSdotNet/Almanac"));

            Assert.NotEmpty(stalled.QuerySelectorAll(".badge--integration-stalled"));
        });
    }

    [Fact]
    public void A_finished_session_is_not_in_the_live_view()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.DoesNotContain("JSdotNet/Project-Guidelines-MCP", pane.Markup);
            Assert.Empty(pane.FindAll(".badge--integration-finished"));
        });
    }

    [Fact]
    public void Switching_to_all_brings_the_finished_sessions_back()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(4, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Contains("JSdotNet/Project-Guidelines-MCP", pane.Markup);
            Assert.Equal("false", pane.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed"));
        });
    }

    /// <summary>
    /// A live view over an all-live catalog is hiding nothing, and "2 of 2
    /// sessions" would invite the reader to go looking for the two it left out.
    /// </summary>
    [Fact]
    public void The_count_says_one_number_when_the_view_hides_nothing()
    {
        using var context = Context([Sample[0], Sample[3]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var count = pane.Find("[data-testid='sessions-count']").TextContent.Trim();

            Assert.Equal("2 sessions", count);
            Assert.DoesNotContain(" of ", count);
        });
    }

    /// <summary>
    /// The noun agrees with the total, not with the rows. One session record on the
    /// machine, over, and the pane opens on Live with nothing on screen: "0 of 1
    /// sessions" would have the badge contradicting the number it is quoting, and
    /// this is the shape of catalog — a fresh profile after one session — where the
    /// reader meets it first.
    /// </summary>
    [Fact]
    public void The_count_agrees_with_the_total_when_the_view_hides_the_only_session()
    {
        using var context = Context([Sample[1]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-row']"));
            Assert.Equal("0 of 1 session", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// "No sessions on this PC" over a machine holding three of them would be the
    /// pane blaming the machine for the reader's own filter. The empty state names
    /// the view, and names the way back out of it.
    /// </summary>
    [Fact]
    public void A_view_that_hides_everything_says_so_rather_than_saying_there_is_nothing()
    {
        using var context = Context([Sample[1], Sample[2]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("No live sessions right now.", pane.Markup);
            Assert.DoesNotContain("No sessions on this PC.", pane.Markup);

            // Both states named out loud, so the word "live" in the title above is
            // checkable against something rather than being a term of art.
            Assert.Contains("Choose All to see the 2 sessions it has a record of.", pane.Markup);
        });
    }

    /// <summary>
    /// The subtitle describes the reading, and the reading is the whole catalog.
    /// A capped and filtered list that said "the 2 most recent of 842" would be
    /// attributing the view's subtraction to the cap.
    /// </summary>
    [Fact]
    public void The_subtitle_counts_the_reading_and_not_the_view()
    {
        using var context = Context(Sample, discovered: 842);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var subtitle = pane.Find("[data-testid='sessions-subtitle']").TextContent;

            Assert.Contains("4", subtitle);
            Assert.Contains("842", subtitle);
            Assert.DoesNotContain("2 most recent", subtitle);
        });
    }

    /// <summary>
    /// The choice is not persisted anywhere — not in a store, not in a static
    /// field. A second pane is a second opening, and an opening starts on Live.
    /// </summary>
    [Fact]
    public void Reopening_the_pane_opens_on_live_again()
    {
        using var context = Context(Sample);

        var first = context.Render<SessionsPane>();

        ShowAll(first);
        first.WaitForAssertion(() =>
            Assert.Equal("true", first.Find("[data-testid='sessions-view-all']").GetAttribute("aria-pressed")));

        var second = context.Render<SessionsPane>();

        second.WaitForAssertion(() =>
            Assert.Equal("true", second.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed")));
    }

    [Fact]
    public async Task Reopened_after_narrowing()
    {
        // Given the reader left the list on All, one machine and Group by Repository
        using var context = Context(Sample);
        var first = context.Render<SessionsPane>();
        ShowAll(first);
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll("[data-testid='sessions-machine-filter'] select")));
        first.Find("[data-testid='sessions-machine-filter'] select").Change("tower");
        GroupBy(first, "repository");
        first.WaitForAssertion(() =>
        {
            Assert.Equal("true", first.Find("[data-testid='sessions-view-all']").GetAttribute("aria-pressed"));
            Assert.Equal("tower", first.Find("[data-testid='sessions-machine-filter'] select").GetAttribute("value"));
            Assert.Equal("repository", first.Find("[data-testid='sessions-grouping-filter'] select").GetAttribute("value"));
        });

        // When the reader closes the list and opens it again
        await context.DisposeComponentsAsync();
        var second = context.Render<SessionsPane>();

        // Then it shows Live, All machines and Group by When
        second.WaitForAssertion(() =>
        {
            Assert.Equal("true", second.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed"));
            AssertAllEnvironments(second);
            Assert.Equal("when", second.Find("[data-testid='sessions-grouping-filter'] select").GetAttribute("value"));
        });
    }

    // --- The environment ---------------------------------------------------

    /// <summary>
    /// The select offers every environment the reading holds a record of, headed by
    /// the way out of it. Read off the whole catalog and not the view: the pane
    /// opens on Live, and DEV-LAPTOP's only session is finished, so an option list
    /// derived from the rows on screen would be missing the machine a reader most
    /// plausibly opened this to look for.
    /// </summary>
    [Fact]
    public void The_environment_select_offers_every_machine_with_a_record()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var options = pane.FindAll("[data-testid='sessions-machine-filter'] option");

            Assert.Equal(
                ["All machines", "DEV-LAPTOP", "DEV-TOWER"],
                options.Select(option => option.TextContent.Trim()));

            // The value is the id and the label is the name, which is the whole
            // reason a session carries both.
            Assert.Equal(["", "laptop", "tower"], options.Select(option => option.GetAttribute("value")));
        });
    }

    /// <summary>
    /// Narrowing to one machine keeps only its rows, and the badge names both
    /// numbers — the total is still the catalog's, because the reader's own
    /// subtraction is stated beside it rather than folded into it.
    /// </summary>
    [Fact]
    public void Choosing_an_environment_keeps_only_its_rows_and_says_how_many_of_how_many()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("laptop");

        pane.WaitForAssertion(() =>
        {
            var row = Assert.Single(pane.FindAll("[data-testid='sessions-row']"));

            Assert.Contains("JSdotNet/Project-Guidelines-MCP", row.TextContent);
            Assert.Equal("1 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// The two filters compose, and the badge reports what the two together left
    /// out. Live on DEV-TOWER is the running and the stalled session; the finished
    /// one on the same machine and everything on the laptop are gone.
    /// </summary>
    [Fact]
    public void The_environment_and_the_view_narrow_together()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-machine-filter'] select")));
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("tower");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });

        pane.Find("[data-testid='sessions-view-all']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(3, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Equal("3 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    [Fact]
    public void Choosing_all_environments_again_widens_the_list_back_out()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("laptop");
        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("[data-testid='sessions-row']")));

        // The empty option's value, which is what a select hands back for it.
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(4, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Equal("4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// Live on a machine with nothing live is an empty list, and the empty state
    /// names the machine and the way back out — counting that machine's sessions,
    /// not the PC's. "No sessions on this PC" over a catalog of four would be
    /// blaming the machine for the reader's own two filters.
    /// </summary>
    [Fact]
    public void An_environment_with_nothing_live_says_so_and_names_the_way_back_out()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-machine-filter'] select")));
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("laptop");

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-row']"));
            Assert.Equal("0 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());

            Assert.Contains("No live sessions on DEV-LAPTOP right now.", pane.Markup);
            Assert.Contains("Nothing on DEV-LAPTOP is running or stalled. Choose All to see the 1 session recorded there.", pane.Markup);
            Assert.DoesNotContain("No sessions on this PC.", pane.Markup);
        });
    }

    [Fact]
    public void Reopening_the_pane_opens_on_all_environments_again()
    {
        using var context = Context(Sample);

        var first = context.Render<SessionsPane>();

        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll("[data-testid='sessions-machine-filter'] select")));
        first.Find("[data-testid='sessions-machine-filter'] select").Change("tower");
        first.WaitForAssertion(() =>
            Assert.Equal("tower", first.Find("[data-testid='sessions-machine-filter'] select").GetAttribute("value")));

        var second = context.Render<SessionsPane>();

        second.WaitForAssertion(() =>
        {
            AssertAllEnvironments(second);
            Assert.Equal("2 of 4 sessions", second.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// A re-read can lose the environment the list was narrowed to. Left in place,
    /// the select would show "All machines" — no option matches — over a list
    /// narrowed to a machine that is no longer offered, which is the control lying
    /// about what it is doing. The pane widens back out instead.
    /// </summary>
    [Fact]
    public void A_refresh_that_loses_the_chosen_environment_widens_back_out()
    {
        var source = new StubSessionSource(Sample);
        using var context = Context(source);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("laptop");
        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("[data-testid='sessions-row']")));

        // The laptop's only record has aged past the cap.
        source.Sessions = [Sample[0], Sample[1], Sample[3]];
        pane.Find("[data-testid='sessions-refresh']").Click();

        pane.WaitForAssertion(() =>
        {
            AssertAllEnvironments(pane);
            Assert.Equal(3, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Equal("3 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
            Assert.DoesNotContain("DEV-LAPTOP", pane.Find("[data-testid='sessions-machine-filter']").TextContent);
        });
    }

    /// <summary>
    /// A replicated record's machine is an option like any other, keyed on its sync
    /// device id, so a reader can narrow to the laptop's sessions from the tower.
    /// </summary>
    [Fact]
    public void A_machine_that_only_reported_is_an_environment_to_narrow_to()
    {
        using var context = Context([Sample[0], Replicated()]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        pane.Find("[data-testid='sessions-machine-filter'] select").Change("8f3d5c11-0b7a-4e2d-9c61-2a4f7d0e5b83");

        pane.WaitForAssertion(() =>
        {
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));

            Assert.NotNull(pane.Find("[data-testid='sessions-detail']").QuerySelector("[data-testid='sessions-origin']"));
            Assert.Equal("1 of 2 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// One agent's folder being unreadable leaves the other agent's rows perfectly
    /// good. The reader has to be able to tell "no Copilot sessions" from "Copilot
    /// could not be read", which is why this is a notice above the rows rather than
    /// an empty state instead of them.
    /// </summary>
    [Fact]
    public void An_unreadable_source_is_named_above_the_rows_that_did_arrive()
    {
        using var context = Context([Sample[0]], unreadable: ["Copilot"]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var notice = pane.Find("[data-testid='sessions-unreadable']");

            Assert.Contains("Copilot", notice.TextContent);
            Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
        });
    }

    [Fact]
    public void Nothing_read_and_nothing_wrong_is_an_empty_state_rather_than_an_empty_table()
    {
        using var context = Context([]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-unreadable']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-table-table']"));
            Assert.Contains("No sessions on this PC.", pane.Markup);
        });
    }

    /// <summary>
    /// There is no timer on this pane, so refreshing is the only way the list moves.
    /// A refresh that did not re-ask the port would make the button decoration.
    /// </summary>
    [Fact]
    public void Refreshing_asks_the_port_again()
    {
        var source = new StubSessionSource(Sample);
        using var context = Context(source);

        var pane = context.Render<SessionsPane>();

        // The first read has landed, not merely been asked: a Refresh pressed while it
        // is still out is a press on a busy button, and is dropped.
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(1, source.Reads);
            Assert.Null(pane.Find("[data-testid='sessions-refresh']").GetAttribute("aria-busy"));
        });

        pane.Find("[data-testid='sessions-refresh']").Click();

        pane.WaitForAssertion(() => Assert.Equal(2, source.Reads));
    }

    /// <summary>No close of its own (interaction-guidelines.md#shell-header, "A surface
    /// draws no close of its own"): the Sessions option, Escape, or the OS close of a
    /// window of its own is the way out.</summary>
    [Fact]
    public void The_pane_draws_no_close_of_its_own()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        // The reading lands from a background thread, so wait for the rows, not only
        // the frame, before looking at the header.
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-row']")));

        Assert.Empty(pane.FindAll("[aria-label='Close sessions pane']"));
        Assert.DoesNotContain(pane.FindAll(".sessions-panel__header-actions button"), button => button.TextContent.Trim() == "✕");
    }

    /// <summary>
    /// A capped list must never read as the whole history. Both numbers, in the line
    /// directly under the title, where somebody deciding whether their session is
    /// missing will actually see them.
    /// </summary>
    [Fact]
    public void A_capped_list_names_both_numbers()
    {
        using var context = Context(Sample, discovered: 842);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var subtitle = pane.Find("[data-testid='sessions-subtitle']").TextContent;

            Assert.Contains("4", subtitle);
            Assert.Contains("842", subtitle);

            // Capped and filtered are two different subtractions and the subtitle
            // owns only one of them. "The 2 most recent of 842" would be a claim
            // about the reading that the reading never made.
            Assert.DoesNotContain("2 most recent", subtitle);
        });
    }

    [Fact]
    public void An_uncapped_list_does_not_hedge_about_being_complete()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var subtitle = pane.Find("[data-testid='sessions-subtitle']").TextContent;

            Assert.DoesNotContain("most recent of", subtitle);
        });
    }

    // --- Repository identity ---------------------------------------------

    [Fact]
    public void The_repository_cell_wears_the_colour_its_host_placed()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryColour, repository =>
                repository == "JSdotNet/Backlog" ? 4 : null));

        // The session that carries the placed repository is a finished one, so this
        // asks for every row before measuring which of them wears a colour.
        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var marked = pane.FindAll(".sessions-repository")
                .Where(cell => cell.ClassName?.Contains("repo-mark") == true)
                .ToList();

            var cell = Assert.Single(marked);

            Assert.Contains("repo-mark--4", cell.ClassName);

            // On the cell that names the repository, not down the whole row: a row
            // here is a session, and the repository is one of eight things it says.
            Assert.Contains("JSdotNet/Backlog", cell.TextContent);
        });
    }

    [Fact]
    public void A_repository_the_host_cannot_place_wears_no_mark()
    {
        // The ordinary case: work done in a clone this workspace was never told
        // about. Colouring it would be inventing a project.
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryColour, _ => null));

        // All, for the reason the test above asks for it: the same sample, so the
        // three colouring tests are measuring the same rows.
        ShowAll(pane);

        pane.WaitForAssertion(() => Assert.All(
            pane.FindAll(".sessions-repository"),
            cell => Assert.DoesNotContain("repo-mark", cell.ClassName)));
    }

    [Fact]
    public void With_no_host_answering_the_pane_colours_nothing()
    {
        // The pane declines to work it out. Which repositories exist is a workspace
        // question, and answering it here would tie sessions to repository
        // management — the same reason it holds owner/name as an opaque string.
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() => Assert.All(
            pane.FindAll(".sessions-repository"),
            cell => Assert.DoesNotContain("repo-mark", cell.ClassName)));
    }

    /// <summary>
    /// The header is the library SectionHeader, and the subtitle keeps the test
    /// id the capped-list wording is read through - a class hook alone would have
    /// lost it.
    /// </summary>
    [Fact]
    public void The_header_is_the_shared_component_wearing_this_panes_classes()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var header = pane.Find(".sessions-panel__header");

            PaneHeaderAssertions.AssertPaneHeader(header, "sessions-panel", "sessions-title");
            PaneHeaderAssertions.AssertPaneHeaderActions(header, "sessions-panel");

            var subtitle = header.QuerySelector("[data-testid='sessions-subtitle']");
            Assert.NotNull(subtitle);
            Assert.Equal("sessions-panel__subtitle", subtitle.GetAttribute("class"));
            Assert.NotNull(header.QuerySelector(".sessions-panel__header-actions .sessions-panel__count"));
        });
    }

    // --- Records from another environment ---------------------------------------

    /// <summary>
    /// A replicated row has no folder to put on its second line, and it does not
    /// leave the line empty: it says which machine recorded the session and that the
    /// detail stayed there. That sentence is the whole affordance — ADR 0087 keeps a
    /// transcript on the machine that produced it, so this row can be counted and
    /// never opened, and the reader has to be able to see that from the row.
    /// </summary>
    [Fact]
    public void A_replicated_row_says_which_machine_recorded_it()
    {
        using var context = Context([Replicated()]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var detail = pane.Find("[data-testid='sessions-detail']");
            var origin = detail.QuerySelector("[data-testid='sessions-origin']")!;

            // The machine is named in the text, so it survives greyscale and reads
            // out loud. Nothing about this row's meaning is carried by a tint.
            Assert.Equal(
                "Recorded on DEV-LAPTOP. Its folder and transcript stay there.",
                origin.TextContent.Trim());

            // A note in the panel's quiet register, and the reason there is no
            // working folder among the facts below it.
            Assert.Equal("sessions-detail__note", origin.GetAttribute("class"));
            Assert.Null(detail.QuerySelector("[data-testid='sessions-folder']"));
        });
    }

    /// <summary>
    /// Calm, not an alarm. Nothing is wrong with a replicated record and nothing just
    /// happened, so the line is prose in the row rather than anything that announces
    /// itself: no role, and none of the Integrations family's unavailable treatment,
    /// whose four causes — not connected, not installed, offline, turned off — are
    /// all false here.
    /// </summary>
    [Fact]
    public void The_line_is_not_an_alert_and_not_an_unavailable_integration()
    {
        using var context = Context([Replicated()]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var detail = pane.Find("[data-testid='sessions-detail']");

            Assert.Null(detail.QuerySelector("[role='alert']"));
            Assert.Null(detail.QuerySelector(".integration-unavailable"));
            Assert.Null(detail.QuerySelector("[data-testid='sessions-origin']")!.GetAttribute("role"));
        });
    }

    /// <summary>
    /// A record from a device that predates the title names itself with its own
    /// session id. It wears the family this pane already gives every identifier in a
    /// row — the repository, the branch, the folder — rather than the ink of a title
    /// somebody wrote. A record that carried its title shows it as one.
    /// </summary>
    [Fact]
    public void A_replicated_rows_title_reads_as_the_identifier_it_is()
    {
        using var context = Context([Replicated(), Replicated() with { Id = "titled-1", Title = "Rewrite the pairing dialog copy" }, Sample[0]]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var titles = pane.FindAll(".sessions-row__title")
                .ToDictionary(title => title.TextContent.Trim(), title => title.GetAttribute("class"));

            Assert.Equal("sessions-row__title data-table__mono", titles["e7f2b1a0"]);
            Assert.Equal("sessions-row__title", titles["Rewrite the pairing dialog copy"]);
            Assert.Equal("sessions-row__title", titles["keen-bose-667825"]);
        });
    }

    /// <summary>
    /// The regression that matters. A local row's second line is the folder, in the
    /// markup it has always been in — the em dash is not spent on it, no origin line
    /// appears on it, and its title keeps its own class alone.
    /// </summary>
    [Fact]
    public void A_local_row_still_shows_its_folder_and_says_nothing_about_where_it_came_from()
    {
        using var context = Context([Sample[0]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var detail = pane.Find("[data-testid='sessions-detail']");
            var folder = detail.QuerySelector("[data-testid='sessions-folder']");

            Assert.NotNull(folder);
            Assert.Equal(Sample[0].WorkingFolder, folder.TextContent.Trim());
            Assert.Contains("data-table__mono", folder.GetAttribute("class"));

            Assert.Null(detail.QuerySelector("[data-testid='sessions-origin']"));
            Assert.Equal("sessions-row__title", pane.Find(".sessions-row__title").GetAttribute("class"));
        });
    }

    /// <summary>
    /// A session the Claude desktop app names in its sidebar is called that here, in its
    /// row and its detail, rather than by the worktree folder its transcript is titled
    /// after. A session with no sidebar name keeps its own title. The row shows the
    /// name less its prefix, the prefix as a badge, and keeps the whole name in its
    /// tooltip; the detail keeps the whole name.
    /// </summary>
    [Fact]
    public void A_session_the_desktop_app_names_is_called_by_its_sidebar_name()
    {
        using var context = Context([Sample[0] with { DesktopTitle = "DESIGN: Finance app design" }, Sample[1]]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["Finance app design", "JSdotNet/Backlog"],
                pane.FindAll(".sessions-row__title").Select(title => title.TextContent.Trim()));
            Assert.Equal("DESIGN: Finance app design", pane.Find(".sessions-row__title").GetAttribute("title"));
            Assert.Equal("Design", Assert.Single(pane.FindAll("[data-testid='sessions-purpose']")).TextContent.Trim());
            Assert.Equal("DESIGN: Finance app design", pane.Find("[data-testid='sessions-detail-title']").TextContent.Trim());
        });
    }

    /// <summary>
    /// A plan-family row carries its tag as a control beside the row button, never
    /// inside it, and pressing it narrows the list to that plan; Clear filters widens
    /// it back.
    /// </summary>
    [Fact]
    public void A_plan_tag_beside_the_row_narrows_the_list_to_its_plan()
    {
        using var context = Context(
        [
            Sample[0] with { DesktopTitle = "PLAN: +bots — management bots" },
            Sample[1] with { DesktopTitle = "bots:1 - first step" },
            Sample[2] with { DesktopTitle = "something else" }
        ]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() => Assert.Equal(2, pane.FindAll("[data-testid='sessions-plan-tag']").Count));

        Assert.All(
            pane.FindAll("[data-testid='sessions-plan-tag']"),
            chip => Assert.Null(chip.Closest("[data-testid='sessions-row']")));
        Assert.Equal("Draft", pane.Find("[data-testid='sessions-plan-state']").TextContent.Trim());

        pane.Find("[data-testid='sessions-plan-tag'] button").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Equal("bots", pane.Find("[data-testid='sessions-plan-filter'] select").GetAttribute("value"));
        });

        pane.Find("[data-testid='sessions-clear-filters']").Click();

        pane.WaitForAssertion(() => Assert.Equal(3, pane.FindAll("[data-testid='sessions-row']").Count));
    }

    /// <summary>
    /// The plan tag chip is drawn over the end of a row's first line, so the slot kept for
    /// it has to stay on that line: only the slot stands beside the lead, and everything
    /// that can wrap — the badge, the title and the state — is inside it.
    /// </summary>
    [Theory]
    [InlineData("bots:1 - a first step whose title is longer than the row it is drawn in")]
    [InlineData("+bots:execute-plan @demo/orchard")]
    public void A_tagged_rows_title_and_state_wrap_apart_from_the_slot_under_the_plan_chip(string title)
    {
        using var context = Context([Sample[0] with { DesktopTitle = title }]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var head = pane.Find("[data-testid='sessions-row'] .sessions-row__head");

            Assert.Equal(
                ["sessions-row__line sessions-row__lead", "sessions-row__tag-slot"],
                head.Children.Select(child => child.ClassName));

            var lead = head.Children[0];

            Assert.NotNull(lead.QuerySelector("[data-testid='sessions-purpose']"));
            Assert.NotNull(lead.QuerySelector("[data-testid='sessions-title']"));
            Assert.Contains("Running", lead.TextContent);
        });
    }

    /// <summary>
    /// Each purpose option carries how many rows it would keep under the other filters,
    /// and pressing one narrows the list before it is grouped.
    /// </summary>
    [Fact]
    public void A_purpose_narrows_the_list_and_each_option_counts_its_rows()
    {
        using var context = Context(
        [
            Sample[0] with { DesktopTitle = "HOLD: waiting" },
            Sample[1] with { DesktopTitle = "HOLD: also waiting" },
            Sample[2] with { DesktopTitle = "ARTIFACT: a proposal" }
        ]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
            Assert.Equal("2", pane.Find("[data-testid='sessions-purpose-hold'] [data-testid='sessions-purpose-tally']").TextContent.Trim()));

        pane.Find("[data-testid='sessions-purpose-hold']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.StartsWith("2 of ", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// The two absences stay different. A replicated row's missing folder is the
    /// boundary — the agent did record one and it deliberately stayed behind — while
    /// a repository and a branch the agent never recorded are still em dashes on the
    /// same row. One row, both facts, told apart.
    /// </summary>
    [Fact]
    public void A_replicated_row_with_nothing_recorded_still_reads_as_two_different_absences()
    {
        using var context = Context([Replicated(repository: null, branch: null)]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            var detail = pane.Find("[data-testid='sessions-detail']");

            Assert.Equal("—", row.QuerySelector(".sessions-repository")!.TextContent.Trim());
            Assert.Equal("—", detail.QuerySelector("[data-testid='sessions-branch']")!.TextContent.Trim());

            // And the folder's absence is a sentence rather than a third em dash.
            Assert.Contains(
                "Recorded on DEV-LAPTOP",
                detail.QuerySelector("[data-testid='sessions-origin']")!.TextContent,
                StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// Three pairs share a cell: the branch under its repository, the start under the
    /// last activity, and the type as its mark with the word kept for a screen reader.
    /// </summary>
    [Fact]
    public void A_row_says_who_where_on_what_and_the_panel_lists_the_facts()
    {
        using var context = Context([Sample[0]]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");

            // The type as its mark, with the word kept for a screen reader.
            var kind = row.QuerySelector(".sessions-row__kind")!;
            Assert.Equal("sr-only", kind.QuerySelector("span.sr-only")!.ClassName);
            Assert.Equal("Claude", kind.GetAttribute("title"));

            Assert.Equal("DEV-TOWER", row.QuerySelector("[data-testid='sessions-machine']")!.TextContent.Trim());
            Assert.Equal("1 h 57 min", row.QuerySelector("[data-testid='sessions-duration']")!.TextContent.Trim());
            Assert.Equal("model not recorded", row.QuerySelector("[data-testid='sessions-model']")!.TextContent.Trim());
            Assert.Empty(row.QuerySelectorAll("[data-testid='sessions-effort']"));
            Assert.Equal("—", row.QuerySelector("[data-testid='sessions-tokens']")!.TextContent.Trim());

            var detail = pane.Find("[data-testid='sessions-detail']");

            Assert.Equal(
                ["Repository", "Machine", "Model", "Effort", "Started", "Duration", "Output", "Branch", "Working folder"],
                detail.QuerySelectorAll("[data-testid='sessions-facts'] dt").Select(dt => dt.TextContent.Trim()));
            Assert.Equal("not recorded", detail.QuerySelector("[data-testid='sessions-fact-effort']")!.TextContent.Trim());
            Assert.Equal("claude/desktop-session-area", detail.QuerySelector("[data-testid='sessions-branch']")!.TextContent.Trim());
        });
    }

    /// <summary>
    /// Local and replicated rows are one list, and grouping by environment carves it
    /// into a section per machine. The grouping keys on the environment's id, and a
    /// replicated record's id is the sync device id of the machine that sent it — a
    /// different id space from this device's own, which is exactly why the two can
    /// never collide into one section.
    /// </summary>
    [Fact]
    public void Local_and_replicated_rows_group_into_a_section_per_machine()
    {
        using var context = Context([Sample[0], Replicated()]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        GroupBy(pane, "machine");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["DEV-LAPTOP", "DEV-TOWER"],
                pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim()));

            Assert.Equal(
                ["1", "1"],
                pane.FindAll("[data-testid='sessions-group-size']").Select(count => count.TextContent.Trim()));

            // The origin line is still in the panel for the replicated row, the first
            // drawn: the heading names the machine for the group, and the row still
            // has to account for itself when the grouping changes again.
            Assert.Single(pane.FindAll("[data-testid='sessions-origin']"));
        });
    }

    /// <summary>
    /// Two machines called the same thing are two sections, and the pane renders
    /// both. The case QA found: forgetting a device and pairing again registers the
    /// same PC as a second device, so its replicated rows arrive under this box's
    /// own name with another id. The grouping already kept them apart on the id;
    /// what took the pane down was the table keying its sections on the heading,
    /// and two siblings under one key is a render Blazor refuses. bUnit swallows
    /// that refusal, so the assertion is on what rendered.
    /// </summary>
    [Fact]
    public void Two_environments_sharing_a_name_render_as_two_sections()
    {
        using var context = Context([Sample[0], Replicated(environment: "DEV-TOWER")]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);
        GroupBy(pane, "machine");

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["DEV-TOWER", "DEV-TOWER"],
                pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim()));

            Assert.Equal(2, pane.FindAll("[data-testid='sessions-group']").Count);
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
        });
    }

    /// <summary>
    /// On a row with a run, the Pull request column carries every pull request — the
    /// run's own and the ones only the session linked — each drawn once, and the run's
    /// folded line carries the same ones.
    /// </summary>
    [Fact]
    public void On_a_row_with_a_run_the_pull_request_column_has_each_one_once()
    {
        var session = Sample[0] with
        {
            PullRequests =
            [
                new AgentPullRequest("JSdotNet/Backlog", 587, "https://github.com/JSdotNet/Backlog/pull/587", Noon.AddHours(-1)),
                new AgentPullRequest("JSdotNet/Backlog", 590, "https://github.com/JSdotNet/Backlog/pull/590", Noon.AddMinutes(-30))
            ]
        };
        var run = SessionRowsTests.Run("run-1", "keen-bose-667825-0000abcd", Noon.AddHours(-2), Noon.AddMinutes(-10)) with
        {
            SessionIds = [session.Id],
            References = [new DeliveryRunReference(DeliveryRunReferenceKind.PullRequest, "PR #587", null, "https://github.com/JSdotNet/Backlog/pull/587", "JSdotNet/Backlog")]
        };

        using var context = Context([session]);
        context.Services.AddSingleton<IDeliveryRunSource>(new StubRunSource([run], []));

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            string[] expected = ["https://github.com/JSdotNet/Backlog/pull/587", "https://github.com/JSdotNet/Backlog/pull/590"];

            var column = pane.FindAll("[data-testid='sessions-detail'] [data-testid='sessions-pull-request-card'] [data-testid='sessions-pull-request']");

            Assert.Equal(expected, column.Select(link => link.GetAttribute("href")));
            Assert.Contains("PR #590", column[1].TextContent);

            Assert.Equal(expected, pane.FindAll("[data-testid='sessions-run-pull-request']").Select(link => link.GetAttribute("href")));
        });
    }

    /// <summary>
    /// A row with no run has its session's pull requests in the same column, drawn as
    /// the Integrations reference.
    /// </summary>
    [Fact]
    public void On_a_row_with_no_run_the_sessions_pull_requests_are_in_the_column()
    {
        var session = Sample[0] with
        {
            PullRequests = [new AgentPullRequest("JSdotNet/Backlog", 623, "https://github.com/JSdotNet/Backlog/pull/623", Noon.AddHours(-1))]
        };

        using var context = Context([session]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var link = Assert.Single(pane.FindAll("[data-testid='sessions-pull-request']"));

            Assert.Contains("PR #623", link.TextContent);
            Assert.Equal("https://github.com/JSdotNet/Backlog/pull/623", link.GetAttribute("href"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-run-pull-request']"));
        });
    }

    [Fact]
    public void A_session_that_linked_nothing_or_could_not_say_draws_no_pull_request_line()
    {
        using var context = Context([Sample[0] with { PullRequests = [] }, Sample[3]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Empty(pane.FindAll("[data-testid='sessions-pull-requests']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-task']"));
        });
    }

    /// <summary>
    /// Output and input on the row, every model with its cache figures in the title,
    /// and an em dash — never a zero — for a session that did not record its usage.
    /// </summary>
    [Fact]
    public void Tokens_are_output_and_input_with_each_model_in_the_title_and_a_dash_where_unrecorded()
    {
        var session = Sample[0] with
        {
            ModelUsage =
            [
                new AgentModelUsage("claude-opus-5-5", InputTokens: 20, OutputTokens: 900, CacheCreationInputTokens: 50, CacheReadInputTokens: 7_000),
                new AgentModelUsage("claude-haiku-4-5", InputTokens: 10, OutputTokens: 100, CacheCreationInputTokens: 0, CacheReadInputTokens: 0)
            ]
        };

        using var context = Context([session, Sample[3]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var cells = pane.FindAll("[data-testid='sessions-tokens']");
            Assert.Equal(2, cells.Count);

            // Output on the row, output and input in the panel's facts.
            Assert.Equal("1,000 out", cells[0].TextContent.Trim());
            Assert.Equal("1,000 out · 30 in", pane.Find("[data-testid='sessions-fact-output']").TextContent.Trim());

            var title = cells[0].GetAttribute("title")!;
            Assert.Contains("claude-opus-5-5: 900 out · 20 in · 7,000 cache read · 50 cache write", title);
            Assert.Contains("claude-haiku-4-5: 100 out · 10 in", title);
            Assert.Contains("agents it spawned are not included", title);

            Assert.Equal("—", cells[1].TextContent.Trim());
            Assert.Null(cells[1].GetAttribute("title"));
        });
    }

    /// <summary>
    /// Where the agent was run from, as a quiet badge beside the type — shortened, with
    /// the full spelling in the title — and nothing at all where it was not recorded.
    /// </summary>
    [Fact]
    public void The_entrypoint_is_a_quiet_badge_beside_the_type()
    {
        using var context = Context([Sample[0] with { Entrypoint = "claude-desktop" }, Sample[3]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var badge = Assert.Single(pane.FindAll("[data-testid='sessions-entrypoint']"));

            Assert.Equal("desktop", badge.TextContent.Trim());
            Assert.Equal("Run from claude-desktop", badge.GetAttribute("title"));
            Assert.Contains("badge--kind", badge.GetAttribute("class"));
        });
    }

    [Theory]
    [InlineData("claude-desktop", "desktop")]
    [InlineData("claude-vscode", "vscode")]
    [InlineData("cli", "cli")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void An_entrypoint_drops_the_prefix_the_type_column_already_says(string? entrypoint, string? expected) =>
        Assert.Equal(expected, SessionsPane.EntrypointLabel(entrypoint));

    /// <summary>
    /// A row answered from this machine's own record, because the agent's files no
    /// longer hold the session, says so in the origin line's register — and keeps its
    /// folder, which unlike a replicated row's is this disk's.
    /// </summary>
    [Fact]
    public void A_recorded_row_says_it_comes_from_the_saved_record_and_keeps_its_folder()
    {
        using var context = Context([Sample[0] with { Origin = AgentSessionOrigin.Recorded }, Sample[3]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var detail = pane.Find("[data-testid='sessions-detail']");
            var line = Assert.Single(pane.FindAll("[data-testid='sessions-recorded']"));

            Assert.Equal(
                "From this PC's session record — the transcript is gone, so this is what the last reading kept.",
                line.TextContent.Trim());
            Assert.Equal("sessions-detail__note", line.GetAttribute("class"));

            Assert.Equal(@"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825", detail.QuerySelector("[data-testid='sessions-folder']")!.TextContent.Trim());
        });

        // The other row is a local one, and says nothing of the kind.
        SessionsPaneTests.Pick(pane, $"Copilot/{Sample[3].Id}");
        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-recorded']"));
        });
    }

    /// <summary>Chooses a grouping in the Group by select, by its value.</summary>
    internal static void GroupBy(IRenderedComponent<SessionsPane> pane, string grouping)
    {
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-grouping-filter'] select")));
        pane.Find("[data-testid='sessions-grouping-filter'] select").Change(grouping);
    }

    /// <summary>Shows one row in the detail panel by pressing it, by its row key.</summary>
    internal static AngleSharp.Dom.IElement Pick(IRenderedComponent<SessionsPane> pane, string key)
    {
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll($"[data-testid='sessions-row'][data-row-key='{key}']")));
        pane.Find($"[data-testid='sessions-row'][data-row-key='{key}']").Click();

        pane.WaitForAssertion(() => Assert.Equal(key, pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key")));

        return pane.Find("[data-testid='sessions-detail']");
    }

    /// <summary>
    /// Switches to the whole list, and waits for the strip to say so. Several tests
    /// below are about the grouping rather than the view, and they have to get the
    /// view out of the way before they can measure the grouping at all.
    /// </summary>
    private static void ShowAll(IRenderedComponent<SessionsPane> pane)
    {
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-view-all']")));
        pane.Find("[data-testid='sessions-view-all']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("true", pane.Find("[data-testid='sessions-view-all']").GetAttribute("aria-pressed")));
    }

    /// <summary>
    /// The machine select is on "All machines". Blazor leaves the
    /// <c>value</c> attribute off a select whose current value is null, so "not
    /// narrowed" is an absent attribute as much as an empty one, and a test that
    /// asked for the empty string alone would be asserting a rendering detail.
    /// </summary>
    private static void AssertAllEnvironments(IRenderedComponent<SessionsPane> pane) =>
        Assert.True(string.IsNullOrEmpty(
            pane.Find("[data-testid='sessions-machine-filter'] select").GetAttribute("value")));

    /// <summary>
    /// The header's repository scope narrows the list to the sessions whose recorded
    /// repository resolves to a scoped alias — a Copilot <c>owner/name</c> and a
    /// replicated alias both count — and a session that recorded none and was
    /// placed nowhere is out, which is a local Claude session outside every
    /// registered clone. The badge and the subtitle both say so.
    /// </summary>
    [Fact]
    public void The_repository_scope_keeps_the_sessions_that_recorded_a_scoped_repository()
    {
        using var context = Context([.. Sample, Replicated()]);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "backlog" })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.Find("[data-testid='sessions-view-all']").Click();

        pane.WaitForAssertion(() =>
        {
            // The local Copilot row for JSdotNet/Backlog and the replicated row that
            // arrived as "backlog". The running Claude row recorded no repository and
            // was not placed in a clone; the two other Copilot rows are elsewhere.
            Assert.Equal("2 of 5 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());

            var rows = pane.FindAll("[data-testid='sessions-row']");
            Assert.Equal(2, rows.Count);
            Assert.DoesNotContain(rows, row => row.TextContent.Contains("keen-bose-667825", StringComparison.Ordinal));

            var subtitle = pane.Find("[data-testid='sessions-subtitle']").TextContent;
            Assert.Contains("Narrowed to backlog", subtitle, StringComparison.Ordinal);
            Assert.Contains("one with neither is left out", subtitle, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The other way in. A Claude session recorded no repository but its working
    /// folder lies inside the clone registered as Backlog, so the source placed it
    /// there — and the scope admits it on that basis, running and all. The cell
    /// shows the placed repository, marked as placed rather than recorded, and the
    /// title says so in words.
    /// </summary>
    [Fact]
    public void The_repository_scope_also_keeps_a_session_placed_in_a_scoped_clone()
    {
        var placed = Sample[0] with { ResolvedRepository = "JSdotNet/Backlog" };

        using var context = Context([placed, .. Sample.Skip(1)]);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "backlog" })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.WaitForAssertion(() =>
        {
            // Live: the running Claude row is now in scope.
            Assert.Equal("1 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());

            var row = Assert.Single(pane.FindAll("[data-testid='sessions-row']"));
            Assert.Contains("keen-bose-667825", row.TextContent, StringComparison.Ordinal);

            // Named as the workspace calls it; the full owner/name is in the title.
            var cell = row.QuerySelector(".sessions-repository")!;
            Assert.Equal("backlog", cell.TextContent.Trim());
            Assert.Contains("sessions-repository--resolved", cell.ClassName, StringComparison.Ordinal);
            Assert.Contains("The agent recorded no repository", cell.GetAttribute("title"), StringComparison.Ordinal);
        });

        pane.Find("[data-testid='sessions-view-all']").Click();

        // And All: the placed Claude row beside the recorded Copilot row.
        pane.WaitForAssertion(() =>
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));
    }

    /// <summary>
    /// What the agent recorded outranks what the product placed, on the cell and
    /// on the scope alike: a session recorded in Almanac and placed in Backlog is
    /// shown as Almanac, unmarked — and it is in either scope, because both are
    /// true of it and neither overwrites the other.
    /// </summary>
    [Fact]
    public void A_recorded_repository_is_shown_over_a_placed_one_and_either_scopes()
    {
        var both = Sample[3] with { ResolvedRepository = "JSdotNet/Backlog" };

        using var context = Context([both]);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "backlog" })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.WaitForAssertion(() =>
        {
            var cell = pane.Find(".sessions-repository");
            Assert.Equal("almanac", cell.TextContent.Trim());
            Assert.DoesNotContain("sessions-repository--resolved", cell.ClassName, StringComparison.Ordinal);
            Assert.Equal("JSdotNet/Almanac", cell.GetAttribute("title"));
        });

        pane.Render(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "almanac" }));

        pane.WaitForAssertion(() =>
            Assert.Equal("1 session", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));
    }

    /// <summary>
    /// The Brain in the scope keeps the sessions worked against no configured
    /// repository — the Claude session that recorded none and was placed in no clone —
    /// and none of a configured repository's (local ADR 0092 §9).
    /// </summary>
    [Fact]
    public void The_brain_keeps_the_sessions_of_no_configured_repository()
    {
        using var context = Context([.. Sample, Replicated()]);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { BrainScope.Value })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.Find("[data-testid='sessions-view-all']").Click();

        pane.WaitForAssertion(() =>
        {
            var rows = pane.FindAll("[data-testid='sessions-row']");
            Assert.Contains(rows, row => row.TextContent.Contains("keen-bose-667825", StringComparison.Ordinal));
            Assert.DoesNotContain(pane.FindAll(".sessions-repository"), cell => cell.TextContent.Trim() is "backlog" or "almanac");

            var subtitle = pane.Find("[data-testid='sessions-subtitle']").TextContent;
            Assert.Contains("Narrowed to Brain", subtitle, StringComparison.Ordinal);
            Assert.Contains("one with neither is the Brain's", subtitle, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_scope_holds_several_repositories_and_the_scope_is_applied_before_the_view()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "backlog", "almanac" })
            .Add(p => p.RepositoryAlias, AliasFor));

        // Live: only the stalled Almanac session is both in scope and live.
        pane.WaitForAssertion(() =>
            Assert.Equal("1 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));

        pane.Find("[data-testid='sessions-view-all']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));
    }

    /// <summary>
    /// A scope nothing matches is an empty list that says why — and it says the
    /// scope, not the view, because switching to All would not bring anything back.
    /// </summary>
    [Fact]
    public void A_scope_nothing_recorded_explains_itself_rather_than_blaming_the_view()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "docs" })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("0 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
            Assert.Contains("No sessions in docs.", pane.Markup, StringComparison.Ordinal);
            Assert.Contains("Claude records none, so its sessions need the clone", pane.Markup, StringComparison.Ordinal);
            Assert.Contains("Clear the repository scope in the header", pane.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A scope with sessions in it and none of them live: the way back names the
    /// count in scope, because that is what the other view brings back — not the
    /// catalog's two hundred.
    /// </summary>
    [Fact]
    public void A_scoped_list_with_nothing_live_offers_the_scoped_count_as_the_way_back()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, new[] { "backlog" })
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("0 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
            Assert.Contains("Nothing in backlog is running or stalled. Choose All to see the 1 session recorded there.", pane.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void An_empty_scope_is_no_scope()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, Array.Empty<string>())
            .Add(p => p.RepositoryAlias, AliasFor));

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("2 of 4 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
            Assert.DoesNotContain("Narrowed to", pane.Find("[data-testid='sessions-subtitle']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>What the shell answers for the sample: the configured aliases for
    /// two of its repositories, by <c>owner/name</c> or by alias, and nothing for
    /// the rest.</summary>
    private static string? AliasFor(string? repository) => repository?.ToLowerInvariant() switch
    {
        "jsdotnet/backlog" or "backlog" => "backlog",
        "jsdotnet/almanac" or "almanac" => "almanac",
        _ => null
    };

    /// <summary>
    /// With a record keeper composed, the pane offers Update records beside Refresh.
    /// Pressing it asks for everything, says what it amended and whether sync will
    /// carry it, and the pane reads the list again. Without a keeper there is no button.
    /// </summary>
    [Fact]
    public void Update_records_amends_everything_and_says_what_it_did()
    {
        using var context = Context([Sample[0]]);
        var keeper = new StubKeeper(new SessionRecordUpdate(2, 5, Published: true));
        context.Services.AddSingleton<ISessionRecordKeeper>(keeper);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.Equal([false], keeper.Asked));

        pane.Find("[data-testid='sessions-update-records']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([false, true], keeper.Asked);
            Assert.Contains(
                "Updated 5 session records and started 2. Sync will send every record again on its next cycle.",
                pane.Find("[data-testid='sessions-records-updated']").TextContent);
        });
    }

    [Fact]
    public void Without_a_keeper_there_is_no_update_button()
    {
        using var context = Context([Sample[0]]);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='sessions-update-records']")));
    }

    private sealed class StubKeeper(SessionRecordUpdate answer) : ISessionRecordKeeper
    {
        public List<bool> Asked { get; } = [];

        public Task<SessionRecordUpdate> UpdateAsync(bool everything, CancellationToken cancellationToken = default)
        {
            lock (Asked) Asked.Add(everything);

            return Task.FromResult(answer);
        }
    }

    /// <summary>
    /// A task opens the list on the session that worked on it. That session
    /// finished hours ago, so Live would hide it: the pane widens its own view
    /// rather than answer the request with nothing, marks the row, and hands it
    /// focus so the reader's keyboard is where their eyes are.
    /// </summary>
    [Fact]
    public void A_session_a_task_asks_for_is_shown_marked_and_focused_even_when_live_hides_it()
    {
        using var context = Context(Sample);
        var focus = context.JSInterop.SetupVoid("backlogFocus", _ => true);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.FocusSessionId, "0012E2C7"));

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row'][data-focused='true']");

            Assert.Contains("JSdotNet/Backlog", row.TextContent);
            Assert.Contains("sessions-row--focused", row.ClassName);
            Assert.Equal("true", row.GetAttribute("aria-current"));
            Assert.Single(pane.FindAll(".sessions-row--focused"));

            // And it is the row the panel shows.
            Assert.Equal("true", row.GetAttribute("aria-pressed"));
            Assert.Equal("Copilot/0012e2c7", pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key"));

            var call = Assert.Single(focus.Invocations);
            Assert.Equal(row.Id, call.Arguments[0]);
        });
    }

    /// <summary>A task whose link names the session by the Claude desktop app's alias,
    /// stored before the transcript id was the key, still opens the list on that
    /// session.</summary>
    [Fact]
    public void A_session_asked_for_by_its_desktop_alias_is_shown_and_marked()
    {
        using var context = Context([Sample[0] with { DesktopSessionId = "local_desktop-1" }, Sample[1]]);
        context.JSInterop.SetupVoid("backlogFocus", _ => true);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.FocusSessionId, "local_desktop-1"));

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row'][data-focused='true']");

            Assert.Equal("true", row.GetAttribute("aria-current"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-focus-missing']"));
            Assert.Single(pane.FindAll(".sessions-row--focused"));
        });
    }

    /// <summary>A session this PC has no record of is said out loud, and no row
    /// pretends to be it.</summary>
    [Fact]
    public void A_session_this_pc_never_saw_is_named_rather_than_silently_missing()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.FocusSessionId, "not-here"));

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("no record of session not-here", pane.Find("[data-testid='sessions-focus-missing']").TextContent);
            Assert.Empty(pane.FindAll(".sessions-row--focused"));
        });
    }

    /// <summary>Opened without a session, the pane is exactly what it was: Live,
    /// nothing marked, no focus moved.</summary>
    [Fact]
    public void Without_a_session_to_open_nothing_is_marked()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
            Assert.Empty(pane.FindAll(".sessions-row--focused"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-focus-missing']"));
        });
    }

    /// <summary>
    /// The Show strip reads Live, Open, All, and Open carries its own tally the way Live
    /// does. The pane still opens on Live.
    /// </summary>
    [Fact]
    public void The_show_strip_offers_open_between_live_and_all_with_its_own_tally()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var views = pane.FindAll("[data-testid='sessions-view-filter'] [data-testid^='sessions-view-']")
                .Select(button => button.GetAttribute("data-testid"));

            Assert.Equal(["sessions-view-live", "sessions-view-open", "sessions-view-all"], views);
            Assert.Equal("true", pane.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed"));
            Assert.Equal("Running now", pane.Find("#sessions-title").TextContent.Trim());

            // Three unarchived rows, whatever their state; the archived row and the
            // rows with no desktop record are not among them.
            Assert.Equal("3", pane.Find("[data-testid='sessions-open-tally']").TextContent.Trim());
            Assert.Equal("1", pane.Find("[data-testid='sessions-live-tally']").TextContent.Trim());
        });
    }

    /// <summary>
    /// Open keeps the rows the desktop app has not archived and nothing else, under its
    /// own heading, and the count badge counts the folded Scheduled rows too.
    /// </summary>
    [Fact]
    public void Open_shows_the_unarchived_sessions_whatever_their_state()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Open in Claude", pane.Find("#sessions-title").TextContent.Trim());
            Assert.Equal(
                ["Claude/open-running", "Claude/open-idle", "Claude/open-scheduled"],
                pane.FindAll("[data-testid='sessions-row']").Select(row => row.GetAttribute("data-row-key")));
            Assert.Equal("3 of 5 sessions", pane.Find("[data-testid='sessions-count']").TextContent.Trim());
        });
    }

    /// <summary>
    /// In Open, a Finished open row wears the quiet Idle badge in place of the Finished
    /// chip, and Finished stays in its title and its screen-reader text; a Running open
    /// row keeps its chip. In All the same Finished row keeps the Finished chip.
    /// </summary>
    [Fact]
    public void An_open_finished_row_reads_idle_in_open_and_finished_everywhere_else()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() =>
        {
            var idle = RowOf(pane, "open-idle");
            var badge = idle.QuerySelector("[data-testid='sessions-idle']");

            Assert.NotNull(badge);
            Assert.Contains("badge--tone-quiet", badge!.ClassName);
            Assert.StartsWith("Idle", badge.TextContent.Trim());
            Assert.Contains("reads Finished", badge.GetAttribute("title"));
            Assert.Contains("reads Finished", badge.QuerySelector(".sr-only")!.TextContent);
            Assert.Empty(idle.QuerySelectorAll(".badge--integration-finished"));

            var running = RowOf(pane, "open-running");

            Assert.Null(running.QuerySelector("[data-testid='sessions-idle']"));
            Assert.NotEmpty(running.QuerySelectorAll(".badge--integration-running"));
        });

        ShowAll(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='sessions-idle']"));
            Assert.NotEmpty(RowOf(pane, "open-idle").QuerySelectorAll(".badge--integration-finished"));
        });
    }

    /// <summary>
    /// The desktop app's scheduled runs close the Open list in one Scheduled section,
    /// folded on open: its heading counts them, its rows are behind the fold, and the
    /// fold opens on a press. Live and All have no such section.
    /// </summary>
    [Fact]
    public void Scheduled_runs_sit_in_one_folded_section_at_the_end_of_open()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() =>
        {
            var names = pane.FindAll("[data-testid='sessions-group-name']").Select(name => name.TextContent.Trim()).ToList();

            Assert.Equal("Scheduled", names[^1]);
            Assert.Equal("1", pane.FindAll("[data-testid='sessions-group-size']")[^1].TextContent.Trim());

            var fold = pane.Find("[data-testid='sessions-scheduled-fold']");

            Assert.Equal("false", fold.GetAttribute("aria-expanded"));
            Assert.True(pane.Find("[data-group-key='scheduled'] .fold__region").HasAttribute("hidden"));
        });

        pane.Find("[data-testid='sessions-scheduled-fold']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("true", pane.Find("[data-testid='sessions-scheduled-fold']").GetAttribute("aria-expanded"));
            Assert.False(pane.Find("[data-group-key='scheduled'] .fold__region").HasAttribute("hidden"));
        });

        ShowAll(pane);

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='sessions-scheduled-fold']")));
    }

    /// <summary>
    /// The panel never shows a row the fold has hidden: a scheduled row picked while
    /// the fold was open gives the panel back to the first unfolded row once it closes.
    /// </summary>
    [Fact]
    public void The_panel_never_shows_a_folded_row()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-scheduled-fold']")));
        pane.Find("[data-testid='sessions-scheduled-fold']").Click();

        var scheduled = RowOf(pane, "open-scheduled").GetAttribute("data-row-key")!;
        Pick(pane, scheduled);

        pane.Find("[data-testid='sessions-scheduled-fold']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal(RowOf(pane, "open-running").GetAttribute("data-row-key"), pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key")));
    }

    /// <summary>With every open row scheduled and the fold closed, there is no row to
    /// show, so there is no panel rather than a panel about a hidden row.</summary>
    [Fact]
    public void With_only_scheduled_rows_folded_away_there_is_no_panel()
    {
        using var context = Context([OpenSample[2], OpenSample[3]]);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() =>
        {
            Assert.NotEmpty(pane.FindAll("[data-testid='sessions-scheduled-fold']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-detail']"));
        });
    }

    /// <summary>Open's empty state says what Open reads and names All as the way
    /// out, with the number All would show.</summary>
    [Fact]
    public void An_empty_open_view_names_all_as_the_way_out()
    {
        using var context = Context(Sample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() =>
        {
            var empty = pane.Find("[data-testid='sessions-empty']");

            Assert.Contains("No sessions open in the Claude desktop app", empty.TextContent);
            Assert.Contains("Choose All to see the 4 sessions", empty.TextContent);
            Assert.Equal("0", pane.Find("[data-testid='sessions-open-tally']").TextContent.Trim());
        });
    }

    /// <summary>
    /// A capped reading that lists open sessions past its cap names them apart: they
    /// are not among the most recent, and counting them there would make the number a
    /// lie. Without any, the subtitle names none.
    /// </summary>
    [Fact]
    public void A_capped_subtitle_names_the_older_open_sessions_apart()
    {
        var older = Sample[0] with { Id = "open-old", State = AgentSessionState.Finished, LastActivityAt = Noon.AddDays(-30), Archived = false };
        IReadOnlyList<AgentSession> sessions = [.. Sample, older];

        using var context = Context(new CatalogSource(new AgentSessionCatalog(sessions, [], 1388) { OpenBeyondCap = 1 }));

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.Equal(
            "The 4 most recent of 1388 sessions this PC has a record of, plus 1 older one still open in Claude, most recently active first.",
            pane.Find("[data-testid='sessions-subtitle']").TextContent.Trim()));
    }

    [Fact]
    public void A_capped_subtitle_with_no_older_open_session_reads_as_before()
    {
        using var context = Context(new CatalogSource(new AgentSessionCatalog(Sample, [], 842)));

        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() => Assert.Equal(
            "The 4 most recent of 842 sessions this PC has a record of, most recently active first.",
            pane.Find("[data-testid='sessions-subtitle']").TextContent.Trim()));
    }

    /// <summary>A source that answers one catalog as it is, for the facts the other
    /// stubs do not carry.</summary>
    // Differs from StubSessionSource: answers a whole catalog as given, open-beyond-cap count included.
    private sealed class CatalogSource(AgentSessionCatalog catalog) : IAgentSessionSource
    {
        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(catalog);

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(catalog);
    }

    private static void ShowOpen(IRenderedComponent<SessionsPane> pane)
    {
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='sessions-view-open']")));
        pane.Find("[data-testid='sessions-view-open']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("true", pane.Find("[data-testid='sessions-view-open']").GetAttribute("aria-pressed")));
    }

    /// <summary>The row of one Claude session, by its id.</summary>
    // --- Rule proofs (local ADR 0079) -------------------------------------------
    // The pane's two Session View rules, proved where the pane is rendered. Each waits for
    // what the rule does not decide, then asserts once on what it does, so a knockout
    // fails on an assertion rather than on a wait that timed out.

    /// <summary>The grouping is handed only what the purpose narrowing kept.</summary>
    [JSdotNet.Domain.Testing.ProofFact("sessions.session-view.rows-are-narrowed-before-they-are-grouped")]
    public void Proof_a_purpose_narrowing_leaves_the_grouped_list_two_rows()
    {
        using var context = Context(
        [
            Sample[0] with { DesktopTitle = "HOLD: waiting" },
            Sample[1] with { DesktopTitle = "HOLD: also waiting" },
            Sample[2] with { DesktopTitle = "ARTIFACT: a proposal" }
        ]);

        var pane = context.Render<SessionsPane>();

        ShowAll(pane);

        pane.WaitForAssertion(() => Assert.Equal(3, pane.FindAll("[data-testid='sessions-row']").Count));

        pane.Find("[data-testid='sessions-purpose-hold']").Click();

        pane.WaitForAssertion(() => Assert.StartsWith("2 of ", pane.Find("[data-testid='sessions-count']").TextContent.Trim()));
        Assert.Equal(2, pane.FindAll("[data-testid='sessions-row']").Count);
    }

    /// <summary>A running open row in Open wears its state chip, never the Idle badge.</summary>
    [JSdotNet.Domain.Testing.ProofFact("sessions.session-view.an-idle-row-still-reads-finished")]
    public void Proof_a_running_open_row_wears_no_idle_badge()
    {
        using var context = Context(OpenSample);

        var pane = context.Render<SessionsPane>();

        ShowOpen(pane);

        pane.WaitForAssertion(() => Assert.NotNull(RowOf(pane, "open-running")));
        Assert.Null(RowOf(pane, "open-running").QuerySelector("[data-testid='sessions-idle']"));
    }

    private static AngleSharp.Dom.IElement RowOf(IRenderedComponent<SessionsPane> pane, string id) =>
        pane.Find($"[data-testid='sessions-row'][data-row-key='Claude/{id}']");

    /// <summary>
    /// Sessions as the desktop app's store leaves them: one open and running, one open
    /// with no process (Finished), one open scheduled routine run, one archived — and a
    /// Copilot session, which has no desktop record at all. A property, because it is
    /// built from <see cref="Sample"/>, which is declared below it.
    /// </summary>
    private static IReadOnlyList<AgentSession> OpenSample =>
    [
        Sample[0] with { Id = "open-running", Archived = false },
        Sample[0] with { Id = "open-idle", Title = "tidy the inbox import", State = AgentSessionState.Finished, LastActivityAt = Noon.AddHours(-1), Archived = false },
        Sample[0] with { Id = "open-scheduled", Title = "Morning brief", State = AgentSessionState.Finished, LastActivityAt = Noon.AddMinutes(-30), Archived = false, ScheduledTask = "morning-brief" },
        Sample[0] with { Id = "archived", Title = "an archived session", State = AgentSessionState.Finished, LastActivityAt = Noon.AddMinutes(-10), Archived = true },
        Sample[1]
    ];

    private static BunitContext Context(
        IReadOnlyList<AgentSession> sessions,
        IReadOnlyList<string>? unreadable = null,
        int? discovered = null) =>
        Context(new StubSessionSource(sessions) { Unreadable = unreadable ?? [], Discovered = discovered });

    private static BunitContext Context(IAgentSessionSource source)
    {
        var context = new BunitContext();
        context.Services.AddSingleton(source);

        // No runs, unless a test says otherwise: the pane injects the run port too,
        // and every test here is about the sessions. The run tests register their own.
        context.Services.AddSingleton<IDeliveryRunSource>(new StubRunSource([], []));

        return context;
    }

    internal sealed class StubRunSource(IReadOnlyList<DeliveryRun> runs, IReadOnlyList<string> unreadable) : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DeliveryRunCatalog(runs, unreadable));
    }

    private static readonly IReadOnlyList<AgentSession> Sample =
    [
        new(
            Id: "5905cf2d",
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: "keen-bose-667825",
            WorkingFolder: @"D:\Repos\Backlog\.claude\worktrees\keen-bose-667825",
            Repository: null,
            Branch: "claude/desktop-session-area",
            StartedAt: Noon.AddHours(-2),
            LastActivityAt: Noon.AddMinutes(-3),
            State: AgentSessionState.Running,

            // One row of the four carries a turn count and the rest do not, because
            // that is the mix a real machine produces: Claude's transcripts can be
            // counted and Copilot's sessions record nothing to count. Nothing on this
            // pane shows either field yet, so no test here asserts on them — the
            // sample carries both shapes so that the day one does, it does not have to
            // invent a fixture that never existed.
            TurnCount: 12,
            Origin: AgentSessionOrigin.Local),
        new(
            Id: "0012e2c7",
            Kind: AgentSessionKind.Copilot,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: "JSdotNet/Backlog",
            WorkingFolder: @"C:\Users\dev\.copilot\repos\Backlog",
            Repository: "JSdotNet/Backlog",
            Branch: "main",
            StartedAt: Noon.AddDays(-1),
            LastActivityAt: Noon.AddHours(-4),
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local),
        new(
            Id: "9f21ab04",
            Kind: AgentSessionKind.Copilot,
            EnvironmentId: "laptop",
            Environment: "DEV-LAPTOP",
            Title: "JSdotNet/Project-Guidelines-MCP",
            WorkingFolder: @"C:\Users\dev\.copilot\repos\project-guidelines-mcp",
            Repository: "JSdotNet/Project-Guidelines-MCP",
            Branch: "main",
            StartedAt: Noon.AddDays(-3),
            LastActivityAt: Noon.AddDays(-3).AddMinutes(20),
            State: AgentSessionState.Finished,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local),
        // Quiet for three quarters of an hour, still registered. Here so the sample
        // holds one of each thing the view has to decide about — 1 Running, 1
        // Stalled, 2 Finished — and on DEV-TOWER so it moves a group's count
        // without moving any group's name.
        new(
            Id: "7c4d1e88",
            Kind: AgentSessionKind.Copilot,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: "JSdotNet/Almanac",
            WorkingFolder: @"C:\Users\dev\.copilot\repos\almanac",
            Repository: "JSdotNet/Almanac",
            Branch: "main",
            StartedAt: Noon.AddHours(-3),
            LastActivityAt: Noon.AddMinutes(-45),
            State: AgentSessionState.Stalled,
            TurnCount: null,
            Origin: AgentSessionOrigin.Local)
    ];

    /// <summary>
    /// One record as it arrives from another environment, in the shape the sync
    /// slice actually produces it: no working folder — a path from another machine
    /// describes a disk this one cannot see — a title that is the session id,
    /// because titles do not sync, a repository alias rather than an
    /// <c>owner/name</c>, and an environment id from the sync device id space rather
    /// than this device's kernel identity.
    /// </summary>
    private static AgentSession Replicated(
        string id = "e7f2b1a0",
        string environment = "DEV-LAPTOP",
        string? repository = "backlog",
        string? branch = "main",
        AgentSessionState state = AgentSessionState.Finished) =>
        new(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "8f3d5c11-0b7a-4e2d-9c61-2a4f7d0e5b83",
            Environment: environment,
            Title: id,
            WorkingFolder: string.Empty,
            Repository: repository,
            Branch: branch,
            StartedAt: Noon.AddDays(-2),
            LastActivityAt: Noon.AddDays(-2).AddHours(1),
            State: state,
            TurnCount: 9,
            Origin: AgentSessionOrigin.Replicated);
}
