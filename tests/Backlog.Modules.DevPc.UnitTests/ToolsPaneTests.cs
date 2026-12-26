using Backlog.Modules.DevPc.UI;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The tools surface, against a fake port. Three states with three different
/// things to do in them, the rule that an edit only re-reads the catalog when
/// the port said it worked, and what a row offers for the tool it is showing.
///
/// <para>The pane is rendered directly rather than through Home: what it draws is
/// decided entirely by the <see cref="DevToolCatalog"/> it is handed, and going
/// through the shell would mean standing up a workspace to change a boolean.</para>
/// </summary>
public sealed class ToolsPaneTests
{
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
    /// own merits.</para>
    /// </summary>
    [Fact]
    public void A_port_collision_is_a_note_rather_than_a_drift()
    {
        const string note = "Port 5757 is already in use, so the MCP server could not start. "
            + "Close whatever is using it, or choose another port — and change it in every registration too.";
        using var context = Context(FakeDevToolService.With(EndpointServer(drifted: true, note)));

        var pane = context.Render<ToolsPane>();

        Assert.Equal(note, pane.Find("[data-testid='tools-row-note']").TextContent.Trim());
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

        // The other two states.
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-entries']"));
        Assert.Empty(pane.FindAll(".tools-inventory"));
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
        // and its own table rows, not a placeholder layout of its own.
        Assert.NotEmpty(loading.QuerySelectorAll(".tools-kind"));
        Assert.NotEmpty(loading.QuerySelectorAll(".data-table__row"));

        // And neither empty state, which is the other half of the confusion: a
        // pane still reading has not established that there is nothing to show.
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-catalog']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-empty-no-entries']"));

        // And the header does not answer a question the pane has not asked yet:
        // no line about the catalog until the read has said whether there is one.
        Assert.Empty(pane.FindAll("[data-testid='tools-checked']"));

