using Backlog.SharedKernel.C4;
using Backlog.UI.Components.Diagrams;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The context map drawn from the C4 workspace (devbook contract 39): a context is the
/// element its <c>context.md</c> names in <c>c4</c>, its subdomain class the element's
/// tag, and its lines the workspace's relationships between those elements, each
/// keeping the DDD pattern its description opens with.
/// </summary>
public sealed class ContextMapWorkspaceTests
{
    /// <summary>Contexts as modules of one container, and a service of its own, with
    /// the relationships between them written the way the migration writes them, plus
    /// a component that is no context and a relationship inside one context.</summary>
    internal const string Workspace = """
        workspace "Backlog" {
            !identifiers hierarchical
            model {
                backlog = softwareSystem "Backlog" {
                    desktop = container "Desktop App" {
                        inbox = component "Inbox" "Triage of arriving items." "" "Core"
                        work = component "Work" "Tasks and plans." "" "Core"
                        sessions = component "Sessions" "The record of coding sessions." "" "Supporting"
                        devPc = component "Dev PC Management" "The tools on this PC." "" "Generic"
                        shell = component "Shell" "Hosts the panes."
                        workStore = component "Work Store" "The task table." "" "Core"
                    }
                    cloud = container "Sync Service" "Device sync." "" "Supporting"
                }
                backlog.desktop.inbox -> backlog.desktop.work "Customer/Supplier: routes a triaged item to the backlog"
                backlog.desktop.work -> backlog.desktop.inbox "Reads the item an entry came from"
                backlog.desktop.sessions -> backlog.desktop.work "ACL: reads the entry a session ran"
                backlog.desktop.devPc -> backlog.desktop.sessions "Conformist: writes the hooks; not built"
                backlog.desktop.shell -> backlog.desktop.work "Offers the pane"
                backlog.cloud -> backlog.desktop.inbox "OHS + Published Language: hands over synced captures"
                backlog.desktop.work -> backlog.desktop.workStore "Reads and writes"
            }
        }
        """;

    internal static readonly ContextMapSource[] Sources =
    [
        new("inbox", "Inbox", null, ".devbook/domain/inbox/context.md"),
        new("work", "Work", WorkDependencies, ".devbook/domain/work/dependencies.md"),
        new("sessions", "Sessions", null, ".devbook/domain/sessions/context.md"),
        new("dev-pc-management", "Dev PC Management", null, ".devbook/domain/dev-pc-management/context.md"),
        new("sync", "Sync", null, ".devbook/domain/sync/context.md"),
        new("brain", "Brain", null, ".devbook/domain/brain/context.md"),
    ];

    internal static readonly ContextMapElement[] Elements =
    [
        new("inbox", "backlog.desktop.inbox"),
        new("work", "backlog.desktop.work"),
        new("sessions", "backlog.desktop.sessions"),
        new("dev-pc-management", "backlog.desktop.devPc"),
        new("sync", "backlog.cloud"),
    ];

    private const string WorkDependencies = """
        # Dependencies

        ## Inbound dependents

        | Consumer (context/module) | DDD pattern | What it relies on |
        |---|---|---|
        | [Sessions](../sessions/context.md) | ACL | A session names the entry it ran by id. |
        """;

    private static ContextMap Read() => ContextMaps.FromWorkspace(C4DslReader.Read(Workspace), Elements, Sources);

    [Fact]
    public void A_context_is_the_element_its_context_names_classed_by_its_tag()
    {
        var map = Read();

        Assert.Equal(["inbox", "work", "sessions", "dev-pc-management", "sync", "brain"], map.Contexts.Select(c => c.Slug));
        Assert.Equal(["core", "core", "supporting", "generic", "supporting", "supporting"], map.Contexts.Select(c => c.Kind));
        Assert.Equal("Work", map.Context("work")!.Name);
        Assert.Equal("Tasks and plans.", map.Context("work")!.Why);
        Assert.True(map.Context("sync")!.Named);

        // Brain names no element: it is listed, unclassed, with no line.
        var brain = map.Context("brain")!;
        Assert.False(brain.Named);
        Assert.Equal(0, map.LinesTouching("brain"));
    }

    [Fact]
    public void A_line_is_a_relationship_between_two_contexts_with_its_pattern()
    {
        var map = Read();

        // Shell is no context and Work Store sits beside Work, not in it: neither draws a line.
        Assert.Equal(4, map.Lines.Count);

        var inbox = map.Lines.Single(l => l.Touches("inbox") && l.Touches("work"));
        Assert.True(inbox.BothWays);
        Assert.True(inbox.Built);
        Assert.Equal("Customer/Supplier", inbox.Pattern);
        Assert.Equal("Inbox and Work (Customer/Supplier): routes a triaged item to the backlog", map.Describe(inbox));

        var devPc = map.Lines.Single(l => l.From == "dev-pc-management");
        Assert.False(devPc.Built);
        Assert.Equal("Conformist", devPc.Pattern);

        var sync = map.Lines.Single(l => l.From == "sync");
        Assert.Equal("inbox", sync.To);
        Assert.Equal("OHS + Published Language", sync.Pattern);
        Assert.Equal("hands over synced captures", sync.Wording);
    }

