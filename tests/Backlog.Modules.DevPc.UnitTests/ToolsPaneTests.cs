using Backlog.Modules.DevPc.UI;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The tools surface, against a fake port. Three states with three different
/// things to do in them, the rule that an edit only re-reads the catalog when
/// the port said it worked, and what a row offers for the tool it is showing.
///
/// <para>The pane is rendered directly rather than through Home: what it draws is
/// decided entirely by the <see cref="DevToolCatalog"/> it is handed, and going
/// through the shell would mean standing up a workspace to change a boolean.</para>
///
/// <para>The command log is tested here for the same reason: it is the pane's
/// answer to the host no longer flashing a console window per child process, and
/// suppressing those windows without putting the output somewhere would have
/// deleted the only place a refused install could be read.</para>
///
/// <para>The action tests are about a different silence: the cell had one button
/// and one note, so every row it could not offer an update for was announced as
/// up to date — including the ones the machine did not have and the ones nothing
/// had managed to look up.</para>
/// </summary>
public sealed class ToolsPaneTests
{
    [Fact]
    public void A_finished_update_is_kept_as_the_last_run()
    {
        var tools = FakeDevToolService.With(Tool(enabled: true, installed: true, "1.0.0", "1.1.0")) with
        {
            Commands = [new DevToolCommand("claude plugin update architecture", 0, "Updated.")]
        };
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        RowButton(pane, "Update").Click();

        pane.WaitForAssertion(() => Assert.Single(tools.SavedRuns));
        var run = tools.SavedRuns.Single();
        Assert.Equal(DevToolRunKind.Update, run.Kind);
        Assert.Equal(DevToolRunOutcome.Succeeded, run.Outcome);
        Assert.True(run.FinishedAt >= run.StartedAt);
        Assert.Equal([new DevToolRunStep("architecture", "1.0.0", "1.1.0", DevToolRunOutcome.Succeeded, run.Steps[0].Duration)], run.Steps);
        Assert.EndsWith("Done.", run.Transcript, StringComparison.Ordinal);
    }

    /// <summary>A run's start and finish are read from the injected clock (app-defaults
    /// ADR 0007), so a pinned clock gives a pinned run.</summary>
    [Fact]
    public void A_run_is_stamped_from_the_injected_clock()
    {
        var now = new DateTimeOffset(2026, 10, 5, 9, 30, 0, TimeSpan.Zero);
        var tools = FakeDevToolService.With(Tool(enabled: true, installed: true, "1.0.0", "1.1.0"));
        using var context = Context(tools);
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(now));
        var pane = context.Render<ToolsPane>();

        RowButton(pane, "Update").Click();