        reading.SetResult();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='tools-loading']")));
        Assert.NotNull(pane.Find("[data-testid='tools-empty-no-entries']"));
        Assert.Equal("The catalog is empty", pane.Find("#installed-tools-title").TextContent.Trim());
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
        Assert.Contains("Reading the tool list", status.TextContent, StringComparison.Ordinal);

        reading.SetResult();
    }

    [Fact]
    public void Re_reading_a_populated_pane_keeps_the_rows_and_says_so_in_the_header()
    {
        var service = FakeDevToolService.With(Tool("plugin:architecture", "architecture"));
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        Assert.Empty(pane.FindAll("[data-testid='tools-refreshing']"));

        var reading = new TaskCompletionSource();
        service.Reading = reading;
        pane.Find("[data-tool-key='plugin:architecture'] [role='switch']").Click();

        // A press reads the list again, over rows already on screen. It must not blank them: what is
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
    public void A_create_the_port_refuses_lists_again_and_leaves_the_reason_on_screen()
    {
        var service = FakeDevToolService.WithoutCatalog() with { Succeeds = false };
        using var context = Context(service);

        var pane = context.Render<ToolsPane>();
        var readsBefore = service.Reads;

        pane.Find("[data-testid='tools-create-catalog']").Click();

        Assert.Equal(1, service.SeededCreates);
        Assert.Equal(0, service.Creates);

        // Listed again, since a list may have appeared, but the refusal stays
        // over the listing's own line.
        Assert.Equal(readsBefore + 1, service.Reads);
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

        Assert.Equal(["Tool", "On this PC"], headings.Select(heading => heading.TextContent.Trim()));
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

    /// <summary>
    /// Two slots, so the stylesheet can give each one a column of its own and
    /// line them up down the group.
    /// </summary>
    [Fact]
    public void Each_thing_a_row_lets_you_do_is_in_a_slot_of_its_own()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        var actions = context.Render<ToolsPane>().Find(".tools-inventory__actions");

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
    /// track stays reserved so Remove sits where it does in every other row, but
    /// nothing is drawn in it.</para>
    /// </summary>
    [Fact]
    public void A_row_with_nothing_to_toggle_carries_no_toggle_slot()
    {
        using var context = Context(FakeDevToolService.With(Marketplace()));

        var actions = context.Render<ToolsPane>().Find(".tools-inventory__actions");

        Assert.Null(actions.QuerySelector(".tools-inventory__toggle"));
        Assert.NotNull(actions.QuerySelector(".tools-inventory__remove"));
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

    /// <summary>It is not a tool this machine opts into — it is where the Claude
    /// plugins that do come from — so the only way to stop wanting one is to
    /// remove it.</summary>
    [Fact]
    public void A_marketplace_row_cannot_be_disabled()
    {
        using var context = Context(FakeDevToolService.With(Marketplace()));

        Assert.Empty(context.Render<ToolsPane>().FindAll("[role='switch']"));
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
        Assert.True(pane.Find("[data-tool-group='Application:Baseline'] .tools-inventory").HasAttribute("hidden"));

        pane.Find("[data-testid='tools-group-toggle']").Click();
        Assert.False(pane.Find("[data-tool-group='Application:Baseline'] .tools-inventory").HasAttribute("hidden"));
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

    /// <summary>AC4. A repository-backed row reports the local mirror rather than
    /// the artifacts copied out of it, and says so on its own line instead of
    /// letting the version columns imply an install it never inspected.</summary>
    [Fact]
    public void A_repository_row_says_on_the_row_that_it_reports_the_mirror()
    {
        var note = DevToolRefresh.MirrorNote(@"plugins\copilot-app\extensions");
        var tool = Tool("plugin:claude-desktop", "claude-desktop") with { Status = $"Configured plugin \u00b7 {note}" };

        using var context = Context(FakeDevToolService.With(tool));
        var pane = context.Render<ToolsPane>();

        Assert.Equal(note, pane.Find("[data-testid='tools-row-note']").TextContent);
    }

    /// <summary>
    /// The pane header is the library's section header, wearing this pane's own
    /// class names and naming the pane's section.
    /// </summary>
    [Fact]
    public void The_header_is_the_shared_component_wearing_this_panes_classes()
    {
        using var context = Context(FakeDevToolService.WithoutCatalog());

        var pane = context.Render<ToolsPane>();
        var header = pane.Find(".tools-panel__header");

        var title = header.QuerySelector(".tools-panel__title");
        Assert.NotNull(title);
        Assert.Equal("installed-tools-title", title!.Id);
        Assert.Equal("No tool catalog on this machine yet", title.TextContent.Trim());
        Assert.Equal("No catalog on this machine", header.QuerySelector(".tools-panel__subtitle")!.TextContent.Trim());
        Assert.NotNull(header.QuerySelector(".tools-panel__header-actions"));
    }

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

    /// <summary>A marketplace row Claude already knows.</summary>
    private static DevToolInfo Marketplace() => new(
        "marketplace:jsdotnet-copilot",
        DevToolKind.Marketplace,
        "jsdotnet-copilot",
        "JSdotNet/Copilot",
        ConfiguredEnabled: true,
        Installed: true,
        "configured",
        DevToolOutput.NoVersion,
        "Configured marketplace")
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

    /// <summary>A port that records what it was asked and answers from a fixed
    /// catalog. A record so a test can vary one field of it without a builder.</summary>
    internal sealed record FakeDevToolService : IDevToolService
    {
        public const string RefusalMessage = "The catalog is read-only on this machine.";

        private readonly List<DevToolInfo> _tools = [];

        public bool CatalogExists { get; init; } = true;

        public string CatalogPath { get; init; } = @"C:\tools\ai-tools.json";

        /// <summary>This machine's choices file.</summary>
        public string PcConfigPath { get; init; } = @"C:\tools\this-pc\ai-tools.json";

        public bool CanEdit { get; init; } = true;

        public bool Succeeds { get; init; } = true;

        /// <summary>What the host would have run. Init-only like the flags beside
        /// it, so a test that does not care about the transcript never mentions
        /// one.</summary>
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
                PcConfigPath = PcConfigPath
            };
        }

        /// <summary>Every key the pane asked to update, in order. The key matters
        /// as much as the count: it is the only evidence that a button is wired to
        /// the right row.</summary>
        public List<string> Updated { get; } = [];

        public Task<DevToolActionResult> UpdateAsync(string key, CancellationToken ct = default)
        {
            Updated.Add(key);
            OnUpdate?.Invoke(key);

            return Refusals.TryGetValue(key, out var reason)
                ? Task.FromResult(DevToolActionResult.Failed(reason, Commands))
                : Answer();
        }

        /// <summary>The rows whose update fails, each with what the port says about it.</summary>
        public Dictionary<string, string> Refusals { get; } = [];

        /// <summary>Called with the key as an update starts.</summary>
        public Action<string>? OnUpdate { get; init; }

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
        /// handed the caller's progress, it reports what it likes and answers when it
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

        /// <summary>Every row asked to follow the list again.</summary>
        public List<string> Followed { get; } = [];

        public Task<DevToolActionResult> FollowListAsync(string key, CancellationToken ct = default)
        {
            Followed.Add(key);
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

        public Task<DevToolLastRun?> ReadLastRunAsync(CancellationToken ct = default) =>
            Task.FromResult(SavedRuns.LastOrDefault());

        public Task SaveLastRunAsync(DevToolLastRun run, CancellationToken ct = default)
        {
            SavedRuns.Add(run);
            return Task.CompletedTask;
        }

        private Task<DevToolActionResult> Answer() => Task.FromResult(
            Succeeds ? DevToolActionResult.Ok("Done.", Commands) : DevToolActionResult.Failed(RefusalMessage, Commands));
    }
}