    [Fact]
    public void A_dependency_tables_reason_words_the_line_before_the_description()
    {
        var sessions = Read().Lines.Single(l => l.From == "sessions");

        Assert.Equal("ACL", sessions.Pattern);
        Assert.Equal("A session names the entry it ran by id.", sessions.Wording);
    }

    [Fact]
    public void An_endpoint_inside_a_contexts_element_is_that_context()
    {
        const string nested = """
            workspace {
                !identifiers hierarchical
                model {
                    s = softwareSystem "S" {
                        orders = container "Orders" "" "" "Core" {
                            api = component "Orders API"
                        }
                        billing = container "Billing" "" "" "Generic"
                    }
                    s.orders.api -> s.billing "Partnership: settles an order"
                }
            }
            """;

        var map = ContextMaps.FromWorkspace(
            C4DslReader.Read(nested),
            [new("orders", "s.orders"), new("billing", "s.billing")],
            [new("orders", "Orders", null, string.Empty), new("billing", "Billing", null, string.Empty)]);

        var line = Assert.Single(map.Lines);
        Assert.Equal(("orders", "billing", "Partnership"), (line.From, line.To, line.Pattern));
    }

    /// <summary>A context naming two elements owns the relationships of both; a pair
    /// whose directions name different patterns keeps both; only a description that
    /// ends on "not built" dashes the line, and the wording drops that ending.</summary>
    [Fact]
    public void Several_elements_two_patterns_and_a_not_built_ending()
    {
        const string dsl = """
            workspace {
                !identifiers hierarchical
                model {
                    s = softwareSystem "S" {
                        a = container "Orders" "" "" "Core"
                        a2 = container "Orders Store"
                        b = container "Billing" "" "" "Supporting"
                        c = container "Ledger" "" "" "Generic"
                    }
                    s.a2 -> s.b "ACL: reads the invoice"
                    s.b -> s.a "Customer/Supplier: settles an order"
                    s.c -> s.b "Conformist: posts entries (not built yet)"
                    s.c -> s.a "Mentions what is not built elsewhere"
                }
            }
            """;

        var map = ContextMaps.FromWorkspace(
            C4DslReader.Read(dsl),
            [new("orders", "s.a"), new("orders", "s.a2"), new("billing", "s.b"), new("ledger", "s.c")],
            [new("orders", "Orders", null, string.Empty), new("billing", "Billing", null, string.Empty), new("ledger", "Ledger", null, string.Empty)]);

        var orders = map.Lines.Single(l => l.Touches("orders") && l.Touches("billing"));
        Assert.True(orders.BothWays);
        Assert.Equal("ACL · Customer/Supplier", orders.Pattern);

        var ledger = map.Lines.Single(l => l.Touches("ledger") && l.Touches("billing"));
        Assert.False(ledger.Built);
        Assert.Equal("posts entries", ledger.Wording);
        Assert.True(map.Lines.Single(l => l.Touches("ledger") && l.Touches("orders")).Built);
    }

    [Theory]
    [InlineData("ACL: reads the total", "ACL", "reads the total")]
    [InlineData("Customer-Supplier: files a task", "Customer/Supplier", "files a task")]
    [InlineData("Shared Kernel: the id types", "Shared Kernel", "the id types")]
    [InlineData("Reads and writes: the store", "", "Reads and writes: the store")]
    [InlineData("Offers the pane", "", "Offers the pane")]
    [InlineData("Open Host Service: the feed", "OHS", "the feed")]
    public void A_pattern_is_read_only_from_a_known_name_before_the_first_colon(string description, string pattern, string rest)
    {
        Assert.Equal((pattern, rest), ContextMaps.SplitPattern(description));
    }

    [Fact]
    public void A_context_map_still_beside_the_workspace_gives_its_languages_and_rules_and_nothing_else()
    {
        var map = ContextMaps.FromWorkspace(C4DslReader.Read(Workspace), Elements, Sources, ContextMapTests.Map);

        Assert.Equal(6, map.Contexts.Count);
        Assert.DoesNotContain(map.Contexts, c => c.Name == "Roadmap Planning");
        Assert.Equal(4, map.Lines.Count);
        Assert.Equal("Backlog", map.Title);
        Assert.NotEmpty(map.Rules);
    }

    private const string Concepts = """
        # 08. Cross-cutting Concepts

        ```meta
        type: chapter
        ```

        ## Storage and Sync

        Everything is a file.

        ## Published languages

        ```meta
        related: [.devbook/architecture/05-building-block-view.md]
        ```

        | Contract owner | Published language / contract | Used by |
        |---|---|---|
        | Inbox | `.devbook/domain/inbox/domain.md#itemtriaged` | Work |

        ## Strategic rules

        ```meta
        related: [.devbook/architecture/05-building-block-view.md]
        ```

        - Only the owning context defines a published language. Consumers conform to it.
        - `Work` and `Brain` are a deliberate `Partnership`.
        """;