        pane.WaitForAssertion(() => Assert.Single(tools.SavedRuns));
        var run = tools.SavedRuns.Single();
        Assert.Equal(now, run.StartedAt);
        Assert.Equal(now, run.FinishedAt);
    }

    [Fact]
    public void A_failed_install_is_kept_as_a_failed_install()
    {
        var tools = FakeDevToolService.With(Tool(enabled: true, installed: false, "not installed", "1.1.0")) with { Succeeds = false };
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        RowButton(pane, "Install").Click();

        pane.WaitForAssertion(() => Assert.Single(tools.SavedRuns));
        var run = tools.SavedRuns.Single();
        Assert.Equal(DevToolRunKind.Install, run.Kind);
        Assert.Equal(DevToolRunOutcome.Failed, run.Outcome);
        Assert.Null(run.Steps.Single().FromVersion);
        Assert.Contains(FakeDevToolService.RefusalMessage, run.Transcript, StringComparison.Ordinal);
    }

    [Fact]
    public void Update_all_is_kept_as_the_last_run()
    {
        var tools = FakeDevToolService.With(Tool(enabled: true, installed: true, "1.0.0", "1.1.0"));
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-update-all']").Click();

        pane.WaitForAssertion(() => Assert.Equal(DevToolRunKind.UpdateAll, Assert.Single(tools.SavedRuns).Kind));
    }

    [Fact]
    public void Checking_for_updates_is_not_a_run()
    {
        var tools = FakeDevToolService.With(Tool(enabled: true, installed: true, "1.0.0", "1.0.0"));
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-refresh']").Click();

        pane.WaitForAssertion(() => Assert.True(tools.Reads >= 2));
        Assert.Empty(tools.SavedRuns);
    }

    private static AngleSharp.Dom.IElement RowButton(IRenderedComponent<ToolsPane> pane, string label) =>
        pane.FindAll(".tools-inventory__action button").Single(button => button.TextContent.Trim() == label);

    /// <summary>
    /// The affordance this wave exists for. A registration that points at last
    /// week's port is the one defect the pane could see and could not repair: the
    /// row said "pointing elsewhere" in its status and then offered a note.
    /// </summary>
    [Fact]
    public void A_drifted_registration_offers_re_registering()
    {
        using var context = Context(FakeDevToolService.With(EndpointServer(drifted: true)));

        var button = context.Render<ToolsPane>().Find("[data-testid='tools-row-reregister']");

        Assert.Equal("Re-register", button.TextContent.Trim());
    }

    /// <summary>The other direction, which is the half that makes the first one
    /// mean anything: a button that is always there is not a finding, and a row
    /// whose registration is correct has nothing to press.</summary>
    [Fact]
    public void A_matching_registration_offers_no_re_registration()
    {
        using var context = Context(FakeDevToolService.With(EndpointServer(drifted: false)));

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-row-reregister']"));
        Assert.NotEmpty(pane.FindAll(".tools-inventory__action-note"));
    }

    /// <summary>
    /// Re-register is a label, not a fourth verb.
    ///
    /// <para>The port has one word for "make this machine match the config", and
    /// behind it the host already removes and re-adds a registration whose target
    /// differs. A new <c>DevToolAction</c> member would have been a second path to
    /// the same call with its own chance to diverge — so what is pinned is that
    /// pressing this names the row through <c>UpdateAsync</c>.</para>
    /// </summary>
    [Fact]
    public void Re_registering_goes_through_the_update_verb()
    {
        var tools = FakeDevToolService.With(EndpointServer(drifted: true));
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-row-reregister']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["mcp:backlog"], tools.Updated));
    }

    /// <summary>
    /// The port said something outside this pane changed what a listing would
    /// answer, so the listing is taken again.
    ///
    /// <para>Raised from a thread pool thread on purpose: that is where the
    /// desktop source raises it from — a bind or a release finishing — and a
    /// handler that did not marshal would be touching the renderer off its own
    /// thread.</para>
    /// </summary>
    [Fact]
    public async Task A_change_raised_by_the_port_re_lists()
    {
        var tools = FakeDevToolService.With(EndpointServer(drifted: false));
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        pane.WaitForAssertion(() => Assert.Equal(1, tools.Reads));

        await Task.Run(tools.RaiseChanged, TestContext.Current.CancellationToken);

        pane.WaitForAssertion(() => Assert.Equal(2, tools.Reads));
    }

    /// <summary>
    /// The other half of subscribing, and the reason the pane grew an
    /// <c>IDisposable</c>.
    ///
    /// <para>The service is a singleton and the pane is not: the shell renders it
    /// only while its surface is open. A pane that stayed on the service's event
    /// would be kept alive by it and would go on listing — walking the machine —
    /// into a renderer that has gone.</para>
    ///
    /// <para>Read off the port's own subscriber list rather than off a count that
    /// has not moved yet, because "Reads is still 1" is briefly true even when
    /// <c>Dispose</c> does nothing at all: the handler marshals onto the renderer
    /// before it re-lists, so the raise returns long before the read it started
    /// would land. The subscription being gone is the property, and it is
    /// answerable the moment the pane is disposed. The raise underneath it is
    /// kept as the end-to-end half, with the renderer given its turn first so
    /// that a handler which had somehow survived has already finished by the time
    /// the count is read.</para>
    /// </summary>
    [Fact]
    public async Task Disposing_the_pane_stops_listening()
    {
        var tools = FakeDevToolService.With(EndpointServer(drifted: false));
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        pane.WaitForAssertion(() => Assert.Equal(1, tools.Reads));

        // First, so that its absence below is something that was removed rather
        // than something that never happened.
        Assert.True(tools.Listening);

        await context.DisposeComponentsAsync();

        Assert.False(tools.Listening);

        await Task.Run(tools.RaiseChanged, TestContext.Current.CancellationToken);
        await context.Renderer.Dispatcher.InvokeAsync(() => { });

        Assert.Equal(1, tools.Reads);
    }

    /// <summary>
    /// A port somebody else is holding is a fact about the listener, not about
    /// the registration.
    ///
    /// <para>The server does not move to another port when it cannot bind — local
    /// ADR 0093 §1 is explicit that every registration names the port — so the
    /// collision is carried as a note and the registration is still judged on its
    /// own merits. The row that is both colliding and pointing elsewhere says both
    /// and still offers the repair.</para>
    /// </summary>
    [Fact]
    public void A_port_collision_is_a_note_rather_than_a_drift()
    {
        const string note = "Port 5757 is already in use, so the MCP server could not start. "
            + "Close whatever is using it, or choose another port — and change it in every registration too.";
        using var context = Context(FakeDevToolService.With(EndpointServer(drifted: true, note)));

        var pane = context.Render<ToolsPane>();

        Assert.Equal(note, pane.Find("[data-testid='tools-row-note']").TextContent.Trim());
        Assert.NotEmpty(pane.FindAll("[data-testid='tools-row-reregister']"));
    }

    [Fact]
    public void No_catalog_offers_creating_one_and_names_where_it_goes()
    {
        using var context = Context(FakeDevToolService.WithoutCatalog(@"C:\tools\ai-tools.json"));

        var pane = context.Render<ToolsPane>();

        var empty = pane.Find("[data-testid='tools-empty-no-catalog']");
        Assert.Contains(@"C:\tools\ai-tools.json", empty.TextContent, StringComparison.Ordinal);
        Assert.NotNull(pane.Find("[data-testid='tools-create-catalog']"));
        Assert.NotNull(pane.Find("[data-testid='tools-import-open']"));

        // The other two states, and the two acts that read a catalog there is not.
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-entries']"));
        Assert.Empty(pane.FindAll(".tools-inventory"));
        Assert.True(pane.Find("[data-testid='tools-refresh']").HasAttribute("disabled"));
        Assert.True(pane.Find("[data-testid='tools-update-all']").HasAttribute("disabled"));
    }

    [Fact]
    public void An_empty_catalog_offers_adding_a_tool_rather_than_creating_the_catalog_again()
    {
        using var context = Context(FakeDevToolService.With());

        var pane = context.Render<ToolsPane>();

        Assert.NotNull(pane.Find("[data-testid='tools-empty-no-entries']"));
        Assert.NotNull(pane.Find("[data-testid='tools-add-open']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-catalog']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
    }

    [Fact]
    public void A_first_read_draws_the_inventory_it_is_waiting_for_rather_than_a_sentence()
    {
        // The read walks the machine, so this pane is empty for seconds at a time.
        // A line of grey text there was indistinguishable from a pane that had
        // failed to draw - the defect this placeholder exists for.
        var reading = new TaskCompletionSource();
        using var context = Context(FakeDevToolService.With() with { Reading = reading });

        var pane = context.Render<ToolsPane>();

        var loading = pane.Find("[data-testid='tools-loading']");
        Assert.NotEmpty(loading.QuerySelectorAll(".skeleton"));

        // In the shape of the thing that is coming: the pane's own kind sections
        // and its own four-column rows, not a placeholder layout of its own.
        Assert.NotEmpty(loading.QuerySelectorAll(".tools-kind"));
        Assert.NotEmpty(loading.QuerySelectorAll(".data-table__row"));

        // And neither empty state, which is the other half of the confusion: a
        // pane still reading has not established that there is nothing to show.
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-catalog']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-entries']"));

        // And the badge does not answer a question the pane has not asked yet.
        // _catalogExists starts false, so this used to open on "No catalog" -
        // a verdict, beside a placeholder promising rows were on their way.
        Assert.Equal("Checking the catalog", pane.Find("[data-testid='tools-checked']").TextContent.Trim());

        reading.SetResult();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='tools-loading']")));
        Assert.NotNull(pane.Find("[data-testid='tools-empty-no-entries']"));
        Assert.Contains("0 entries", pane.Find("[data-testid='tools-checked']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_placeholder_is_one_wait_rather_than_forty_announcements()
    {
        var reading = new TaskCompletionSource();
        using var context = Context(FakeDevToolService.With() with { Reading = reading });

        var pane = context.Render<ToolsPane>();

        // The bars say nothing. What is being waited for is said once, by the
        // toolbar's status line above them.
        Assert.Equal("true", pane.Find("[data-testid='tools-loading']").GetAttribute("aria-hidden"));
        var status = pane.Find(".tools-panel__message");
        Assert.Equal("status", status.GetAttribute("role"));
        Assert.Contains("Checking configured tools", status.TextContent, StringComparison.Ordinal);

        reading.SetResult();
    }

    [Fact]
    public void Re_checking_a_populated_pane_keeps_the_rows_and_says_so_in_the_header()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture"));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        Assert.Empty(pane.FindAll("[data-testid='tools-refreshing']"));

        var reading = new TaskCompletionSource();
        service.Reading = reading;
        pane.Find("[data-testid='tools-refresh']").Click();

        // A re-check over versions already on screen must not blank them: what is
        // there is still true until a newer answer arrives, so the rows stay and
        // the header carries the only sign that anything is running.
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='tools-refreshing']")));
        Assert.NotEmpty(pane.FindAll("[data-tool-key]"));
        Assert.Empty(pane.FindAll("[data-testid='tools-loading']"));

        reading.SetResult();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='tools-refreshing']")));
    }

    [Fact]
    public void A_populated_catalog_draws_the_table_and_a_remove_on_every_row()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture"), Tool("mcp:Guidelines", "guidelines")));

        var pane = context.Render<ToolsPane>();

        Assert.Equal(2, pane.FindAll("[data-tool-key]").Count);
        Assert.Equal(2, pane.FindAll("[data-testid='tools-row-remove']").Count);
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-catalog']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-entries']"));

        // The toolbar grows the two acts the empty states were carrying.
        Assert.NotNull(pane.Find("[data-testid='tools-add-open']"));
        Assert.NotNull(pane.Find("[data-testid='tools-import-open']"));
    }

    [Fact]
    public void A_host_that_cannot_edit_the_catalog_is_offered_none_of_the_four_acts()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture")) with { CanEdit = false };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-open']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-import-open']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-row-remove']"));
    }

    /// <summary>Backlog's pane: the list is changed in Dev PCs (local ADR 0103, Consequences), and the pane says
    /// so above it, with none of the acts that would change it.</summary>
    [Fact]
    public void A_host_that_says_why_the_list_is_read_only_is_shown_saying_it()
    {
        const string reason = "This list is changed in Dev PCs. Open Dev PCs to add, edit or remove an entry.";
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture")) with { CanEdit = false, ReadOnlyReason = reason };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        Assert.Equal(reason, pane.Find("[data-testid='tools-read-only']").TextContent.Trim());
        Assert.Empty(pane.FindAll("[data-testid='tools-add-open']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-row-remove']"));
    }

    /// <summary>The reason is not shown while the host lets the list be edited, whatever it carries.</summary>
    [Fact]
    public void An_editable_list_says_no_read_only_reason()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture")) with { ReadOnlyReason = "Ignored while editable." };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-read-only']"));
    }

    /// <summary>With no list at all, the host's reason replaces the generic read-only aside.</summary>
    [Fact]
    public void A_missing_list_names_the_host_reason_instead_of_the_generic_aside()
    {
        var service = FakeDevToolService.WithoutCatalog() with { CanEdit = false, ReadOnlyReason = "Changed in Dev PCs." };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        Assert.Equal("Changed in Dev PCs.", pane.Find("[data-testid='tools-read-only']").TextContent.Trim());
        Assert.Empty(pane.FindAll("[data-testid='tools-start-read-only']"));
        Assert.Equal("This PC has no tool list yet.", pane.Find(".tools-start__lead").TextContent.Trim());
        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
    }

    [Fact]
    public void Creating_the_catalog_calls_the_port_and_re_reads_it()
    {
        var service = FakeDevToolService.WithoutCatalog();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;

        pane.Find("[data-testid='tools-create-catalog']").Click();

        Assert.Equal(1, service.SeededCreates);
        Assert.Equal(0, service.Creates);
        Assert.Equal(readsBefore + 1, service.Reads);
    }

    [Fact]
    public void An_edit_the_port_refuses_leaves_the_reason_on_screen_and_does_not_re_read()
    {
        var service = FakeDevToolService.WithoutCatalog() with { Succeeds = false };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;

        pane.Find("[data-testid='tools-create-catalog']").Click();

        Assert.Equal(1, service.SeededCreates);
        Assert.Equal(0, service.Creates);

        // A refresh here would replace the refusal with the ordinary "showing
        // tools from ..." line, which is the one moment it is worth less.
        Assert.Equal(readsBefore, service.Reads);
        Assert.Contains(FakeDevToolService.RefusalMessage, pane.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Adding_a_plugin_sends_the_draft_the_form_was_filled_with()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();

        pane.Find("[data-testid='tools-add-name'] input").Input("architecture");
        pane.Find("[data-testid='tools-add-source'] input").Input("JSdotNet/Copilot:plugins/architecture");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolKind.Plugin, draft.Kind);
        Assert.Equal("architecture", draft.Id);
        Assert.Equal("JSdotNet/Copilot:plugins/architecture", draft.Source);
        Assert.Empty(pane.FindAll("[data-testid='tools-add-dialog']"));
    }

    [Fact]
    public void A_plugin_with_no_source_never_reaches_the_port()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();

        pane.Find("[data-testid='tools-add-name'] input").Input("architecture");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);

        // The dialog stays open with the reason under the field it belongs to.
        Assert.NotNull(pane.Find("[data-testid='tools-add-dialog']"));
        Assert.Contains("A plugin needs a source.", pane.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Importing_sends_whatever_is_in_the_paste_box()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-import-open']").Click();

        pane.Find("[data-testid='tools-import-json'] textarea").Input("""{ "plugins": [] }""");
        pane.Find("[data-testid='tools-import-submit']").Click();

        Assert.Equal("""{ "plugins": [] }""", Assert.Single(service.Imported));
        Assert.Empty(pane.FindAll("[data-testid='tools-import-dialog']"));
    }

    [Fact]
    public void Removing_a_tool_asks_first_and_only_calls_the_port_on_the_confirm()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture"));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-row-remove']").Click();

        // The first click arms the question. Nothing has been removed yet.
        Assert.Empty(service.Removed);
        Assert.NotNull(pane.Find("[data-testid='tools-remove-dialog']"));

        pane.Find("[data-testid='tools-remove-confirm']").Click();

        Assert.Equal("plugin:architecture", Assert.Single(service.Removed));
    }

    [Fact]
    public void Cancelling_the_remove_question_removes_nothing()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture"));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-row-remove']").Click();
        pane.Find("[data-testid='tools-remove-cancel']").Click();

        Assert.Empty(service.Removed);
        Assert.Empty(pane.FindAll("[data-testid='tools-remove-dialog']"));
    }

    [Fact]
    public void The_commands_the_host_ran_are_on_screen_behind_a_fold()
    {
        var service = FakeDevToolService.With() with
        {
            Commands =
            [
                new("copilot --version", 0, "GitHub Copilot CLI 1.2.3"),
                new("dotnet tool search JSdotNet.MCP.Guidelines --exact-match", 1, "No packages found.")
            ]
        };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        // The trigger says how much there is to read, so a reader can tell an
        // empty check from a busy one without opening it.
        Assert.Contains("Command output (2)", pane.Find("[data-testid='tools-command-log']").TextContent, StringComparison.Ordinal);

        var transcript = pane.Find("[data-testid='tools-command-log-output']").TextContent;

        Assert.Contains("$ copilot --version", transcript, StringComparison.Ordinal);
        Assert.Contains("GitHub Copilot CLI 1.2.3", transcript, StringComparison.Ordinal);
        Assert.Contains("$ dotnet tool search JSdotNet.MCP.Guidelines --exact-match", transcript, StringComparison.Ordinal);
        Assert.Contains("No packages found.", transcript, StringComparison.Ordinal);

        // The failure carries its exit code and the success does not: a column of
        // zeroes would bury the one line worth finding.
        Assert.Contains("exit code 1", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("exit code 0", transcript, StringComparison.Ordinal);
    }

    /// <summary>
    /// The transcript is a rail beside the inventory rather than the last block
    /// under it: it sits in its own element outside the column the tools are in,
    /// so the stylesheet can put it down the side at the widths that have room.
    /// <para>A plain element and not a landmark: an aside with a name of its own
    /// would file a complementary region inside the app's main one and announce it
    /// as a word nothing on screen says. FoldControl already gives the transcript a
    /// labelled region, and its trigger already names it.</para>
    /// </summary>
    [Fact]
    public void The_transcript_sits_beside_the_inventory_and_not_inside_it()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture")) with
        {
            Commands = [new("copilot --version", 0, "GitHub Copilot CLI 1.2.3")]
        };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        var rail = pane.Find(".tools-panel__side");
        Assert.NotNull(rail.QuerySelector("[data-testid='tools-command-log']"));

        // No landmark and no name of its own: the disclosure inside it is both.
        Assert.Null(rail.GetAttribute("aria-label"));
        Assert.Empty(pane.FindAll("aside"));

        // Two children of the content grid, and the tools are in the other one.
        var main = pane.Find(".tools-panel__main");
        Assert.Null(main.QuerySelector(".tools-panel__side"));
        Assert.NotNull(main.QuerySelector("[data-testid='tools-kind']"));
    }

    /// <summary>
    /// The inventory is the shared library's table, so what a reader on a screen
    /// reader is handed is a table: a real heading row over real cells, rather
    /// than divs claiming through <c>role</c> to be the thing they are drawn as.
    /// <para>The roles went with the grid they described. An element that says
    /// <c>role="cell"</c> is asking to be taken for one; a <c>td</c> simply
    /// is one, and it cannot fall out of step with how the row is laid out.</para>
    /// </summary>
    [Fact]
    public void The_inventory_is_a_table_rather_than_divs_wearing_its_roles()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        var pane = context.Render<ToolsPane>();

        foreach (var role in new[] { "role=\"table\"", "role=\"row\"", "role=\"columnheader\"", "role=\"cell\"" })
        {
            Assert.DoesNotContain(role, pane.Markup, StringComparison.Ordinal);
        }

        var table = pane.Find(".tools-inventory table");
        var headings = table.QuerySelectorAll("thead th");

        Assert.Equal(["Tool", "Installed", "Available", "Status", "Actions"], headings.Select(heading => heading.TextContent.Trim()));
        Assert.All(headings, heading => Assert.Equal("col", heading.GetAttribute("scope")));

        // One cell per heading, in the same order. Nothing in the component can
        // check that for the row template, which is the price of a cell holding a
        // button rather than a string.
        var row = table.QuerySelector("tbody tr");

        Assert.NotNull(row);
        Assert.Equal(headings.Length, row!.QuerySelectorAll("td").Length);
    }

    /// <summary>
    /// The row element belongs to the library, so the two things this pane needs
    /// on it arrive through the component rather than through a row the pane draws
    /// itself: the key a driver scopes the shared per-row test ids by, and the
    /// quieting a row this machine has switched off is drawn with.
    /// </summary>
    [Fact]
    public void A_row_carries_its_own_key_and_says_when_the_machine_has_switched_it_off()
    {
        using var context = Context(FakeDevToolService.With(
            Tool(enabled: false, installed: true, "0.4.0", "0.5.0")));

        var row = context.Render<ToolsPane>().Find("[data-tool-key]");

        Assert.Equal("TR", row.TagName);
        Assert.Equal("plugin:architecture", row.GetAttribute("data-tool-key"));

        // Beside the library's own row class rather than instead of it: the frame
        // is still the frame, and this is one row of it reading quieter.
        Assert.Contains("data-table__row", row.ClassList);
        Assert.Contains("tools-inventory__row--disabled", row.ClassList);
    }

    /// <summary>A row that is up to date says so in words; the one that is behind
    /// is the only place a version is worth looking at, so the newer number is
    /// marked in the cell that reports it and nowhere else.</summary>
    [Fact]
    public void The_newer_version_is_marked_in_the_cell_that_reports_it()
    {
        using var context = Context(FakeDevToolService.With(
            Tool(enabled: true, installed: true, "0.4.0", "0.5.0")));

        var pane = context.Render<ToolsPane>();
        var marked = pane.Find(".tools-inventory__version--new");

        Assert.Equal("TD", marked.TagName);
        Assert.Contains("0.5.0", marked.TextContent, StringComparison.Ordinal);

        // The installed column is not news, whichever way the two numbers read.
        Assert.Single(pane.FindAll(".tools-inventory__version--new"));
        Assert.DoesNotContain("0.4.0", marked.TextContent, StringComparison.Ordinal);
    }

    /// <summary>
    /// Three slots, so the stylesheet can give each one a column of its own and
    /// line them up down the group. They were three loose children of a wrapping
    /// row, which put the toggle and Remove wherever the status happened to end.
    /// </summary>
    [Fact]
    public void Each_thing_a_row_lets_you_do_is_in_a_slot_of_its_own()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        var actions = context.Render<ToolsPane>().Find(".tools-inventory__actions");

        Assert.NotNull(actions.QuerySelector(".tools-inventory__action"));
        Assert.NotNull(actions.QuerySelector(".tools-inventory__toggle"));

        var remove = actions.QuerySelector(".tools-inventory__remove");
        Assert.NotNull(remove);
        Assert.NotNull(remove!.QuerySelector("[data-testid='tools-row-remove']"));
    }

    /// <summary>
    /// The grid those slots sit in is an element inside the cell, not the cell
    /// itself. A <c>td</c> carrying <c>display: grid</c> is not a table-cell box any
    /// more: it loses the row's vertical alignment, and the bottom rule the library
    /// draws on every cell is drawn around the grid instead of at the row's edge.
    /// <para>It also decides the restack. Inside the narrow container query the
    /// blanket <c>display: block</c> on <c>.tools-inventory .data-table__row &gt; td</c>
    /// outranks a bare <c>.tools-inventory__actions</c>, so a grid declared on the
    /// cell would be overruled — and every rule the narrow block writes for the
    /// group would be inert at exactly the widths the restack exists for.</para>
    /// </summary>
    [Fact]
    public void The_actions_grid_is_inside_the_cell_rather_than_the_cell_itself()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        var actions = context.Render<ToolsPane>().Find(".tools-inventory__actions");

        Assert.Equal("DIV", actions.TagName);

        var cell = actions.ParentElement;
        Assert.NotNull(cell);
        Assert.Equal("TD", cell!.TagName);
        Assert.Contains("tools-inventory__actions-cell", cell.ClassName ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// The slot a row does not offer is absent rather than empty — and the row
    /// that proves it is the marketplace, which has no Enable or Disable at all.
    /// <para>This is the case the stylesheet's explicit columns exist for. The
    /// track stays reserved so the status slot ends where it does in every other
    /// row, but nothing is drawn in it: a row that offers two things must not
    /// carry an element for the third.</para>
    /// </summary>
    [Fact]
    public void A_row_with_nothing_to_toggle_carries_no_toggle_slot()
    {
        using var context = Context(FakeDevToolService.With(Marketplace(known: true)));

        var actions = context.Render<ToolsPane>().Find(".tools-inventory__actions");

        Assert.Null(actions.QuerySelector(".tools-inventory__toggle"));
        Assert.NotNull(actions.QuerySelector(".tools-inventory__action"));
        Assert.NotNull(actions.QuerySelector(".tools-inventory__remove"));
    }

    /// <summary>A host that starts no processes — the browser's unsupported
    /// service, or a check that failed before it ran anything — has nothing to
    /// show, and an empty disclosure is worse than none.</summary>
    [Fact]
    public void A_host_that_ran_nothing_shows_no_fold()
    {
        using var context = Context(FakeDevToolService.With());

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-command-log']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-command-log-output']"));
    }

    /// <summary>The contradiction this pane was reported for: a plugin that is
    /// enabled in the catalog and absent from the machine was labelled "up to
    /// date" beside its own "not installed" version, because the only action the
    /// cell knew how to offer was an update.</summary>
    [Fact]
    public void An_enabled_tool_that_is_absent_offers_to_install_it()
    {
        var actions = ActionsFor(Tool(enabled: true, installed: false, "not installed", "0.4.0"));

        Assert.Contains("Install", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", actions, StringComparison.Ordinal);
    }

    /// <summary>A failed version lookup is not agreement. The cell says which of
    /// the two it is rather than reporting the tool as current.</summary>
    [Fact]
    public void A_tool_whose_available_version_is_unknown_says_so()
    {
        var actions = ActionsFor(Tool(enabled: true, installed: true, "0.4.0", "unknown"));

        Assert.Contains("Version unknown", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", actions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_the_machine_already_has_at_the_published_version_is_up_to_date()
    {
        var actions = ActionsFor(Tool(enabled: true, installed: true, "0.4.0", "0.4.0"));

        Assert.Contains("Up to date", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Install", actions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_switched_off_in_the_config_still_reads_as_disabled()
    {
        var actions = ActionsFor(Tool(enabled: false, installed: false, "not installed", "0.4.0"));

        Assert.Contains("Disabled", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Install", actions, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each version cell carries its own label, because the heading row is not
    /// always there to carry it. Narrow enough and the four columns stack — the pane
    /// can be 338px wide while the row's tracks need 504px — and a stack under a
    /// hidden heading row leaves two bare version strings with nothing saying which
    /// is installed and which is available. The labels are in the markup at every
    /// width and the stylesheet decides when they show; see
    /// <see cref="ToolsInventoryLayoutTests"/> for the other half.
    /// </summary>
    [Fact]
    public void Every_version_cell_says_which_version_it_is()
    {
        using var context = Context(FakeDevToolService.With(
            Tool(enabled: true, installed: true, "0.4.0", "0.5.0")));

        var row = context.Render<ToolsPane>().Find("[data-tool-key]");
        var cells = row.QuerySelectorAll(".tools-inventory__version");

        Assert.Equal(2, cells.Length);
        Assert.Equal(["Installed", "Available"], cells
            .Select(cell => cell.QuerySelector(".tools-inventory__cell-label")!.TextContent)
            .ToArray());

        // The label sits beside the version rather than replacing it.
        Assert.Contains("0.4.0", cells[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("0.5.0", cells[1].TextContent, StringComparison.Ordinal);
    }

    /// <summary>Which hosts a row is for decides what its Update actually does.
    /// A catalog driving two hosts through one row is unreadable without it being
    /// said, and "says nothing" reads as "Copilot only".</summary>
    [Fact]
    public void Every_row_says_which_hosts_it_is_for()
    {
        var service = FakeDevToolService.With(
            Tool("plugin:architecture", "architecture") with { Hosts = DevToolHosts.Default },
            Tool("plugin:claude-desktop", "claude-desktop") with { Hosts = DevToolHosts.Claude },
            Tool("plugin:copilot-app", "copilot-app") with { Hosts = DevToolHosts.Copilot });
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        // One chip per host, beside the name.
        var labels = pane.FindAll("[data-testid='tools-row-hosts']")
            .Select(chips => string.Join("|", chips.QuerySelectorAll(".tools-inventory__hosts").Select(chip => chip.TextContent.Trim())))
            .ToArray();

        Assert.Equal(["Copilot|Claude", "Claude", "Copilot"], labels);
    }

    /// <summary>An application is machine software, not a registration with an AI
    /// tool, so it has no host to name and gets no badge at all.
    ///
    /// <para>It used to get one reading "No host", which is what the label says for
    /// the flags value an application deliberately carries. That answered a
    /// question the row had never asked, on every one of the fifty-odd application
    /// rows at once.</para></summary>
    [Fact]
    public void An_application_row_carries_no_host_badge()
    {
        var application = Tool("app:Microsoft.VisualStudioCode", "Visual Studio Code") with
        {
            Kind = DevToolKind.Application,
            Hosts = DevToolHosts.None
        };
        using var context = Context(FakeDevToolService.With(application));

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-row-hosts']"));
    }

    /// <summary>The badge carries what each host answered, when there is more than
    /// one answer to carry. A row whose hosts agree gets no tooltip — the columns
    /// already say it.</summary>
    [Fact]
    public void A_row_whose_hosts_disagree_names_both_answers()
    {
        var tool = Tool("plugin:architecture", "architecture") with
        {
            HostStates =
            [
                new(DevToolHosts.Copilot, true, "1.2.0", "1.2.0", "Enabled plugin"),
                new(DevToolHosts.Claude, false, "not installed", "1.2.0", "Not installed")
            ]
        };
        using var context = Context(FakeDevToolService.With(tool));

        var badge = context.Render<ToolsPane>().Find("[data-testid='tools-row-hosts']");

        Assert.Contains("Copilot: Enabled plugin", badge.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Contains("Claude: Not installed", badge.GetAttribute("title"), StringComparison.Ordinal);
    }

    /// <summary>A plugin Copilot already has and Claude has never heard of is
    /// still a plugin this machine is short of, and one press acts on both.</summary>
    [Fact]
    public void A_plugin_missing_on_only_one_host_still_offers_to_install_it()
    {
        var actions = ActionsFor(Tool("plugin:architecture", "architecture") with
        {
            HostStates =
            [
                new(DevToolHosts.Copilot, true, "1.2.0", "1.2.0", "Enabled plugin"),
                new(DevToolHosts.Claude, false, "not installed", "1.2.0", "Not installed")
            ]
        });

        Assert.Contains("Install", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", actions, StringComparison.Ordinal);
    }

    /// <summary>
    /// AC6. An MCP server registered by the command it declares has no package,
    /// so there is nothing for an Install to install and no version for an Update
    /// to move to — and the note that replaces them says which of the pane's
    /// no-mechanism states this is.
    ///
    /// <para>"Install by hand", which is what every other row with no mechanism
    /// reads, would be the wrong afternoon entirely: nobody is going to install
    /// anything, because the catalog registers this one by its command.</para>
    /// </summary>
    [Fact]
    public void A_command_registered_mcp_row_offers_no_install()
    {
        var actions = ActionsFor(CommandRegisteredServer());

        Assert.Contains("No .NET tool to install", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Install by hand", actions, StringComparison.Ordinal);

        // Capitalised, which is what the two buttons would read. The note beside
        // them says "to install" in lower case.
        Assert.DoesNotContain("Install<", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Update", actions, StringComparison.Ordinal);

        // What the row does keep: the machine can still say it does not want it.
        using var context = Context(FakeDevToolService.With(CommandRegisteredServer()));
        var enabled = context.Render<ToolsPane>().Find("[data-tool-key='mcp:aspire'] [data-testid='tools-row-enabled'] [role='switch']");
        Assert.Equal("true", enabled.GetAttribute("aria-checked"));
    }

    /// <summary>AC4 through the column the reader actually looks at: the command
    /// line stands in for the installed version, and nothing opposite it claims a
    /// version was looked up.</summary>
    [Fact]
    public void A_command_registered_mcp_row_reports_its_command_where_a_version_goes()
    {
        using var context = Context(FakeDevToolService.With(CommandRegisteredServer()));

        var row = context.Render<ToolsPane>().Find("[data-tool-key='mcp:aspire']");

        Assert.Contains("aspire agent mcp", row.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", row.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Version unknown", row.TextContent, StringComparison.Ordinal);
    }

    /// <summary>A marketplace has no version to be behind, so it never earns an
    /// Update the way a tool does. What it has is two states and one verb for
    /// each.</summary>
    [Theory]
    [InlineData(true, "Update")]
    [InlineData(false, "Add")]
    public void A_marketplace_row_offers_adding_or_refreshing_it(bool known, string expected)
    {
        var actions = ActionsFor(Marketplace(known));

        Assert.Contains(expected, actions, StringComparison.Ordinal);
    }

    /// <summary>It is not a tool this machine opts into — it is where the Claude
    /// plugins that do come from — so the only way to stop wanting one is to
    /// remove it.</summary>
    [Fact]
    public void A_marketplace_row_cannot_be_disabled()
    {
        using var context = Context(FakeDevToolService.With(Marketplace(known: true)));

        Assert.Empty(context.Render<ToolsPane>().FindAll("[role='switch']"));
    }

    /// <summary>A marketplace Claude has never been told about is the one gap that
    /// fails a whole block of rows for a single reason, so "Update all" is offered
    /// for it even though a marketplace has no version to be behind.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Update_all_is_offered_while_a_marketplace_is_still_missing(bool known, bool expectDisabled)
    {
        using var context = Context(FakeDevToolService.With(Marketplace(known)));

        var pane = context.Render<ToolsPane>();
        var updateAll = pane.Find("[data-testid='tools-update-all']");

        Assert.Equal(expectDisabled, updateAll.HasAttribute("disabled"));
    }

    [Fact]
    public void Adding_a_marketplace_sends_a_name_and_a_source()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Marketplace));

        pane.Find("[data-testid='tools-add-name'] input").Input("jsdotnet-copilot");
        pane.Find("[data-testid='tools-add-source'] input").Input("JSdotNet/Copilot");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolKind.Marketplace, draft.Kind);
        Assert.Equal("jsdotnet-copilot", draft.Id);
        Assert.Equal("JSdotNet/Copilot", draft.Source);

        // A marketplace is a Claude mechanism whatever the hosts selector last had,
        // and the selector is not on screen for one.
        Assert.Equal(DevToolHosts.Claude, draft.Hosts);
    }

    [Fact]
    public void A_marketplace_with_no_source_never_reaches_the_port()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Marketplace));

        pane.Find("[data-testid='tools-add-name'] input").Input("jsdotnet-copilot");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);
        Assert.Contains("A marketplace needs a source.", pane.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Adding_a_claude_only_plugin_sends_its_hosts_and_its_claude_names()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-hosts'] select").Change(nameof(DevToolHosts.Claude));

        pane.Find("[data-testid='tools-add-name'] input").Input("jsdotnet-project-guidelines");
        pane.Find("[data-testid='tools-add-source'] input").Input("JSdotNet/Copilot:plugins/guidelines");
        pane.Find("[data-testid='tools-add-claude-name'] input").Input("guidelines");
        pane.Find("[data-testid='tools-add-claude-marketplace'] input").Input("anthropic-skills");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolHosts.Claude, draft.Hosts);
        Assert.Equal("guidelines", draft.ClaudeName);
        Assert.Equal("anthropic-skills", draft.ClaudeMarketplace);
    }

    /// <summary>Both blank in the ordinary case: the Claude id falls back to the
    /// plugin's own name and to the first marketplace in the catalog, and writing
    /// either out when it only restates the fallback makes the catalog harder to
    /// read.</summary>
    [Fact]
    public void A_copilot_only_plugin_is_not_asked_about_claude_at_all()
    {
        using var context = Context(FakeDevToolService.With());

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-hosts'] select").Change(nameof(DevToolHosts.Copilot));

        Assert.Empty(pane.FindAll("[data-testid='tools-add-claude-name']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-claude-marketplace']"));
    }

    [Fact]
    public void Adding_an_mcp_server_sends_the_claude_registration_it_was_given()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.McpServer));

        pane.Find("[data-testid='tools-add-package-id'] input").Input("JSdotNet.MCP.Guidelines");
        pane.Find("[data-testid='tools-add-name'] input").Input("jsdotnet-project-guidelines");
        pane.Find("[data-testid='tools-add-claude-server-name'] input").Input("jsdotnet-coding-guidelines");
        pane.Find("[data-testid='tools-add-claude-command'] input").Input("jsdotnet-guidelines-mcpserver");
        pane.Find("[data-testid='tools-add-claude-args'] input").Input("agent mcp");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolKind.McpServer, draft.Kind);
        Assert.Equal("jsdotnet-coding-guidelines", draft.ClaudeServerName);
        Assert.Equal("jsdotnet-guidelines-mcpserver", draft.ClaudeCommand);
        Assert.Equal(["agent", "mcp"], draft.ClaudeArgs);

        // The mechanism every entry written before there was a choice was, so it
        // is what the form submits without being asked.
        Assert.Equal(DevToolMcpMechanism.DotNetTool, draft.McpMechanism);
        Assert.Null(draft.ServerCommand);
    }

    /// <summary>
    /// AC9. The other kind of MCP server the array holds, which the form could
    /// not express at all: it only ever asked for a package id, so the one entry
    /// this repository's own catalog registers by command could not be added
    /// through the dialog that is meant to write the catalog.
    /// </summary>
    [Fact]
    public void Adding_a_command_registered_mcp_server_sends_the_command_it_was_given()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.McpServer));
        pane.Find("[data-testid='tools-add-mcp-mechanism'] select").Change(nameof(DevToolMcpMechanism.Command));

        // The package id box is gone with the mechanism that had one: what
        // identifies this entry is its name.
        Assert.Empty(pane.FindAll("[data-testid='tools-add-package-id']"));

        pane.Find("[data-testid='tools-add-server-name'] input").Input("aspire");
        pane.Find("[data-testid='tools-add-server-command'] input").Input("aspire");
        pane.Find("[data-testid='tools-add-server-args'] input").Input("agent mcp");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolKind.McpServer, draft.Kind);
        Assert.Equal(DevToolMcpMechanism.Command, draft.McpMechanism);
        Assert.Equal("aspire", draft.Id);
        Assert.Equal("aspire", draft.ServerCommand);
        Assert.Equal(["agent", "mcp"], draft.ServerArgs);

        // No Claude section: the command above is what every host it targets is
        // registered with, and a section restating it would be a second place for
        // the same command to drift.
        Assert.Null(draft.ClaudeCommand);
    }

    /// <summary>The same thing the port refuses, refused under the field it is
    /// about: a server with no package id and no command has nothing to install
    /// and nothing to register.</summary>
    [Fact]
    public void A_command_registered_mcp_server_is_refused_without_a_command()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.McpServer));
        pane.Find("[data-testid='tools-add-mcp-mechanism'] select").Change(nameof(DevToolMcpMechanism.Command));

        pane.Find("[data-testid='tools-add-server-name'] input").Input("aspire");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);
        Assert.Contains(
            "needs a command",
            pane.Find("[data-testid='tools-add-server-command']").TextContent,
            StringComparison.Ordinal);
    }

    /// <summary>An install-by-hand row's download page is typed into the dialog
    /// and sent with the draft, for an application and for an MCP server.</summary>
    [Theory]
    [InlineData(nameof(DevToolKind.Application))]
    [InlineData(nameof(DevToolKind.McpServer))]
    public void Adding_a_tool_sends_the_download_page_it_was_given(string kind)
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(kind);

        if (kind == nameof(DevToolKind.Application))
        {
            pane.Find("[data-testid='tools-add-provider'] select").Change(nameof(DevToolProvider.Manual));
            pane.Find("[data-testid='tools-add-app-id'] input").Input("Dev.Drive");
        }
        else
        {
            pane.Find("[data-testid='tools-add-mcp-mechanism'] select").Change(nameof(DevToolMcpMechanism.Command));
            pane.Find("[data-testid='tools-add-server-name'] input").Input("aspire");
            pane.Find("[data-testid='tools-add-server-command'] input").Input("aspire");
        }

        pane.Find("[data-testid='tools-add-download'] input").Input("https://example.com/install");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Equal("https://example.com/install", Assert.Single(service.Added).Download);
    }

    /// <summary>A download page the Overview would refuse to link is refused under
    /// its own field, and nothing is sent.</summary>
    [Fact]
    public void A_download_page_that_is_not_http_is_refused_under_its_field()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));
        pane.Find("[data-testid='tools-add-app-id'] input").Input("Git.Git");
        pane.Find("[data-testid='tools-add-download'] input").Input("javascript:alert(1)");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);
        Assert.Contains(
            DevToolConfiguration.DownloadNotLinkableMessage,
            pane.Find("[data-testid='tools-add-download']").TextContent,
            StringComparison.Ordinal);
    }

    /// <summary>A plugin and a marketplace are installed from here whenever they
    /// are missing, so the dialog offers neither a download page.</summary>
    [Fact]
    public void The_download_page_is_offered_only_for_kinds_installed_by_hand()
    {
        using var context = Context(FakeDevToolService.With());

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();

        Assert.Empty(pane.FindAll("[data-testid='tools-add-download']"));
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Marketplace));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-download']"));
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));
        Assert.Single(pane.FindAll("[data-testid='tools-add-download']"));
    }

    /// <summary>The catalog stopped being six rows of AI tooling and became this
    /// machine's whole software inventory, so the kind is the first thing a row
    /// has to be filed under: "a plugin is missing" and "an application is
    /// missing" are two different afternoons.</summary>
    [Fact]
    public void Rows_are_filed_under_a_heading_per_kind()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:architecture", "architecture"),
            Tool("mcp:Guidelines", "guidelines"),
            Application("Git.Git", "Git")));

        var pane = context.Render<ToolsPane>();
        var kinds = pane.FindAll("[data-testid='tools-kind']");

        // One tab per kind, every one drawn whether or not it holds rows, with the
        // rows that set up the PC and those confirmed by hand split off, and command-line tools last.
        Assert.Equal(
            [nameof(DevToolKind.Plugin), nameof(DevToolKind.Marketplace), nameof(DevToolKind.McpServer), nameof(DevToolKind.Application), "PcSetting", "Checklist", nameof(DevToolKind.CliTool)],
            kinds.Select(section => section.GetAttribute("data-tool-kind")));
        Assert.NotNull(kinds[0].QuerySelector("[data-tool-key='plugin:architecture']"));
        Assert.NotNull(kinds[2].QuerySelector("[data-tool-key='mcp:Guidelines']"));
        Assert.NotNull(kinds[3].QuerySelector("[data-tool-key='app:Git.Git']"));
        Assert.NotNull(kinds[1].QuerySelector("[data-testid='tools-kind-empty']"));
    }

    /// <summary>Within the applications the entry's own group is the sub-heading.
    /// The setup guide this catalog follows is a sequence of steps, and fifty rows
    /// in one list lose it.</summary>
    [Fact]
    public void Applications_are_filed_under_the_group_the_catalog_gave_them()
    {
        using var context = Context(FakeDevToolService.With(
            Application("Git.Git", "Git", group: "Developer Configurations baseline"),
            Application("git-pull-rebase", "git pull.rebase is true", group: "Git configuration"),
            Application("git-rebase-autostash", "git rebase.autoStash is true", group: "Git configuration")));

        var pane = context.Render<ToolsPane>();
        var groups = pane.FindAll("[data-tool-group]");

        Assert.Equal(2, groups.Count);

        var git = pane.Find("[data-tool-group='Application:Git configuration']");

        Assert.NotNull(git.QuerySelector("[data-tool-key='app:git-pull-rebase']"));
        Assert.NotNull(git.QuerySelector("[data-tool-key='app:git-rebase-autostash']"));
        Assert.Null(git.QuerySelector("[data-tool-key='app:Git.Git']"));

        // The trigger says how much is behind it, so a folded group can be read
        // without opening it.
        Assert.Contains("Git configuration", git.QuerySelector("[data-testid='tools-group-toggle']")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("2 applications", git.QuerySelector("[data-testid='tools-group-toggle']")!.TextContent, StringComparison.Ordinal);
    }

    /// <summary>A machine that is set up correctly should open this pane to
    /// headings and no rows. The fifty-odd rows behind them are worth having and
    /// are not worth scrolling past every time.</summary>
    [Fact]
    public void A_group_with_nothing_outstanding_starts_folded_and_one_with_work_does_not()
    {
        using var context = Context(FakeDevToolService.With(
            Application("Microsoft.VisualStudioCode", "Visual Studio Code", group: "Baseline"),
            Application("Microsoft.PowerToys", "PowerToys", group: "Team tools", installed: false, installedVersion: "not installed", availableVersion: "0.96.1")));

        var pane = context.Render<ToolsPane>();

        Assert.True(pane.Find("[data-tool-group='Application:Baseline'] .tools-inventory").HasAttribute("hidden"));
        Assert.False(pane.Find("[data-tool-group='Application:Team tools'] .tools-inventory").HasAttribute("hidden"));
    }

    /// <summary>
    /// The disclosure and the thing it discloses still point at each other now
    /// that the table is a component. The id and the hidden state ride the
    /// component's unmatched attributes onto its root — the one part of this
    /// migration that is not the pane's own markup — and a trigger whose
    /// <c>aria-controls</c> names nothing on the page reads as an inert control to
    /// anyone not looking at the rows appear.
    /// </summary>
    [Fact]
    public void The_group_toggle_names_the_table_it_opens()
    {
        using var context = Context(FakeDevToolService.With(
            Application("Microsoft.VisualStudioCode", "Visual Studio Code", group: "Baseline")));

        var pane = context.Render<ToolsPane>();
        var controls = pane.Find("[data-testid='tools-group-toggle']").GetAttribute("aria-controls");

        Assert.False(string.IsNullOrWhiteSpace(controls));
        Assert.Equal(controls, pane.Find("[data-tool-group='Application:Baseline'] .tools-inventory").Id);
    }

    [Fact]
    public void A_folded_group_opens_when_it_is_asked_to()
    {
        using var context = Context(FakeDevToolService.With(
            Application("Microsoft.VisualStudioCode", "Visual Studio Code", group: "Baseline")));

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-group-toggle']").Click();

        Assert.False(pane.Find("[data-tool-group='Application:Baseline'] .tools-inventory").HasAttribute("hidden"));
    }

    /// <summary>The package manager knows it and cannot install it unattended —
    /// an IDE whose workloads need an hour and an override, a suite whose
    /// activation is a sign-in. The row still reports what is installed; it just
    /// has no button, and it says where the reason is.</summary>
    [Fact]
    public void A_package_that_has_to_be_installed_by_hand_is_offered_no_button()
    {
        var tool = Application(
            "Microsoft.Office",
            "Microsoft 365 apps",
            installed: false,
            installable: false,
            installedVersion: "not installed",
            availableVersion: "16.0.18827.20164",
            status: "Not installed · Click-to-Run activation is interactive.");

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        Assert.Equal("Install by hand — see the note", pane.Find(".tools-inventory__action-note").TextContent);
        Assert.DoesNotContain(
            pane.FindAll(".tools-inventory__actions button"),
            button => button.TextContent.Trim() == "Install");

        // The reason is on the row rather than in a status line that scrolls away.
        Assert.Equal("Click-to-Run activation is interactive.", pane.Find("[data-testid='tools-row-note']").TextContent);
    }

    /// <summary>A checklist row has no version on either side, so every
    /// version-shaped answer is a claim about nothing. "Version unknown" was true
    /// and useless: the row never had one to look up.</summary>
    [Theory]
    [InlineData(true, "Detected")]
    [InlineData(false, "Not detected")]
    public void A_checklist_row_reports_detection_rather_than_a_version(bool detected, string expected)
    {
        var tool = Application(
            "dev-drive",
            "Dev Drive configured",
            installed: detected,
            installable: false,
            installedVersion: DevToolOutput.NoVersion,
            availableVersion: DevToolOutput.NoVersion,
            status: detected ? "Checklist item: done" : "Checklist item: not done yet");

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        Assert.Equal(expected, InstalledValue(pane));
        Assert.Equal(expected, pane.Find(".tools-inventory__action-note").TextContent);
        Assert.DoesNotContain("Version unknown", pane.Markup, StringComparison.Ordinal);
        // The status chip may say the row matches the catalog; the version-shaped
        // cells may not claim a version nobody looked up.
        Assert.DoesNotContain("Up to date", pane.Find(".tools-inventory__actions").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", InstalledValue(pane), StringComparison.Ordinal);
    }

    /// <summary>Two of the checklist rows declare an install of their own — a git
    /// config that can set itself. Those are checklist items that can fix
    /// themselves, and they keep the button the others do not have.</summary>
    [Fact]
    public void A_checklist_row_that_can_fix_itself_still_offers_the_fix()
    {
        var actions = ActionsFor(Application(
            "git-pull-rebase",
            "git pull.rebase is true",
            installed: false,
            installedVersion: DevToolOutput.NoVersion,
            availableVersion: DevToolOutput.NoVersion,
            status: "Not configured"));

        Assert.Contains("Install", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Not detected", actions, StringComparison.Ordinal);
    }

    /// <summary>Nothing checked this machine; somebody ticked a box on it. The row
    /// says so in the Installed column too, because a manual row drawn as a found
    /// state is what would make the other fifty worth less.</summary>
    [Theory]
    [InlineData(false, "Not confirmed")]
    [InlineData(true, "Confirmed by hand")]
    public void A_row_nothing_can_check_never_reads_as_verified(bool acknowledged, string expected)
    {
        using var context = Context(FakeDevToolService.With(ManualApplication(acknowledged)));
        var pane = context.Render<ToolsPane>();

        Assert.Equal(expected, InstalledValue(pane));
        Assert.Empty(pane.FindAll(".tools-inventory__action-note"));
    }

    /// <summary>The defect the acknowledgement port method exists for: ticking the
    /// box used to go through Update, which was the row's only control — so the
    /// tick removed the only way to take it back.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_manual_row_can_be_ticked_and_unticked(bool acknowledged, bool expected)
    {
        var service = FakeDevToolService.With(ManualApplication(acknowledged));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-row-acknowledge'] input").Change(expected);

        Assert.Equal(("app:office-signed-in", expected), Assert.Single(service.Acknowledgements));
    }

    /// <summary>A manual row is never offered an install: there is nothing to run
    /// and nothing that could report having run it.</summary>
    [Fact]
    public void A_manual_row_is_offered_a_box_and_not_a_button()
    {
        using var context = Context(FakeDevToolService.With(ManualApplication(acknowledged: false)));
        var pane = context.Render<ToolsPane>();

        Assert.NotNull(pane.Find("[data-testid='tools-row-acknowledge']"));
        Assert.DoesNotContain(
            pane.FindAll(".tools-inventory__actions button"),
            button => button.TextContent.Trim() is "Install" or "Update");
    }

    /// <summary>A row this machine has switched off has nothing to confirm, and a
    /// tick on one would be a statement about something it has said it is not
    /// doing.</summary>
    [Fact]
    public void A_manual_row_this_machine_has_switched_off_is_offered_no_box()
    {
        var tool = ManualApplication(acknowledged: false) with { ConfiguredEnabled = false };
        using var context = Context(FakeDevToolService.With(tool));

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-row-acknowledge']"));
        Assert.Equal("Disabled", pane.Find(".tools-inventory__action-note").TextContent);
    }

    /// <summary>The add form's kind chain is binary-exhaustive and falls through
    /// to the MCP server, so an application without a branch of its own would have
    /// been offered a package id and a Claude registration.</summary>
    [Fact]
    public void Choosing_an_application_asks_about_an_application()
    {
        using var context = Context(FakeDevToolService.With());

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));

        Assert.NotNull(pane.Find("[data-testid='tools-add-provider']"));
        Assert.NotNull(pane.Find("[data-testid='tools-add-app-id']"));

        // Neither the MCP server's fields nor the hosts selector: an application is
        // installed into the machine, not into an AI host.
        Assert.Empty(pane.FindAll("[data-testid='tools-add-package-id']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-claude-command']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-hosts']"));

        // The command boxes belong to the one mechanism that has to be told how to
        // find itself, and winget is not it.
        Assert.Empty(pane.FindAll("[data-testid='tools-add-detect-command']"));
    }

    [Fact]
    public void Adding_a_winget_application_sends_its_id_and_its_provider()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));

        pane.Find("[data-testid='tools-add-app-id'] input").Input("Microsoft.PowerToys");
        pane.Find("[data-testid='tools-add-name'] input").Input("PowerToys");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolKind.Application, draft.Kind);
        Assert.Equal("Microsoft.PowerToys", draft.Id);
        Assert.Equal("PowerToys", draft.DisplayName);
        Assert.Equal(DevToolProvider.Winget, draft.Provider);
        Assert.Null(draft.Source);

        // Not a host's tool, whatever the hosts selector was last left on for some
        // other kind.
        Assert.Equal(DevToolHosts.None, draft.Hosts);
    }

    [Fact]
    public void Adding_a_command_application_sends_the_commands_it_was_given()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));
        pane.Find("[data-testid='tools-add-provider'] select").Change(nameof(DevToolProvider.Command));

        pane.Find("[data-testid='tools-add-app-id'] input").Input("git-pull-rebase");
        pane.Find("[data-testid='tools-add-name'] input").Input("git pull.rebase is true");
        pane.Find("[data-testid='tools-add-detect-command'] input").Input("git");
        pane.Find("[data-testid='tools-add-detect-args'] input").Input("config --global pull.rebase");
        pane.Find("[data-testid='tools-add-detect-expect'] input").Input("true");
        pane.Find("[data-testid='tools-add-install-command'] input").Input("git");
        pane.Find("[data-testid='tools-add-install-args'] input").Input("config --global pull.rebase true");
        pane.Find("[data-testid='tools-add-submit']").Click();

        var draft = Assert.Single(service.Added);
        Assert.Equal(DevToolProvider.Command, draft.Provider);
        Assert.Equal("git", draft.DetectCommand);
        Assert.Equal(["config", "--global", "pull.rebase"], draft.DetectArgs);
        Assert.Equal("true", draft.DetectExpect);
        Assert.Equal("git", draft.InstallCommand);
        Assert.Equal(["config", "--global", "pull.rebase", "true"], draft.InstallArgs);
    }

    /// <summary>The other mechanisms know how to find their own package. A command
    /// entry that was not told can never answer whether the machine has it, so it
    /// is refused under the field it is about rather than written and drawn
    /// forever as a row of unknowns.</summary>
    [Fact]
    public void A_command_application_with_no_detect_command_never_reaches_the_port()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));
        pane.Find("[data-testid='tools-add-provider'] select").Change(nameof(DevToolProvider.Command));

        pane.Find("[data-testid='tools-add-app-id'] input").Input("dev-drive");
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);
        Assert.Contains("A command application needs a detect command.", pane.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_with_no_id_never_reaches_the_port()
    {
        var service = FakeDevToolService.With();
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-add-open']").Click();
        pane.Find("[data-testid='tools-add-kind'] select").Change(nameof(DevToolKind.Application));
        pane.Find("[data-testid='tools-add-submit']").Click();

        Assert.Empty(service.Added);
        Assert.Contains("An application needs an id.", pane.Markup, StringComparison.Ordinal);
    }

    /// <summary>One application row, as the port would answer it. Ungrouped by
    /// default, because an ungrouped kind is always open and a test about an
    /// action cell should not also be a test about a disclosure.</summary>
    internal static DevToolInfo Application(
        string id,
        string name,
        string? group = null,
        bool installed = true,
        bool installable = true,
        bool enabled = true,
        string installedVersion = "1.0.0",
        string availableVersion = "1.0.0",
        string status = "Application installed") =>
        new(
            $"app:{id}",
            DevToolKind.Application,
            name,
            "winget",
            enabled,
            installed,
            installedVersion,
            availableVersion,
            status)
        {
            Hosts = DevToolHosts.None,
            Group = group,
            Installable = installable
        };

    /// <summary>A row nothing can probe: its detected state is the acknowledgement
    /// and nothing else.</summary>
    internal static DevToolInfo ManualApplication(bool acknowledged) =>
        Application(
            "office-signed-in",
            "Office apps activated and signed in",
            installed: acknowledged,
            installable: false,
            installedVersion: DevToolOutput.NotInstalled,
            availableVersion: DevToolOutput.NoVersion,
            status: acknowledged ? "Confirmed by hand" : "Nothing can check this") with
        {
            Acknowledged = acknowledged,
            ConfirmedByHand = true
        };

    // ------------------------------------------------------------ stale versions

    /// <summary>AC3. The reported <c>claude-desktop</c> row, once its Available
    /// column comes from the same marketplace its Installed column does: nothing
    /// to press, no highlight on the version, and the plain word for it.</summary>
    [Fact]
    public void A_claude_plugin_at_its_marketplace_version_is_up_to_date_with_no_update_offered()
    {
        var tool = HostedTool("0.8.0", "0.8.0", DevToolVersionAuthority.ClaudeMarketplace, DevToolVersionAuthority.ClaudeMarketplace);

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        var actions = pane.Find(".tools-inventory__actions").TextContent;
        Assert.Contains("Up to date", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Update", actions, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll(".tools-inventory__version--new"));

        // And nothing for "Update all" to act on either, which is the toolbar's
        // half of the same claim.
        var updateAll = pane.Find("[data-testid='tools-update-all']");
        Assert.True(updateAll.HasAttribute("disabled"));
    }

    /// <summary>AC2 and AC9. Two numbers that never came from the same authority
    /// are not an update the row may offer, and not an agreement either: the cell
    /// says nothing looked it up rather than badging an update that pressing
    /// Update could not possibly clear.</summary>
    [Fact]
    public void A_row_whose_two_columns_came_from_two_authorities_offers_nothing_to_press()
    {
        var tool = HostedTool("0.7.0", "0.8.0", DevToolVersionAuthority.ClaudeMarketplace, DevToolVersionAuthority.CopilotSource);

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        var actions = pane.Find(".tools-inventory__actions").TextContent;
        Assert.Contains("Version unknown", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("Up to date", actions, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll(".tools-inventory__version--new"));
    }

    /// <summary>AC4. A repository-backed row reports the local mirror rather than
    /// the artifacts copied out of it, and says so on its own line instead of
    /// letting the version columns imply an install it never inspected.</summary>
    [Fact]
    public void A_repository_row_says_on_the_row_that_it_reports_the_mirror()
    {
        var note = DevToolRefresh.MirrorNote(@"plugins\copilot-app\extensions");
        var tool = HostedTool(
            "c4652f3",
            "c4652f3",
            DevToolVersionAuthority.RepositoryMirror,
            DevToolVersionAuthority.RepositoryMirror,
            $"Configured plugin \u00b7 {note}");

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        Assert.Equal(note, pane.Find("[data-testid='tools-row-note']").TextContent);
        Assert.Contains("Up to date", pane.Find(".tools-inventory__actions").TextContent, StringComparison.Ordinal);
    }

    /// <summary>
    /// The pane header is the same library component the kind sub-headings below
    /// it already rendered, wearing this pane's own class names - and the count
    /// badge and the close control are still in the pane's own actions wrapper.
    /// </summary>
    [Fact]
    public void The_header_is_the_shared_component_wearing_this_panes_classes()
    {
        using var context = Context(FakeDevToolService.WithoutCatalog());

        var pane = context.Render<ToolsPane>();
        var header = pane.Find(".tools-panel__header");

        PaneHeaderAssertions.AssertPaneHeader(header, "tools-panel", "installed-tools-title");
        PaneHeaderAssertions.AssertPaneHeaderActions(header, "tools-panel");
        Assert.NotNull(header.QuerySelector(".tools-panel__header-actions [data-testid='tools-host-filter']"));
        Assert.Equal("No catalog on this machine", header.QuerySelector("[data-testid='tools-checked']")!.TextContent.Trim());
    }

    /// <summary>
    /// What a plugin row says about Claude's cache: every version, which of them
    /// something still loads, and a Remove on exactly the ones nothing does.
    ///
    /// <para>The in-use chip having no button is the point. A person clearing
    /// "old versions" by hand deletes the folder a project scope still points
    /// at, and that does not move the project on — it breaks it.</para>
    /// </summary>
    [Fact]
    public void A_plugin_row_lists_its_cached_versions_and_offers_remove_only_on_the_stale_ones()
    {
        var service = FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.0", @"C:\Users\me\.claude\plugins\cache\jsdotnet-devbook\devbook\1.0.0", Installs: 17),
            new DevToolCachedVersion("1.0.1", @"C:\Users\me\.claude\plugins\cache\jsdotnet-devbook\devbook\1.0.1", Installs: 1),
            new DevToolCachedVersion("1.1.0", @"C:\Users\me\.claude\plugins\cache\jsdotnet-devbook\devbook\1.1.0", Installs: 0)));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();

        var chips = pane.FindAll("[data-testid='tools-row-cache-version']");
        Assert.Equal(["1.0.0", "1.0.1", "1.1.0"], chips.Select(chip => chip.GetAttribute("data-version")));
        Assert.Equal(["true", "true", "false"], chips.Select(chip => chip.GetAttribute("data-in-use")));
        Assert.Contains("in use by 17 installs", chips[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("in use", chips[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("stale", chips[2].TextContent, StringComparison.Ordinal);

        var remove = Assert.Single(pane.FindAll("[data-testid='tools-row-cache-remove']"));
        Assert.Equal("Remove cached 1.1.0 of devbook", remove.GetAttribute("aria-label"));

        // The toolbar's clear is a kind tab's; on the Overview it is a Needs you card.
        pane.Find("[data-testid='tools-tab-plugins']").Click();
        Assert.Contains("Clear stale cache (1)", pane.Find("[data-testid='tools-cache-clear']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_with_nothing_cached_draws_no_cache_line_and_no_clear_button()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-row-cache']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-cache-clear']"));
    }

    [Fact]
    public void A_cache_with_nothing_stale_is_listed_but_offers_nothing_to_clear()
    {
        using var context = Context(FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.1", @"C:\cache\devbook\1.0.1", Installs: 1))));

        var pane = context.Render<ToolsPane>();

        Assert.NotNull(pane.Find("[data-testid='tools-row-cache']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-row-cache-remove']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-cache-clear']"));
    }

    [Fact]
    public void Removing_a_cached_version_names_the_row_and_the_version_and_re_reads()
    {
        var service = FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.0", @"C:\cache\devbook\1.0.0", Installs: 0),
            new DevToolCachedVersion("1.0.1", @"C:\cache\devbook\1.0.1", Installs: 1)));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;
        pane.Find("[data-testid='tools-row-cache-remove']").Click();

        // Asked first. The delete is a recursive one under the person's profile,
        // and until the dialog is answered nothing has left the disk.
        Assert.Empty(service.CacheRemovals);
        Assert.Contains("1.0.0 of devbook", pane.Find("[data-testid='tools-cache-remove-dialog']").TextContent, StringComparison.Ordinal);
        pane.Find("[data-testid='tools-cache-remove-confirm']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(("plugin:devbook", "1.0.0"), Assert.Single(service.CacheRemovals));
            Assert.Equal(readsBefore + 1, service.Reads);
        });
    }

    [Fact]
    public void Cancelling_the_cache_removal_dialog_removes_nothing()
    {
        var service = FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.0", @"C:\cache\devbook\1.0.0", Installs: 0),
            new DevToolCachedVersion("1.0.1", @"C:\cache\devbook\1.0.1", Installs: 1)));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-row-cache-remove']").Click();
        pane.Find("[data-testid='tools-cache-remove-cancel']").Click();

        Assert.Empty(service.CacheRemovals);
        Assert.Empty(pane.FindAll("[data-testid='tools-cache-remove-dialog']"));
    }

    [Fact]
    public void Clearing_the_stale_cache_calls_the_port_once_and_re_reads()
    {
        var service = FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.0", @"C:\cache\devbook\1.0.0", Installs: 0),
            new DevToolCachedVersion("1.0.1", @"C:\cache\devbook\1.0.1", Installs: 0)));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;
        pane.Find("[data-testid='tools-tab-plugins']").Click();
        pane.Find("[data-testid='tools-cache-clear']").Click();

        Assert.Equal(0, service.StaleCacheClears);
        Assert.Contains("2 cached versions", pane.Find("[data-testid='tools-cache-remove-dialog']").TextContent, StringComparison.Ordinal);
        pane.Find("[data-testid='tools-cache-remove-confirm']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(1, service.StaleCacheClears);
            Assert.Equal(readsBefore + 1, service.Reads);
        });
    }

    /// <summary>A refused delete keeps the port's reason on the status line and
    /// does not re-read — the same rule every catalog edit keeps, because a
    /// refresh would replace the reason with "showing tools from".</summary>
    [Fact]
    public void A_refused_cache_removal_keeps_the_reason_and_does_not_re_read()
    {
        var service = FakeDevToolService.With(CachedPlugin(
            new DevToolCachedVersion("1.0.0", @"C:\cache\devbook\1.0.0", Installs: 0))) with { Succeeds = false };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;
        pane.Find("[data-testid='tools-row-cache-remove']").Click();
        pane.Find("[data-testid='tools-cache-remove-confirm']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Single(service.CacheRemovals);
            Assert.Contains(FakeDevToolService.RefusalMessage, pane.Find(".tools-panel__message").TextContent, StringComparison.Ordinal);
        });
        Assert.Equal(readsBefore, service.Reads);
    }

    private static DevToolInfo CachedPlugin(params DevToolCachedVersion[] cached) =>
        Tool("plugin:devbook", "devbook") with { CachedVersions = cached };

    /// <summary>
    /// The shape a server reached over HTTP arrives in: nothing to install,
    /// nothing published to be behind, and one Claude registration that is either
    /// pointing where the catalog says or is not.
    ///
    /// <para>Built by hand rather than through the desktop head, which is not a
    /// preference: that head is a MAUI window no test project can reference. What
    /// is pinned here is the pane's half of the contract — given a host state that
    /// says it drifted, this is what the row offers.</para>
    /// </summary>
    private static DevToolInfo EndpointServer(bool drifted, string? note = null, bool enabled = true)
    {
        const string configured = "http://127.0.0.1:5757/mcp";
        var registered = drifted ? "http://127.0.0.1:5656/mcp" : configured;
        const string status = "Registered by the URL it declares";

        return new DevToolInfo(
            "mcp:backlog",
            DevToolKind.McpServer,
            "backlog",
            configured,
            ConfiguredEnabled: enabled,
            Installed: true,
            configured,
            DevToolOutput.NoVersion,
            note is null ? status : $"{status} · {note}")
        {
            Installable = false,
            Hosts = DevToolHosts.Claude,
            HostStates =
            [
                new DevToolHostState(
                    DevToolHosts.Claude,
                    Installed: true,
                    registered,
                    configured,
                    drifted
                        ? "Registered with Claude as 'backlog', pointing elsewhere"
                        : "Registered with Claude as 'backlog'")
                {
                    RegistrationDrifted = drifted
                }
            ]
        };
    }

    internal static BunitContext Context(IDevToolService service)
    {
        var context = new BunitContext();

        // The modal moves focus into itself when it opens, which is a JS call.
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(service);
        // The use cases the pane sends, each a handler over the port above (local ADR 0085 §6).
        context.Services.AddDevPcUseCases();
        return context;
    }

    internal static DevToolInfo Tool(string key, string name) => new(
        key,
        key.StartsWith("plugin:", StringComparison.Ordinal) ? DevToolKind.Plugin : DevToolKind.McpServer,
        name,
        "source",
        ConfiguredEnabled: true,
        Installed: true,
        "1.0.0",
        "1.0.0",
        "Enabled plugin");

    /// <summary>The row this repository's own catalog produces for the Aspire CLI
    /// server: registered by the command it declares, so no package, no published
    /// version, and nothing to install.</summary>
    private static DevToolInfo CommandRegisteredServer() => new(
        "mcp:aspire",
        DevToolKind.McpServer,
        "aspire",
        "aspire agent mcp",
        ConfiguredEnabled: true,
        Installed: true,
        "aspire agent mcp",
        DevToolOutput.NoVersion,
        "Registered by the command it declares")
    {
        Installable = false
    };

    /// <summary>The one row's action cell, as text. The pane is rendered with a
    /// single tool so the cell is unambiguous without reaching for an index.</summary>
    private static string ActionsFor(DevToolInfo tool)
    {
        using var context = Context(FakeDevToolService.With(tool));

        return context.Render<ToolsPane>().Find(".tools-inventory__actions").TextContent;
    }

    /// <summary>What the Installed cell reports, without the column label in front
    /// of it.
    ///
    /// <para>The label is in the markup at every width — the narrow layout hides the
    /// heading row, so each version cell has to name itself, see
    /// <see cref="Every_version_cell_says_which_version_it_is"/>. A test about what
    /// a row <em>says</em> is not a test about that label, so it reads past it
    /// rather than pinning both to one string.</para></summary>
    private static string InstalledValue(IRenderedComponent<ToolsPane> pane)
    {
        var cell = pane.Find("[data-testid='tools-row-installed']");
        var label = cell.QuerySelector(".tools-inventory__cell-label")?.TextContent ?? string.Empty;

        return cell.TextContent[label.Length..].Trim();
    }

    /// <summary>A Claude marketplace row, either already known to Claude or not
    /// yet added. Its Available column is honest rather than empty: there is no
    /// published version to compare a marketplace against.</summary>
    private static DevToolInfo Marketplace(bool known) => new(
        "marketplace:jsdotnet-copilot",
        DevToolKind.Marketplace,
        "jsdotnet-copilot",
        "JSdotNet/Copilot",
        ConfiguredEnabled: true,
        Installed: known,
        known ? "configured" : "not installed",
        DevToolOutput.NoVersion,
        known ? "Configured marketplace" : "Not added to Claude yet")
    {
        Hosts = DevToolHosts.Claude
    };

    private static DevToolInfo Tool(bool enabled, bool installed, string installedVersion, string availableVersion) =>
        new(
            "plugin:architecture",
            DevToolKind.Plugin,
            "architecture",
            "JSdotNet/Copilot:plugins/architecture",
            enabled,
            installed,
            installedVersion,
            availableVersion,
            "Configured plugin");

    /// <summary>A plugin row with one host's answer behind it, so a test can say
    /// which mechanism each version column came from — the thing the row's own
    /// two columns cannot carry.</summary>
    private static DevToolInfo HostedTool(
        string installedVersion,
        string availableVersion,
        DevToolVersionAuthority installedAuthority,
        DevToolVersionAuthority availableAuthority,
        string status = "Configured plugin")
    {
        var state = new DevToolHostState(DevToolHosts.Claude, Installed: true, installedVersion, availableVersion, status)
        {
            InstalledAuthority = installedAuthority,
            AvailableAuthority = availableAuthority
        };

        return new DevToolInfo(
            "plugin:claude-desktop",
            DevToolKind.Plugin,
            "claude-desktop",
            "JSdotNet/Copilot:plugins/claude-desktop",
            ConfiguredEnabled: true,
            Installed: true,
            installedVersion,
            availableVersion,
            status)
        {
            Hosts = DevToolHosts.Claude,
            HostStates = [state]
        };
    }

    /// <summary>A port that records what it was asked and answers from a fixed
    /// catalog. A record so a test can vary one field of it without a builder.</summary>
    internal sealed record FakeDevToolService : IDevToolService
    {
        public const string RefusalMessage = "The catalog is read-only on this machine.";

        private readonly List<DevToolInfo> _tools = [];

        public bool CatalogExists { get; init; } = true;

        public string CatalogPath { get; init; } = @"C:\tools\ai-tools.json";

        /// <summary>This machine's choices file, which the Overview footer names.</summary>
        public string PcConfigPath { get; init; } = @"C:\tools\this-pc\ai-tools.json";

        public bool CanEdit { get; init; } = true;

        /// <summary>Why the host says the list cannot be edited here; null says nothing.</summary>
        public string? ReadOnlyReason { get; init; }

        public bool Succeeds { get; init; } = true;

        /// <summary>What the host would have run. Init-only like the flags beside
        /// it, so a test that does not care about the transcript never mentions
        /// one and the fold stays off its screen.</summary>
        public IReadOnlyList<DevToolCommand> Commands { get; init; } = [];

        public int Reads { get; private set; }

        /// <summary>Empty catalogs written: "add tools one at a time".</summary>
        public int Creates { get; private set; }

        /// <summary>Catalogs written from this machine: the recommended card.</summary>
        public int SeededCreates { get; private set; }

        public List<DevToolDraft> Added { get; } = [];

        public List<string> Removed { get; } = [];

        /// <summary>Every acknowledgement the pane asked for, with the state it
        /// asked for. The state matters as much as the key: the defect this
        /// method exists for was a tick that could only ever go one way.</summary>
        public List<(string Key, bool Acknowledged)> Acknowledgements { get; } = [];

        public List<string> Imported { get; } = [];

        public static FakeDevToolService With(params DevToolInfo[] tools)
        {
            var service = new FakeDevToolService();
            service._tools.AddRange(tools);
            return service;
        }

        public static FakeDevToolService WithoutCatalog(string catalogPath = @"C:\tools\ai-tools.json") =>
            new() { CatalogExists = false, CatalogPath = catalogPath };

        /// <summary>Held open by a test that wants to look at the pane mid-read.
        /// The real port walks the machine and takes seconds over it; every other
        /// test here wants that over before the first render, so this is null
        /// unless a test says otherwise.</summary>
        public TaskCompletionSource? Reading { get; set; }

        public async Task<DevToolCatalog> ListAsync(CancellationToken ct = default)
        {
            Reads++;

            if (Reading is not null)
            {
                await Reading.Task;
            }

            return new DevToolCatalog(
                CatalogExists ? _tools : [],
                CatalogExists ? "Showing tools." : $"Tool catalog was not found at {CatalogPath}.",
                CatalogExists,
                CatalogPath,
                CanEdit)
            {
                Commands = Commands,
                PcConfigPath = PcConfigPath,
                ReadOnlyReason = ReadOnlyReason
            };
        }

        /// <summary>Every key the pane asked to update, in order. The key matters
        /// as much as the count: Re-register and Update are deliberately one verb
        /// on this port, so the only evidence that the new button is wired to the
        /// right row is which row it named.</summary>
        public List<string> Updated { get; } = [];

        public Task<DevToolActionResult> UpdateAsync(string key, CancellationToken ct = default)
        {
            Updated.Add(key);
            return Answer();
        }

        /// <summary>What a real port raises when this machine's MCP server moved
        /// under the pane — the port, the listener, the feature switch.</summary>
        public event Action? Changed;

        /// <summary>Raises it. From a test's own <c>Task.Run</c> where the point
        /// is that the pane marshals: the desktop source raises this on whatever
        /// thread a bind or a release finished on.</summary>
        public void RaiseChanged() => Changed?.Invoke();

        /// <summary>Whether anything is on that event at all.
        ///
        /// <para>The only answer about unsubscribing that is true the instant it
        /// is asked. Everything downstream of a raise — the marshal, the re-list,
        /// the count — lands later, so a test that watches the count cannot tell
        /// "nobody is listening" from "nobody has got there yet", and passes
        /// against a <c>Dispose</c> that does nothing.</para></summary>
        public bool Listening => Changed is not null;

        public Task<DevToolActionResult> UpdateAllAsync(CancellationToken ct = default) => Answer();

        /// <summary>What an Update all does when a test drives it step by step:
        /// handed the pane's progress, it reports what it likes and answers when it
        /// likes. Null for every test that only wants the run to finish.</summary>
        public Func<IProgress<DevToolRunProgress>?, Task<DevToolActionResult>>? UpdateAllRun { get; init; }

        public Task<DevToolActionResult> UpdateAllWithProgressAsync(IProgress<DevToolRunProgress>? progress, CancellationToken ct = default) =>
            UpdateAllRun?.Invoke(progress) ?? Answer();

        /// <summary>Every key the pane asked to switch on, in order.</summary>
        public List<string> Enabled { get; } = [];

        /// <summary>Every key the pane asked to switch off, in order.</summary>
        public List<string> Disabled { get; } = [];

        public Task<DevToolActionResult> EnableAsync(string key, CancellationToken ct = default)
        {
            Enabled.Add(key);
            return Answer();
        }

        public Task<DevToolActionResult> DisableAsync(string key, CancellationToken ct = default)
        {
            Disabled.Add(key);
            return Answer();
        }

        public Task<DevToolActionResult> AcknowledgeAsync(string key, bool acknowledged, CancellationToken ct = default)
        {
            Acknowledgements.Add((key, acknowledged));
            return Answer();
        }

        public Task<DevToolActionResult> CreateCatalogAsync(CancellationToken ct = default)
        {
            Creates++;
            return Answer();
        }

        public Task<DevToolActionResult> CreateCatalogFromMachineAsync(CancellationToken ct = default)
        {
            SeededCreates++;
            return Answer();
        }

        public Task<DevToolActionResult> AddAsync(DevToolDraft draft, CancellationToken ct = default)
        {
            Added.Add(draft);
            return Answer();
        }

        public Task<DevToolActionResult> RemoveAsync(string key, CancellationToken ct = default)
        {
            Removed.Add(key);
            return Answer();
        }

        public Task<DevToolActionResult> ImportAsync(string json, CancellationToken ct = default)
        {
            Imported.Add(json);
            return Answer();
        }

        public Task<DevToolActionResult> RemoveCachedVersionAsync(string key, string version, CancellationToken ct = default)
        {
            CacheRemovals.Add((key, version));
            return Answer();
        }

        public Task<DevToolActionResult> RemoveStaleCacheAsync(CancellationToken ct = default)
        {
            StaleCacheClears++;
            return Answer();
        }

        /// <summary>Every cached version the pane asked to delete, with the row
        /// it belongs to.</summary>
        public List<(string Key, string Version)> CacheRemovals { get; } = [];

        public int StaleCacheClears { get; private set; }

        /// <summary>Every run the pane kept as the last one, in the order it kept
        /// them.</summary>
        public List<DevToolLastRun> SavedRuns { get; } = [];

        /// <summary>Makes reading the last run throw, as a broken record file
        /// would.</summary>
        public bool LastRunReadFails { get; init; }

        public Task<DevToolLastRun?> ReadLastRunAsync(CancellationToken ct = default) => LastRunReadFails
            ? Task.FromException<DevToolLastRun?>(new IOException("The last-run file could not be read."))
            : Task.FromResult(SavedRuns.LastOrDefault());

        public Task SaveLastRunAsync(DevToolLastRun run, CancellationToken ct = default)
        {
            SavedRuns.Add(run);
            return Task.CompletedTask;
        }

        private Task<DevToolActionResult> Answer() => Task.FromResult(
            Succeeds ? DevToolActionResult.Ok("Done.") : DevToolActionResult.Failed(RefusalMessage));
    }
}
