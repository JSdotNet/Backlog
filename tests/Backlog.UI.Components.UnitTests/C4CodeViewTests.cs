namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The Code level of the C4 zoom tab, as the design's Code screen draws it: a class box
/// per type with its stereotype, name and members, the lens switch, the aggregate tabs,
/// the Names / Public / All detail, the uses as arrows laid out by
/// <see cref="C4LayoutEngine"/> and the rest as a badge, − / Fit / + over them, and the type
/// panel — its files, Open in editor, the reference it is held to, the decision records
/// linked to the component, and its technical debt, else the component's.
/// </summary>
public sealed class C4CodeViewTests : IDisposable
{
    private readonly BunitContext _context = new();

    public C4CodeViewTests() => _context.JSInterop.Mode = JSRuntimeMode.Loose;

    public void Dispose() => _context.Dispose();

    internal const string Refresher = "Shop.Data.Refresher";
    internal const string Builder = "Shop.Data.Builder";
    internal const string Database = "Shop.Data.Database";

    /// <summary>Three types: a refresher that names a builder, and a database that
    /// inherits the builder — one solid arrow and one dashed.</summary>
    internal static readonly C4CodeLevel Level = new(
        "Devbook",
        ["src/Data"],
        [
            new(Refresher, "Refresher", "sealed class", "«sealed class» : IDisposable",
                ["src/Data/Refresher.cs"],
                ["+ Request(string root) : void", "+ Dispose() : void"],
                ["+ Request(string root) : void", "+ Dispose() : void", "- _gate : SemaphoreSlim"]),
            new(Builder, "Builder", "static class", "«static class»",
                ["src/Data/Builder.cs"],
                ["+ Build(string root) : bool"],
                ["+ Build(string root) : bool"]),
            new(Database, "Database", "sealed partial class", "«sealed partial class» : Builder",
                ["src/Data/Database.cs", "src/Data/Database.Retrieval.cs"],
                [],
                ["~ Open(string path) : Database"])
        ],
        [
            new(Refresher, Builder, C4CodeUseKind.References),
            new(Database, Builder, C4CodeUseKind.Inherits)
        ],
        [
            new("0004", "Knowledge index is a generated database", ".devbook/arc42/adr/0004-knowledge-index.md")
        ]);

    private IRenderedComponent<C4CodeView> Render(
        C4CodeLevel? level,
        Func<string, Task<string?>>? open = null,
        Func<C4CodeRecord, Task>? openRecord = null,
        Action? zoomOut = null) =>
        _context.Render<C4CodeView>(parameters =>
        {
            parameters.Add(view => view.Level, level).Add(view => view.Component, "Devbook");
            if (open is not null) parameters.Add(view => view.OpenInEditor, open);
            if (openRecord is not null) parameters.Add(view => view.OpenRecord, openRecord);
            if (zoomOut is not null) parameters.Add(view => view.OnZoomOut, EventCallback.Factory.Create(this, zoomOut));
        });

    private static AngleSharp.Dom.IElement Box(IRenderedComponent<C4CodeView> view, string id) =>
        view.FindAll("[data-testid='c4-code-type']").Single(box => box.GetAttribute("data-type-id") == id);

    private static IReadOnlyList<string> Members(IRenderedComponent<C4CodeView> view, string id) =>
        [.. Box(view, id).QuerySelectorAll("[data-testid='c4-code-member']").Select(member => member.TextContent)];