    [Fact]
    public void Once_the_context_map_is_gone_the_languages_and_rules_come_from_chapter_8()
    {
        var map = ContextMaps.FromWorkspace(C4DslReader.Read(Workspace), Elements, Sources, contextMap: null, concepts: Concepts);

        Assert.Equal(4, map.Lines.Count);
        // Chapter 8's title is the chapter's, not the map's.
        Assert.Equal(string.Empty, map.Title);
        Assert.Equal("Published languages", map.LanguagesTitle);
        var contract = Assert.Single(map.Contracts);
        Assert.Equal("Inbox", contract.Owner);
        Assert.Equal(["Itemtriaged"], contract.Names.Select(n => n.Name), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(".devbook/domain/inbox/domain.md#itemtriaged", contract.Names[0].Reference);
        Assert.Equal(
            ["Only the owning context defines a published language", "`Work` and `Brain` are a deliberate `Partnership`"],
            map.RuleCards.Select(r => r.Title));
        Assert.DoesNotContain("meta", map.Languages + map.Rules, StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_map_still_beside_the_workspace_wins_over_chapter_8()
    {
        var map = ContextMaps.FromWorkspace(C4DslReader.Read(Workspace), Elements, Sources, ContextMapTests.Map, Concepts);

        Assert.Equal("Backlog", map.Title);
        Assert.DoesNotContain("Partnership", map.Rules, StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_whose_element_is_a_composition_is_listed_as_one_with_its_lines()
    {
        const string composed = """
            workspace {
                !identifiers hierarchical
                model {
                    s = softwareSystem "S" {
                        d = container "Desktop" {
                            work = component "Work" "Tasks and plans." "" "Core"
                            events = component "Events" "Decided events." "" "Supporting"
                            calendar = component "Calendar" "Lays layers out on days." "" "Composition"
                        }
                    }
                    s.d.calendar -> s.d.work "Customer/Supplier: hosts the Tasks layer"
                    s.d.calendar -> s.d.events "Customer/Supplier: reads the Events layer"
                    s.d.events -> s.d.work "Reads the task an event names"
                }
            }
            """;
        ContextMapSource[] sources =
        [
            new("work", "Work", null, ".devbook/domain/work/context.md"),
            new("events", "Events", null, ".devbook/domain/events/context.md"),
            new("calendar", "Calendar", null, ".devbook/domain/calendar/context.md"),
        ];
        ContextMapElement[] elements = [new("work", "s.d.work"), new("events", "s.d.events"), new("calendar", "s.d.calendar")];

        var map = ContextMaps.FromWorkspace(C4DslReader.Read(composed), elements, sources);

        // A composition reads contracts and owns no state: it is drawn, with its
        // lines, but is no context and no part of the product (local ADR 0085 §2).
        Assert.Equal(["work", "events", "calendar"], map.Contexts.Select(c => c.Slug));
        var calendar = map.Context("calendar")!;
        Assert.Equal(("composition", true, true), (calendar.Kind, calendar.IsComposition, calendar.Named));
        Assert.Equal("Lays layers out on days.", calendar.Why);
        Assert.Equal(2, map.LinesTouching("calendar"));
        Assert.Equal(3, map.Lines.Count);
        Assert.Equal(2, map.PartCount);
    }

    [Fact]
    public void Map_draws_the_workspace_with_the_pattern_in_the_tooltip_and_not_on_the_canvas()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<ContextMapDiagram>(p => p
            .Add(v => v.Map, Read())
            .Add(v => v.OnOpen, _ => { }));

        Assert.Equal(6, view.FindAll("[data-testid='context-map-card']").Count);
        Assert.Equal("generic", view.Find("[data-testid='context-map-card'][data-context='dev-pc-management'] [data-testid='context-map-card-kind']").TextContent);
        Assert.Equal("Work, core, 2 lines", view.Find("[data-testid='context-map-card'][data-context='work']").GetAttribute("aria-label"));

        var lines = view.FindAll("[data-testid='context-map-line']");
        Assert.Equal(4, lines.Count);
        var devPc = view.Find("[data-testid='context-map-line'][data-from='dev-pc-management']");
        Assert.Equal("Conformist", devPc.GetAttribute("data-pattern"));
        Assert.Contains("context-map__line--not-built", devPc.ClassName);
        Assert.Equal("Dev PC Management to Sessions (Conformist) (not built yet): writes the hooks", devPc.GetAttribute("aria-label"));
        Assert.Contains("context-map__line--core", view.Find("[data-testid='context-map-line'][data-from='inbox']").ClassName);

        // The pattern is named in the tooltip; the canvas draws no label for it.
        var canvas = view.Find("[data-testid='context-map-canvas']");
        Assert.Empty(canvas.QuerySelectorAll("text"));
    }
}