    [Fact]
    public void Each_type_is_a_box_with_its_stereotype_name_and_public_members()
    {
        var view = Render(Level);

        Assert.Equal(3, view.FindAll("[data-testid='c4-code-type']").Count);

        var refresher = Box(view, Refresher);
        Assert.Equal("«sealed class» : IDisposable", refresher.QuerySelector("[data-testid='c4-code-stereotype']")!.TextContent);
        Assert.Equal("Refresher", refresher.QuerySelector("[data-testid='c4-code-name']")!.TextContent);
        Assert.Equal(["+ Request(string root) : void", "+ Dispose() : void"], Members(view, Refresher));
        Assert.Contains("Generated from", view.Find("[data-testid='c4-code-source']").TextContent, StringComparison.Ordinal);
        Assert.Contains("src/Data", view.Find("[data-testid='c4-code-source']").TextContent, StringComparison.Ordinal);
        Assert.Contains("3 types", view.Find("[data-testid='c4-code-source']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void All_shows_every_member_and_Public_goes_back()
    {
        var view = Render(Level);
        Assert.Equal("true", view.Find("[data-testid='c4-code-detail-public']").GetAttribute("aria-checked"));
        Assert.Empty(Members(view, Database));

        view.Find("[data-testid='c4-code-detail-all']").Click();

        Assert.Equal(C4CodeDetail.All, view.Instance.Detail);
        Assert.Equal("true", view.Find("[data-testid='c4-code-detail-all']").GetAttribute("aria-checked"));
        Assert.Contains("- _gate : SemaphoreSlim", Members(view, Refresher));
        Assert.Equal(["~ Open(string path) : Database"], Members(view, Database));

        view.Find("[data-testid='c4-code-detail-public']").Click();

        Assert.Equal(C4CodeDetail.Public, view.Instance.Detail);
        Assert.DoesNotContain("- _gate : SemaphoreSlim", Members(view, Refresher));
    }

    [Fact]
    public void Names_draws_each_box_by_its_header_alone()
    {
        var view = Render(Level);

        view.Find("[data-testid='c4-code-detail-names']").Click();

        Assert.Equal(C4CodeDetail.Names, view.Instance.Detail);
        Assert.Empty(view.FindAll("[data-testid='c4-code-member']"));
        Assert.Equal("Refresher", Box(view, Refresher).QuerySelector("[data-testid='c4-code-name']")!.TextContent);
    }

    /// <summary>Everything is the level as it was drawn before the lenses: every use
    /// an arrow.</summary>
    [Fact]
    public void Uses_are_arrows_solid_for_a_reference_and_dashed_for_inheritance()
    {
        var view = Render(Level);
        view.Find("[data-testid='c4-code-lens-everything']").Click();

        var uses = view.FindAll("[data-testid='c4-code-use']");
        Assert.Equal(2, uses.Count);
        Assert.All(uses, use =>
        {
            Assert.False(string.IsNullOrWhiteSpace(use.GetAttribute("d")));
            Assert.StartsWith("url(#", use.GetAttribute("marker-end"), StringComparison.Ordinal);
        });

        var inherits = uses.Single(use => use.GetAttribute("data-from") == Database);
        Assert.Contains("c4-code__use--inherits", inherits.ClassList);
        Assert.DoesNotContain("c4-code__use--inherits", uses.Single(use => use.GetAttribute("data-from") == Refresher).ClassList);
        Assert.Contains(">inherits</text>", view.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_panel_follows_the_picked_type_with_its_files_and_the_components_decisions()
    {
        var view = Render(Level);

        // The first type until one is picked.
        Assert.Equal("Refresher", view.Find("[data-testid='c4-code-panel-name']").TextContent);
        Assert.Equal("true", Box(view, Refresher).GetAttribute("aria-pressed"));

        Box(view, Database).Click();

        Assert.Equal("Database", view.Find("[data-testid='c4-code-panel-name']").TextContent);
        Assert.Equal("true", Box(view, Database).GetAttribute("aria-pressed"));
        Assert.Equal("false", Box(view, Refresher).GetAttribute("aria-pressed"));
        Assert.Equal(
            ["src/Data/Database.cs", "src/Data/Database.Retrieval.cs"],
            view.FindAll("[data-testid='c4-code-path']").Select(path => path.TextContent));
        Assert.Contains("Code · sealed partial class", view.Find("[data-testid='c4-code-panel']").TextContent, StringComparison.Ordinal);

        var decisions = view.Find("[data-testid='c4-code-decisions']");
        Assert.Contains("Decisions it implements · 1", decisions.TextContent, StringComparison.Ordinal);
        Assert.Contains("0004", decisions.TextContent, StringComparison.Ordinal);
        Assert.Contains("Knowledge index is a generated database", decisions.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_in_editor_opens_the_types_first_file_and_says_why_when_it_could_not()
    {
        var opened = new List<string>();
        var view = Render(Level, open: path =>
        {
            opened.Add(path);
            return Task.FromResult<string?>("VS Code is not installed.");
        });

        Box(view, Builder).Click();
        await view.Find("[data-testid='c4-code-open']").ClickAsync(new());

        Assert.Equal(["src/Data/Builder.cs"], opened);
        Assert.Equal("VS Code is not installed.", view.Find("[data-testid='c4-code-open-error']").TextContent.Trim());

        // Picking another type clears what the last open said.
        Box(view, Refresher).Click();
        Assert.Empty(view.FindAll("[data-testid='c4-code-open-error']"));
    }

    [Fact]
    public void With_nothing_to_open_files_with_there_is_no_open_in_editor()
    {
        var view = Render(Level);

        Assert.Empty(view.FindAll("[data-testid='c4-code-open']"));
        Assert.Equal("SPAN", view.Find("[data-testid='c4-code-decision']").TagName);
    }

    [Fact]
    public async Task A_decision_opens_its_record()
    {
        var opened = new List<string>();
        var view = Render(Level, openRecord: record =>
        {
            opened.Add(record.Path);
            return Task.CompletedTask;
        });

        await view.Find("[data-testid='c4-code-decision']").ClickAsync(new());

        Assert.Equal([".devbook/arc42/adr/0004-knowledge-index.md"], opened);
    }

    /// <summary>The level of <see cref="Level"/> with debt: TDR 0001 names the
    /// Refresher, TDR 0002 is the component's alone; and the Builder held to a
    /// reference.</summary>
    internal static readonly C4CodeLevel LevelWithDebt = Level with
    {
        Debt =
        [
            new("0001", "Refresher polls the folder", ".devbook/arc42/tdr/0001-refresher-polls.md"),
            new("0002", "The panels share one cache", ".devbook/arc42/tdr/0002-one-cache.md")
        ],
        Types =
        [
            Level.Types[0] with { Debt = [new("0001", "Refresher polls the folder", ".devbook/arc42/tdr/0001-refresher-polls.md")] },
            Level.Types[1] with { Reference = new C4CodeReference("tools/build.mjs", "BuilderParityTests") },
            Level.Types[2]
        ]
    };

    private static IReadOnlyList<string> DebtNumbers(IRenderedComponent<C4CodeView> view) =>
        [.. view.FindAll("[data-testid='c4-code-debt-record'] .c4-code__record-number").Select(number => number.TextContent)];

    [Fact]
    public void Technical_debt_lists_what_names_the_type_and_falls_back_to_the_components()
    {
        var view = Render(LevelWithDebt);

        // The Refresher is named by TDR 0001: its own debt, no fallback.
        Assert.Contains("Technical debt", view.Find("[data-testid='c4-code-debt']").TextContent, StringComparison.Ordinal);
        Assert.Equal(["0001"], DebtNumbers(view));
        Assert.Empty(view.FindAll("[data-testid='c4-code-debt-fallback']"));

        // Nothing names the Builder: the component's debt, said to be the component's.
        Box(view, Builder).Click();
        Assert.Equal(
            "No TDR names Builder. Its component, Devbook, carries 2 TDRs:",
            view.Find("[data-testid='c4-code-debt-fallback']").TextContent.Trim());
        Assert.Equal(["0001", "0002"], DebtNumbers(view));
    }

    [Fact]
    public void Without_any_debt_the_panel_says_neither_the_type_nor_the_component_carries_any()
    {
        var view = Render(Level);

        Assert.Contains("No TDR names Refresher or Devbook.", view.Find("[data-testid='c4-code-debt']").TextContent, StringComparison.Ordinal);
        Assert.Empty(view.FindAll("[data-testid='c4-code-debt-record']"));
    }

    [Fact]
    public async Task A_debt_record_opens_its_record()
    {
        var opened = new List<string>();
        var view = Render(LevelWithDebt, openRecord: record =>
        {
            opened.Add(record.Path);
            return Task.CompletedTask;
        });

        await view.Find("[data-testid='c4-code-debt-record']").ClickAsync(new());

        Assert.Equal([".devbook/arc42/tdr/0001-refresher-polls.md"], opened);
    }

    [Fact]
    public void Held_to_a_reference_shows_for_a_type_that_has_one_and_only_then()
    {
        var view = Render(LevelWithDebt);
        Assert.Empty(view.FindAll("[data-testid='c4-code-reference']"));

        Box(view, Builder).Click();

        var reference = view.Find("[data-testid='c4-code-reference']");
        Assert.Contains("Held to a reference", reference.TextContent, StringComparison.Ordinal);
        Assert.Contains("tools/build.mjs, compared with it in BuilderParityTests.", reference.TextContent, StringComparison.Ordinal);

        // In the design's order: the reference, then the decisions, then the debt.
        var sections = view.FindAll("[data-testid='c4-code-panel'] > section").Select(section => section.GetAttribute("data-testid"));
        Assert.Equal(["c4-code-reference", "c4-code-decisions", "c4-code-debt"], sections);
    }

    [Fact]
    public void Minus_fit_and_plus_size_the_class_boxes()
    {
        var view = Render(Level);
        string Scale() => view.Find(".c4-code__canvas").GetAttribute("data-scale")!;

        Assert.Equal("100", Scale());
        Assert.DoesNotContain("zoom:", view.Find(".c4-code__canvas").GetAttribute("style"), StringComparison.Ordinal);

        view.Find("[data-testid='c4-code-scale-in']").Click();
        Assert.Equal("125", Scale());
        Assert.Contains("zoom: 1.25", view.Find(".c4-code__canvas").GetAttribute("style"), StringComparison.Ordinal);

        for (var press = 0; press < 5; press++) view.Find("[data-testid='c4-code-scale-out']").Click();
        Assert.Equal("10", Scale());
        Assert.True(view.Find("[data-testid='c4-code-scale-out']").HasAttribute("disabled"));

        // Fit asks the viewer what fits the frame; with none to measure, the own size.
        view.Find("[data-testid='c4-code-scale-fit']").Click();
        Assert.Equal("100", Scale());
    }

    /// <summary>Another component's level opens at its own size, as a new view does;
    /// the same component read again keeps the size the reader chose.</summary>
    [Fact]
    public void Another_components_level_opens_at_its_own_size()
    {
        var view = Render(Level);
        string Scale() => view.Find(".c4-code__canvas").GetAttribute("data-scale")!;

        view.Find("[data-testid='c4-code-scale-in']").Click();
        Assert.Equal("125", Scale());

        view.Render(parameters => parameters.Add(c => c.Level, Level with { }));
        Assert.Equal("125", Scale());

        view.Render(parameters => parameters.Add(c => c.Level, Level with { Component = "Tasks" }));
        Assert.Equal("100", Scale());
    }

    [Fact]
    public void Backspace_on_the_picture_asks_to_zoom_out()
    {
        var zoomedOut = 0;
        var view = Render(Level, zoomOut: () => zoomedOut++);

        view.Find("[data-testid='c4-code']").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal(0, zoomedOut);

        view.Find("[data-testid='c4-code']").KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        Assert.Equal(1, zoomedOut);
    }

    private static C4CodeLevel Shop => C4CodeLensTests.Shop;

    private const string Order = "Shop.Orders.Order";
    private const string Customer = "Shop.Customers.Customer";
    private const string Money = "Shop.Kernel.Money";

    private static IReadOnlyList<string> TabTitles(IRenderedComponent<C4CodeView> view) =>
        [.. view.FindAll("[data-testid='c4-code-tab']").Select(Shown)];

    /// <summary>What a tab shows: its short title where it carries a full one for
    /// screen readers, else its text.</summary>
    private static string Shown(AngleSharp.Dom.IElement tab) =>
        (tab.QuerySelector("[aria-hidden='true']") ?? tab).TextContent.Trim();

    private static void OpenTab(IRenderedComponent<C4CodeView> view, string title) =>
        view.FindAll("[data-testid='c4-code-tab']").Single(tab => Shown(tab) == title).Click();

    [Fact]
    public void A_level_that_marks_a_domain_model_opens_on_the_domain_lens()
    {
        var view = Render(Shop);

        Assert.Equal(C4CodeLensKind.Domain, view.Instance.Lens);
        Assert.Equal("true", view.Find("[data-testid='c4-code-lens-domain']").GetAttribute("aria-checked"));
    }

    /// <summary>With no marker there is no Domain to offer: the level opens on
    /// Application, and Everything is never where it opens.</summary>
    [Fact]
    public void A_level_with_no_domain_marker_opens_on_the_application_lens_and_offers_no_domain()
    {
        var view = Render(Level);

        Assert.Equal(C4CodeLensKind.Application, view.Instance.Lens);
        Assert.Empty(view.FindAll("[data-testid='c4-code-lens-domain']"));
        Assert.Equal("true", view.Find("[data-testid='c4-code-lens-application']").GetAttribute("aria-checked"));
        Assert.Empty(view.FindAll("[data-testid='c4-code-tabs']"));
    }

    [Fact]
    public void The_domain_lens_has_a_tab_per_root_then_shared_then_unowned()
    {
        var view = Render(Shop);

        Assert.Equal("tablist", view.Find("[data-testid='c4-code-tabs']").GetAttribute("role"));
        Assert.Equal(["Order", "Customer", "Shared", "Unowned"], TabTitles(view));
        Assert.Equal("root:" + Order, view.Instance.TabId);

        OpenTab(view, "Shared");

        Assert.Equal("shared", view.Instance.TabId);
        Assert.Equal([Money], view.FindAll("[data-testid='c4-code-type']").Select(box => box.GetAttribute("data-type-id")));
    }

    /// <summary>A root another aggregate holds is drawn there by its name alone.</summary>
    [Fact]
    public void Another_root_is_a_stub_drawn_by_name()
    {
        var view = Render(Shop);

        var customer = Box(view, Customer);
        Assert.Equal("true", customer.GetAttribute("data-stub"));
        Assert.Contains("c4-code__type--stub", customer.ClassList);
        Assert.Null(customer.QuerySelector("[data-testid='c4-code-stereotype']"));
        Assert.Empty(customer.QuerySelectorAll("[data-testid='c4-code-member']"));
        Assert.Contains("drawn in full in its own tab", customer.GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_badge_counts_the_uses_not_drawn_and_names_them()
    {
        var view = Render(Shop);

        var badge = Box(view, Order).QuerySelector("[data-testid='c4-code-badge']")!;
        Assert.Equal("2", badge.TextContent.Trim());
        Assert.Equal("Also uses 2 types: Status, Clock", badge.GetAttribute("aria-label"));
        Assert.Equal("img", badge.GetAttribute("role"));
        Assert.Contains("Also uses 2 types: Status, Clock", Box(view, Order).GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    /// <summary>A badged box carries the modifier that keeps its header lines clear
    /// of the badge's corner; a box with no badge does not.</summary>
    [Fact]
    public void A_badged_box_reserves_the_corner_its_badge_sits_in()
    {
        var view = Render(Shop);

        Assert.Contains("c4-code__type--badged", Box(view, Order).ClassList);
        Assert.DoesNotContain("c4-code__type--badged", Box(view, Customer).ClassList);
        Assert.Empty(Box(view, Customer).QuerySelectorAll("[data-testid='c4-code-badge']"));
    }

    [Fact]
    public void A_host_can_open_the_level_at_another_detail_and_the_reader_still_chooses()
    {
        var view = _context.Render<C4CodeView>(parameters => parameters
            .Add(c => c.Level, Shop)
            .Add(c => c.InitialDetail, C4CodeDetail.Names));

        Assert.Equal(C4CodeDetail.Names, view.Instance.Detail);
        Assert.Equal("true", view.Find("[data-testid='c4-code-detail-names']").GetAttribute("aria-checked"));
        Assert.Empty(view.FindAll("[data-testid='c4-code-member']"));

        view.Find("[data-testid='c4-code-detail-public']").Click();

        Assert.Equal(C4CodeDetail.Public, view.Instance.Detail);
    }

    /// <summary>Only the open tab's panel is shown; the closed ones carry hidden, which
    /// the stylesheet keeps over the panel's own display.</summary>
    [Fact]
    public void Only_the_open_tabs_panel_is_shown()
    {
        var view = Render(Shop);

        var panels = view.FindAll("[role='tabpanel'].c4-code__tab");
        Assert.Equal(4, panels.Count);
        Assert.Single(panels, panel => !panel.HasAttribute("hidden"));
        Assert.Single(view.FindAll("[data-testid='c4-code-frame']"));
    }

    private static string Rule(string selector)
    {
        // Asserted against the stylesheet: bUnit brings no layout engine to see what
        // the cascade did with the markup.
        var css = File.ReadAllText(RepositoryRoot.File(
            "src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");
        var start = css.IndexOf("\n" + selector + " {", StringComparison.Ordinal);
        Assert.True(start >= 0, $"components.css has no rule for {selector}.");
        return css[start..css.IndexOf('}', start)];
    }

    [Fact]
    public void A_closed_tabs_panel_stays_hidden_over_its_own_display()
    {
        Assert.Matches(@"display:\s*flex", Rule(".c4-code__tab"));
        Assert.Matches(@"display:\s*none", Rule(".c4-code__tab[hidden]"));
    }

    /// <summary>On the surface the open tab's panel takes the stage's height, so the
    /// frame inside it fills the stage as it does with no tabs.</summary>
    [Fact]
    public void On_the_surface_the_open_tabs_panel_fills_the_stage()
    {
        var rule = Rule(".c4-zoom-explorer--surface .c4-code__tab");
        Assert.Matches(@"flex:\s*1 1 auto", rule);
        Assert.Matches(@"min-height:\s*0", rule);
    }

    [Fact]
    public void A_badged_boxs_header_lines_keep_clear_of_the_badge()
    {
        Assert.Matches(@"padding-right:\s*\S+", Rule(".c4-code__type--badged > .c4-code__stereotype,\n.c4-code__type--badged > .c4-code__name"));
    }

    [Fact]
    public void The_detail_survives_a_switch_of_tab_and_of_lens()
    {
        var view = Render(Shop);

        view.Find("[data-testid='c4-code-detail-all']").Click();
        OpenTab(view, "Customer");

        Assert.Equal(C4CodeDetail.All, view.Instance.Detail);
        Assert.Equal("root:" + Customer, view.Instance.TabId);
        Assert.Contains("- _x : int", Members(view, Customer));

        view.Find("[data-testid='c4-code-lens-application']").Click();

        Assert.Equal(C4CodeDetail.All, view.Instance.Detail);
        Assert.Equal("true", view.Find("[data-testid='c4-code-detail-all']").GetAttribute("aria-checked"));
    }

    /// <summary>A tab per namespace, titled by what it adds to the namespace the
    /// component shares, the full namespace its tooltip and what a screen reader
    /// hears.</summary>
    [Fact]
    public void The_application_lens_has_a_tab_per_namespace()
    {
        var view = Render(Shop);

        view.Find("[data-testid='c4-code-lens-application']").Click();

        Assert.Equal(C4CodeLensKind.Application, view.Instance.Lens);
        Assert.Equal("ns:Shop.Application", view.Instance.TabId);
        var tabs = view.FindAll("[data-testid='c4-code-tab']");
        Assert.Equal(["Application", "Infrastructure"], tabs.Select(tab => tab.QuerySelector("[aria-hidden='true']")!.TextContent));
        Assert.Equal(["Shop.Application", "Shop.Infrastructure"], tabs.Select(tab => tab.QuerySelector(".sr-only")!.TextContent));
        Assert.Equal("Shop.Application", tabs[0].QuerySelector("[title]")!.GetAttribute("title"));

        OpenTab(view, "Infrastructure");

        Assert.Equal("ns:Shop.Infrastructure", view.Instance.TabId);
        Assert.Equal(["Shop.Infrastructure.Clock"], view.FindAll("[data-testid='c4-code-type']").Select(box => box.GetAttribute("data-type-id")));
    }

    /// <summary>A component of <paramref name="count"/> namespaces, a type each, no
    /// domain marker: the Application lens offers a tab per namespace.</summary>
    private static C4CodeLevel Namespaces(int count) => new(
        "Wide",
        ["src"],
        [.. Enumerable.Range(1, count).Select(index =>
        {
            var name = $"Wide.Area{index:00}";
            return new C4CodeType($"{name}.Type{index:00}", $"Type{index:00}", "class", "«class»", [], [], []) { Namespace = name };
        })],
        [],
        []);

    [Fact]
    public void Eight_tabs_or_fewer_are_a_tab_strip()
    {
        var view = Render(Namespaces(8));

        Assert.Equal(8, view.FindAll("[data-testid='c4-code-tab']").Count);
        Assert.Empty(view.FindAll("[data-testid='c4-code-picker']"));
        Assert.Contains("c4-code__tab-list", view.Find("[data-testid='c4-code-tabs']").ClassList);
        Assert.Equal("Wide.Area01", view.Find("[data-testid='c4-code-tab'] [title]").GetAttribute("title"));
    }

    /// <summary>More than eight tabs would be a strip wider than the view: a picker
    /// labelled by the lens takes its place, each option the full namespace and how
    /// many types it holds.</summary>
    [Fact]
    public void More_than_eight_tabs_are_a_picker_and_picking_switches_the_picture()
    {
        var view = Render(Namespaces(9));

        Assert.Empty(view.FindAll("[data-testid='c4-code-tabs']"));
        var picker = view.Find("[data-testid='c4-code-picker']");
        Assert.Contains("Namespace", picker.TextContent, StringComparison.Ordinal);
        var options = picker.QuerySelectorAll("option");
        Assert.Equal(9, options.Length);
        Assert.Equal("Wide.Area01 · 1 type", options[0].TextContent);
        Assert.Equal("ns:Wide.Area01", options[0].GetAttribute("value"));

        picker.QuerySelector("select")!.Change("ns:Wide.Area07");

        Assert.Equal("ns:Wide.Area07", view.Instance.TabId);
        Assert.Equal(["Wide.Area07.Type07"], view.FindAll("[data-testid='c4-code-type']").Select(box => box.GetAttribute("data-type-id")));

        view.Find("[data-testid='c4-code-lens-everything']").Click();
        view.Find("[data-testid='c4-code-lens-application']").Click();

        Assert.Equal("ns:Wide.Area07", view.Instance.TabId);
        Assert.Equal("ns:Wide.Area07", view.Find("[data-testid='c4-code-picker'] select").GetAttribute("value"));
    }

    [Fact]
    public void The_tab_strip_scrolls_inside_itself_and_never_widens_the_stage()
    {
        var list = Rule(".c4-code__tab-list");
        Assert.Matches(@"overflow-x:\s*auto", list);
        Assert.Matches(@"min-width:\s*0", list);
        Assert.Matches(@"min-width:\s*0", Rule(".c4-code__stage"));
        Assert.Matches(@"min-width:\s*0", Rule(".c4-code__body"));
    }

    /// <summary>The type panel is resized only where it folds, on the architecture
    /// surface; off it the level keeps its own two columns.</summary>
    [Fact]
    public void The_type_panel_has_a_separator_only_where_it_folds()
    {
        var plain = Render(Level);
        Assert.Empty(plain.FindAll("[role='separator']"));
        Assert.Single(plain.FindAll(".c4-code__body [data-testid='c4-code-panel']"));

        var surface = _context.Render<C4CodeView>(parameters => parameters
            .Add(view => view.Level, Level)
            .Add(view => view.Component, "Devbook")
            .Add(view => view.Collapsible, true));
        Assert.Equal("Details width", surface.Find("[data-testid='c4-code-split-handle']").GetAttribute("aria-label"));
        Assert.Empty(surface.FindAll(".c4-code__body"));
    }

    /// <summary>Each lens keeps the tab last opened in it: a round trip through
    /// another lens comes back to it.</summary>
    [Fact]
    public void A_lens_round_trip_returns_to_the_tab_opened_in_it()
    {
        var view = Render(Shop);

        OpenTab(view, "Customer");
        view.Find("[data-testid='c4-code-lens-application']").Click();
        OpenTab(view, "Infrastructure");
        view.Find("[data-testid='c4-code-lens-domain']").Click();

        Assert.Equal("root:" + Customer, view.Instance.TabId);

        view.Find("[data-testid='c4-code-lens-application']").Click();

        Assert.Equal("ns:Shop.Infrastructure", view.Instance.TabId);
    }

    /// <summary>A detail change redraws the boxes at another size, so it refits the
    /// picture as a lens or tab change does.</summary>
    [Fact]
    public void A_detail_change_refits_the_picture()
    {
        var view = Render(Shop);
        int Fits() => _context.JSInterop.Invocations.Count(invocation => invocation.Identifier == "backlogPanZoom.fit");
        var before = Fits();

        view.Find("[data-testid='c4-code-detail-names']").Click();

        Assert.True(Fits() > before);
    }

    /// <summary>Everything is asked for, and draws every public type and every use as
    /// an arrow, with no badge.</summary>
    [Fact]
    public void Everything_is_opt_in_and_draws_every_use()
    {
        var view = Render(Shop);
        Assert.NotEqual(C4CodeLensKind.Everything, view.Instance.Lens);

        view.Find("[data-testid='c4-code-lens-everything']").Click();

        Assert.Equal(C4CodeLensKind.Everything, view.Instance.Lens);
        Assert.Empty(view.FindAll("[data-testid='c4-code-badge']"));
        Assert.Contains(view.FindAll("[data-testid='c4-code-use']"), use => use.GetAttribute("data-from") == Order && use.GetAttribute("data-to") == "Shop.Infrastructure.Clock");
    }

    [Fact]
    public void The_panel_follows_the_open_tab()
    {
        var view = Render(Shop);
        Assert.Equal("Order", view.Find("[data-testid='c4-code-panel-name']").TextContent);

        OpenTab(view, "Customer");

        Assert.Equal("Customer", view.Find("[data-testid='c4-code-panel-name']").TextContent);
    }

    [Fact]
    public void While_it_is_read_it_says_so_and_names_the_component()
    {
        var view = Render(null);

        Assert.Contains("Code — Devbook component", view.Find("[data-testid='c4-code-title']").TextContent, StringComparison.Ordinal);
        Assert.Contains("Reading the source", view.Find("[data-testid='c4-code-loading']").TextContent, StringComparison.Ordinal);
        Assert.Empty(view.FindAll("[data-testid='c4-code-type']"));
    }

    [Fact]
    public void A_folder_with_no_types_says_so_rather_than_drawing_nothing()
    {
        var view = Render(new C4CodeLevel("Devbook", ["src/Empty"], [], [], []));

        Assert.Contains("src/Empty", view.Find("[data-testid='c4-code-empty']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_level_that_could_not_be_read_shows_why()
    {
        var view = Render(new C4CodeLevel("Devbook", ["../outside"], [], [], []) { Problem = "'../outside' is not inside the repository." });

        Assert.Contains("not inside the repository", view.Find("[data-testid='c4-code-problem']").TextContent, StringComparison.Ordinal);
    }
}
