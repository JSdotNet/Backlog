using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// A module's screen rules ship with the module.
///
/// <para>Every module's class rules used to live in the desktop head's
/// <c>app.css</c>, so no module UI project carried a stylesheet: a module could
/// not be rendered by another host without copying its CSS, and the one shared
/// file is where the duplicate selectors piled up (issue #759). A module's UI
/// project now keeps its rules in <c>wwwroot/&lt;module&gt;.css</c>, a static web
/// asset served at <c>_content/&lt;project&gt;/&lt;module&gt;.css</c> the way the
/// component library serves <c>components.css</c>, and every host that renders
/// the module links it after the library.</para>
///
/// <para>Capture, Roadmap, Dashboard, DevPc's tools pane, the Inbox pane,
/// Sessions, Devbook with its shared pane chrome, the Brain and the Tasks pane's
/// entry detail are moved. What is left in <c>app.css</c> is the shell's: the
/// layout, header, settings, the repository pages and the Sync footer, and the
/// Tasks pane's list, which has no stylesheet of its own yet.</para>
/// </summary>
public class ModuleStylesheetTests
{
    private const string LibraryStylesheet = "_content/Backlog.UI.Components/components.css";

    private const string DesktopStylesheet = "app.css";

    private const string StorybookHost = "src/Harness/Backlog.UI.Storybook/Components/App.razor";

    private const string App = "src/App/Backlog.Desktop.UI/wwwroot/app.css";

    /// <summary>The narrow window's whole-Devbook scroll (app.css,
    /// <c>@media (max-width: 900px)</c>): the shell's rules, which name the stack
    /// and step past the Technology pane.</summary>
    private const string DevbookScrollBody =
        ".workspace-surface > .devbook-stack > .devbook-stack__body:not(.devbook-stack__body--without-menu):not(:has(.tech-devbook-pane))";

    /// <summary>The section in the body's end pane: the body is the library's
    /// split (DevbookPane.razor), with the menu in its start pane.</summary>
    private const string DevbookScrollSection = DevbookScrollBody + " > .split-pane__end > .devbook-stack__section";

    /// <summary>The Devbook pane, with the Brain's mode on it, renders on the
    /// desktop only: the MAUI head, the web harness and a window of its own
    /// (DevbookSurfaceRegistration, AtlasSurfaceRegistration; local ADR 0098).
    /// No mobile head references the Devbook or Brain UI.</summary>
    private static readonly string[] DevbookHosts =
    [
        "src/App/Backlog.Desktop/wwwroot/index.html",
        "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
        "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor"
    ];

    /// <summary>A module's stylesheet: the file in its UI project, the path a host
    /// links it by, the class prefixes its rules own, the selectors headed by a
    /// library class that only reach into the module's own elements, the
    /// selectors naming a module class that are the shell's and stay in
    /// <c>app.css</c>, and the hosts that render the module.</summary>
    public sealed record ModuleStylesheet(
        string Module,
        string File,
        string Href,
        string[] Prefixes,
        string[] Scoped,
        string[] Shell,
        string[] Hosts);

    private static readonly ModuleStylesheet[] Modules =
    [
        new(
            "Capture",
            "src/Modules/Capture/Backlog.Modules.Capture.UI/wwwroot/capture.css",
            "_content/Backlog.Modules.Capture.UI/capture.css",
            [".capture-sources", ".capture-sheet", ".capture-row"],
            [],
            [],
            // The sources panel sits on the desktop Inbox pane, the quick capture on
            // the phone, and the storybook shows the quick capture's parts.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Mobile/wwwroot/index.html",
                "src/Harness/Backlog.Mobile.WebHarness/Components/App.razor",
                StorybookHost
            ]),
        new(
            "Notifications",
            "src/Modules/Notifications/Backlog.Modules.Notifications.UI/wwwroot/notifications.css",
            "_content/Backlog.Modules.Notifications.UI/notifications.css",
            [".notification-"],
            // The button group is the library's; these two let the filter bar's wrap.
            [
                ".btn-group.notification-centre__options",
                ".btn-group.notification-centre__options > .btn"
            ],
            [],
            // The centre renders on the desktop only; the storybook shows its card.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor",
                StorybookHost
            ]),
        new(
            "Roadmap",
            "src/Modules/Work/Backlog.Modules.Work.UI/wwwroot/roadmap.css",
            "_content/Backlog.Modules.Work.UI/roadmap.css",
            [".roadmap-band", ".roadmap-pace", ".roadmap-editor", ".roadmap-days-off", ".roadmap-hours", ".roadmap-order", ".roadmap-gathered"],
            // The timeline is the library's; these two reach into it only where a
            // band carries the module's pace control.
            [
                ".roadmap-timeline__group-content:has(> .roadmap-pace)",
                ".roadmap-timeline__group--slotted:has(.roadmap-pace__hint) .roadmap-timeline__group-name"
            ],
            // The view the band fills is the shell's (Home.razor, local ADR 0098 §3).
            [".roadmap-view > .roadmap-band"],
            // Only the desktop UI references the Roadmap module; neither mobile
            // head renders the band.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor"
            ]),
        new(
            "Insights",
            "src/Modules/Insights/Backlog.Modules.Insights.UI/wwwroot/dashboard.css",
            "_content/Backlog.Modules.Insights.UI/dashboard.css",
            [".dashboard-"],
            [],
            // The takeover the panel fills is the shell's (Home.razor).
            [".workspace-surface > .dashboard-panel"],
            // Only the desktop UI references the Dashboard module; neither mobile
            // head renders the takeover.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor"
            ]),
        new(
            "DevPc",
            "src/Modules/DevPc/Backlog.Modules.DevPc.UI/wwwroot/devpc.css",
            "_content/Backlog.Modules.DevPc.UI/devpc.css",
            [".tools-"],
            [],
            // The takeover the pane fills is the shell's (Home.razor).
            [".workspace-surface > .tools-panel"],
            // Only the desktop UI references the DevPc module; neither mobile head
            // renders the tools takeover.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor"
            ]),
        new(
            "Inbox",
            "src/Modules/Inbox/Backlog.Modules.Inbox.UI/wwwroot/inbox.css",
            "_content/Backlog.Modules.Inbox.UI/inbox.css",
            [".inbox-pane", ".inbox-triage", ".inbox-route-panel", ".inbox-zero"],
            [],
            // The takeover the pane fills is the shell's (Home.razor).
            [".workspace-surface > .inbox-pane"],
            // Only the desktop UI references the Inbox module; the mobile heads draw
            // their own inbox sheet from Backlog.Mobile.UI.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor"
            ]),
        new(
            "Factory",
            "src/Modules/Factory/Backlog.Modules.Factory.UI/wwwroot/factory.css",
            "_content/Backlog.Modules.Factory.UI/factory.css",
            [".factory-"],
            [],
            // A new stylesheet, never in app.css, so the shell keeps no rule of it.
            [],
            // The Factory tab renders on the desktop only: the MAUI head, the web harness
            // and a window of its own (local ADR 0098 §6).
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor"
            ]),        new(
            "Events",
            "src/Modules/Events/Backlog.Modules.Events.UI/wwwroot/events.css",
            "_content/Backlog.Modules.Events.UI/events.css",
            [".events-"],
            [],
            // A new stylesheet, never in app.css, so the shell keeps no rule of it.
            [],
            // The Events takeover renders on the desktop only: the MAUI head, the web
            // harness and a window of its own (local ADR 0098 §6).
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor"
            ]),
        new(
            "DevbookPane",
            "src/Modules/Devbook/Backlog.Modules.Devbook.UI/wwwroot/devbook-pane.css",
            "_content/Backlog.Modules.Devbook.UI/devbook-pane.css",
            // The pane's chrome that Devbook's panels and the Brain's mode both draw
            // on, and the chapter editor the pane publishes; neither module owns it
            // alone, so it ships with the pane's published surface (local ADR 0092 §8).
            [".devbook-stack", ".devbook-pane", ".devbook-empty", ".devbook-document", ".devbook-chapter"],
            [],
            // The surface the stack fills is the shell's (Home.razor), and so is the
            // narrow window's whole-Devbook scroll; the longer selectors first, so
            // the shorter one is not taken out of them.
            [
                DevbookScrollSection,
                DevbookScrollBody,
                ".workspace-surface > .devbook-stack"
            ],
            DevbookHosts),
        new(
            "Devbook",
            "src/Modules/Devbook/Backlog.Modules.Devbook.UI/wwwroot/devbook.css",
            "_content/Backlog.Modules.Devbook.UI/devbook.css",
            [
                ".tech-", ".arc42-", ".instruction-", ".instructions-", ".lobes-atlas", ".domain-view",
                ".folder-devbook", ".folder-document", ".folder-section", ".design-token", ".ai-tabs",
                ".devbook-chapters", ".devbook-c4-", ".devbook-record-model", ".devbook-proposals",
                ".devbook-folder-open", ".devbook-table-wrap", ".devbook-atlas", ".devbook-search",
                ".devbook-review", ".devbook-adoption", ".devbook-quality", ".devbook-demo-surface"
            ],
            // The stack is the pane chrome's; these place Devbook's own panels in its
            // sections. The annotated block and the data table are the library's;
            // these reach into them only where a C4 embed or the reach table's file
            // column sits.
            [
                ".devbook-stack__section:has(> .tech-devbook-pane)",
                ".devbook-stack__section:not([hidden]):has(> .domain-view .context-map-page--fit)",
                ".devbook-stack__section:not([hidden]):has(> .domain-view--demo)",
                ".devbook-stack__section > .folder-devbook",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-devbook-layout.arc42-devbook-layout--record",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-devbook-layout--record > .devbook-record-model",
                ".devbook-stack__section > .instructions-devbook",
                ".devbook-stack__section > .folder-devbook--chapter",
                ".devbook-stack__section > .tech-devbook-pane",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-devbook-layout",
                ".devbook-stack__body--without-menu .tech-devbook-pane",
                ".devbook-stack__section > .devbook-pane--arc42:has(> .arc42-surface)",
                ".devbook-stack__section:has(> .devbook-pane--arc42 > .arc42-surface)",
                ".devbook-stack:has(> .devbook-stack__body > .split-pane__end > .devbook-stack__section > .devbook-pane--arc42 > .arc42-surface)",
                ".devbook-stack__section > .devbook-pane--arc42 > .arc42-surface",
                ".devbook-stack__section > .devbook-pane--arc42 > .arc42-surface > .c4-zoom-explorer--surface",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .arc42-devbook-layout",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .arc42-devbook-layout--record > .devbook-record-model",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .arc42-devbook-layout--record > .arc42-chapter-links",
                ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .devbook-document",
                ".md-block--affordance:has(> .md-p > .devbook-c4-embed)",
                ".data-table__table th.instruction-reach__file"
            ],
            // The takeover the atlas fills and the narrow window's whole-Devbook
            // scroll, which steps past the Technology pane, are the shell's.
            [
                DevbookScrollSection,
                DevbookScrollBody,
                ".workspace-surface > .lobes-atlas"
            ],
            DevbookHosts),
        new(
            "Brain",
            "src/Modules/Brain/Backlog.Modules.Brain.UI/wwwroot/brain.css",
            "_content/Backlog.Modules.Brain.UI/brain.css",
            // Capture's dialog kept the devbook- name it had when it was the pane's.
            [".brain-", ".devbook-capture"],
            [],
            // The Brain card on the settings page is the library's, placed by the
            // shell's settings columns.
            [".setting-columns + .brain-card"],
            DevbookHosts),
        new(
            "Sessions",
            "src/Modules/Sessions/Backlog.Modules.Sessions.UI/wwwroot/sessions.css",
            "_content/Backlog.Modules.Sessions.UI/sessions.css",
            [".sessions-", ".delivery-economics", ".schedules-page", ".usage-share", ".model-prices"],
            // The button group is the library's; these two let it wrap only where a
            // filter strip has more options than a phone's width.
            [
                ".btn-group.sessions-filter__options",
                ".btn-group.sessions-filter__options > .btn"
            ],
            // The takeover the panel fills is the shell's (Home.razor).
            [".workspace-surface > .sessions-panel"],
            // The Sessions takeover renders on the desktop only: the MAUI head, the
            // web harness and a window of its own (SessionsSurfaceRegistration).
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor"
            ]),
        new(
            "Tasks",
            "src/Modules/Work/Backlog.Modules.Work.UI/wwwroot/tasks.css",
            "_content/Backlog.Modules.Work.UI/tasks.css",
            [".entry-detail"],
            [],
            [],
            // Only the desktop UI references the Work module's Tasks pane; the mobile
            // heads draw their own entry sheet from Backlog.Mobile.UI.
            [
                "src/App/Backlog.Desktop/wwwroot/index.html",
                "src/Harness/Backlog.Desktop.WebHarness/Components/App.razor",
                "src/App/Backlog.Desktop.UI/Shell/SurfaceWindowDocument.razor"
            ])
    ];

    public static TheoryData<string> ModuleNames => [.. Modules.Select(module => module.Module)];

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void The_module_stylesheet_holds_the_rules_for_its_classes(string module)
    {
        var stylesheet = Find(module);
        var path = Path.Combine(Repository.Root.FullName, stylesheet.File);

        Assert.True(File.Exists(path), $"{stylesheet.File} does not exist. {module}'s screen rules ship with its UI project.");

        var css = File.ReadAllText(path);
        var selectors = CssRules.TopLevel(css)
            .Concat(Conditional(css))
            .SelectMany(rule => rule.Selectors)
            .ToList();

        Assert.NotEmpty(selectors);
        Assert.All(selectors, selector => Assert.True(
            stylesheet.Prefixes.Any(prefix => selector.StartsWith(prefix, StringComparison.Ordinal))
                || stylesheet.Scoped.Contains(selector, StringComparer.Ordinal),
            $"{stylesheet.File} declares {selector}, which is not one of {module}'s classes."));
    }

    /// <summary>The stylesheet is written the way the rest of the repository's
    /// stylesheets are: CRLF line endings and no byte-order mark.</summary>
    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void The_module_stylesheet_has_CRLF_line_endings_and_no_byte_order_mark(string module)
    {
        var stylesheet = Find(module);
        var bytes = File.ReadAllBytes(Path.Combine(Repository.Root.FullName, stylesheet.File));

        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..], $"{stylesheet.File} starts with a byte-order mark.");
        Assert.DoesNotMatch(@"(?<!\r)\n", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void The_desktop_stylesheet_no_longer_declares_the_module_classes(string module)
    {
        var stylesheet = Find(module);
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, App));

        // A shell rule may name a module class; it stays, so it is no straggler.
        foreach (var shell in stylesheet.Shell)
        {
            Assert.True(
                css.Contains(shell, StringComparison.Ordinal),
                $"{App} no longer declares the shell rule {shell}; drop it from {module}'s shell list.");
            css = css.Replace(shell, string.Empty, StringComparison.Ordinal);
        }

        var stragglers = stylesheet.Prefixes
            .SelectMany(prefix => Regex.Matches(css, $@"{Regex.Escape(prefix)}[\w-]*"))
            .Select(match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            stragglers.Count == 0,
            $"{App} still declares {string.Join(", ", stragglers)}. {module}'s rules live in {stylesheet.File}; "
            + "a second copy in the desktop stylesheet is the one an edit to the module does not find.");
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Every_host_that_renders_the_module_links_its_stylesheet_after_the_library(string module)
    {
        var stylesheet = Find(module);

        foreach (var host in stylesheet.Hosts)
        {
            var links = Regex.Matches(
                    File.ReadAllText(Path.Combine(Repository.Root.FullName, host)),
                    @"<link[^>]*href=""([^""]+\.css)""")
                .Select(match => match.Groups[1].Value)
                .ToList();

            var libraryAt = links.IndexOf(LibraryStylesheet);
            var moduleAt = links.IndexOf(stylesheet.Href);
            var desktopAt = links.IndexOf(DesktopStylesheet);

            Assert.True(moduleAt >= 0, $"{host} does not link {stylesheet.Href}, so {module} renders unstyled there.");
            Assert.True(
                moduleAt > libraryAt,
                $"{host} links {stylesheet.Href} before {LibraryStylesheet}; the module's rules extend the library's tokens.");
            // Before app.css, so a shell rule left there still wins a tie with a
            // module rule it used to follow (the Roadmap view's `.roadmap-view >
            // .roadmap-band`, which wins on specificity besides).
            Assert.True(
                desktopAt < 0 || moduleAt < desktopAt,
                $"{host} links {stylesheet.Href} after {DesktopStylesheet}; a module's rules load between the library and the shell.");
        }
    }

    /// <summary>The Devbook pane's chrome loads before the module stylesheets whose
    /// rules place their own panels in its stack: in <c>app.css</c> those rules
    /// followed the chrome's, and at equal specificity the later one wins — the
    /// arc42 pane's section clips at its height where every other pane's section
    /// grows (<c>.devbook-stack__section &gt; .devbook-pane--arc42</c> after
    /// <c>.devbook-stack__section &gt; .devbook-pane</c>).</summary>
    [Fact]
    public void Every_host_links_the_devbook_pane_chrome_before_the_stylesheets_that_reach_into_it()
    {
        var chrome = Find("DevbookPane").Href;

        foreach (var host in DevbookHosts)
        {
            var links = Regex.Matches(
                    File.ReadAllText(Path.Combine(Repository.Root.FullName, host)),
                    @"<link[^>]*href=""([^""]+\.css)""")
                .Select(match => match.Groups[1].Value)
                .ToList();

            foreach (var module in new[] { "Devbook", "Brain" })
            {
                var href = Find(module).Href;
                Assert.True(
                    links.IndexOf(chrome) >= 0 && links.IndexOf(chrome) < links.IndexOf(href),
                    $"{host} links {href} before {chrome}; the module's rules follow the chrome they sit in.");
            }
        }
    }

    /// <summary>The move carries the rules over as they were; these are the
    /// Capture panel's grid and log, the Roadmap band, its pace and the two
    /// rules that reach into the library's timeline, the Dashboard's title,
    /// tab strip and timeline, the tools pane's header, content grid, rail and
    /// transcript, and the Inbox pane's sources, split, triage, accepted pass
    /// toggles and inbox zero, and a sample of the Sessions, Devbook, pane
    /// chrome, Brain and entry detail rules, as <c>app.css</c> declared them.</summary>
    [Theory]
    [InlineData("Capture", ".capture-sources__grid", "align-items: start; display: grid; gap: var(--spacing-md); grid-template-columns: repeat(auto-fill, minmax(min(100%, 24rem), 1fr))")]
    [InlineData("Capture", ".capture-sources__log", "background: color-mix(in srgb, var(--color-text-primary) 3%, transparent); border-radius: var(--border-radius-sm); color: var(--color-text-secondary); display: grid; font-family: var(--font-family-mono); font-size: var(--font-size-xs); gap: var(--spacing-xs); list-style: none; margin: 0; max-height: 14rem; overflow-y: auto; padding: var(--spacing-sm)")]
    [InlineData("Capture", ".capture-sources__source", "background: var(--color-background); border: var(--border-width) solid var(--color-border); border-radius: var(--border-radius-sm); display: grid; gap: var(--spacing-sm); padding: var(--spacing-md)")]
    [InlineData("Roadmap", ".roadmap-band", "background: color-mix(in srgb, var(--color-background-alt) 82%, var(--color-background)); border: var(--border-width) solid var(--color-border); border-radius: var(--border-radius-lg); box-shadow: var(--shadow-md); display: flex; flex-direction: column; gap: var(--spacing-sm); min-height: 0; min-width: 0; overflow: hidden; padding: var(--spacing-md) var(--spacing-lg)")]
    [InlineData("Roadmap", ".roadmap-pace__value", "color: var(--color-text-secondary); flex: 0 0 auto; font-size: var(--font-size-xs); font-variant-numeric: tabular-nums; text-align: right; white-space: nowrap; width: 9ch")]
    [InlineData("Roadmap", ".roadmap-pace .roadmap-pace__measured.btn", "border-radius: var(--border-radius-sm); flex: 0 0 auto; padding: 1px var(--spacing-2xs); white-space: nowrap")]
    [InlineData("Roadmap", ".roadmap-pace__hint .info-hint__trigger", "position: absolute; right: var(--spacing-sm); top: -0.75rem; transform: translateY(-50%)")]
    [InlineData("Roadmap", ".roadmap-timeline__group-content:has(> .roadmap-pace)", "overflow: visible")]
    [InlineData("Roadmap", ".roadmap-timeline__group--slotted:has(.roadmap-pace__hint) .roadmap-timeline__group-name", "margin-right: 1.25rem")]
    [InlineData("Roadmap", ".roadmap-band__shelf .roadmap-shelf__list", "grid-template-columns: minmax(0, 1fr)")]
    [InlineData("Insights", ".dashboard-panel__title", "font-size: var(--font-size-lg); margin: 0")]
    [InlineData("Insights", ".dashboard-tabs__strip > .tabs__list", "flex: 1 0 auto; flex-wrap: nowrap; min-width: 0")]
    [InlineData("Insights", ".dashboard-timeline__scroll", "min-width: 0; overflow-x: auto")]
    [InlineData("Insights", ".dashboard-timeline__grid", "min-width: calc(var(--dashboard-timeline-label) + var(--dashboard-timeline-weeks, 1) * var(--dashboard-timeline-week)); position: relative")]
    [InlineData("Insights", ".dashboard-timeline__fill", "background: var(--dashboard-timeline-tone); display: block; height: 100%")]
    [InlineData("DevPc", ".tools-panel__header-actions", "align-items: center; display: flex; flex: 0 1 auto; flex-wrap: wrap; gap: var(--spacing-xs) var(--spacing-sm); justify-content: flex-end; min-width: 0")]
    [InlineData("DevPc", ".tools-panel__content", "display: grid; gap: var(--spacing-md); min-width: 0")]
    [InlineData("DevPc", ".tools-panel__side", "border-top: var(--border-width) solid color-mix(in srgb, var(--color-primary) 22%, transparent); min-width: 0; padding-top: var(--spacing-sm)")]
    [InlineData("DevPc", ".tools-panel__log .code-view__body", "max-height: 22rem")]
    [InlineData("Inbox", ".inbox-pane__sources", "display: flex; flex: 1 1 0; flex-direction: column; gap: var(--spacing-sm); min-height: 0; min-width: 0; overflow-y: auto")]
    [InlineData("Inbox", ".inbox-pane__split", "min-height: 0; min-width: 0")]
    [InlineData("Inbox", ".inbox-triage", "display: flex; flex: 1 1 0; flex-direction: column; gap: var(--spacing-md); min-height: 0; min-width: 0; overflow: auto")]
    [InlineData("Sessions", ".sessions-panel__count", "border: var(--border-width) solid var(--color-border); border-radius: var(--border-radius-full); color: var(--color-text-secondary); font-size: var(--font-size-xs); padding: var(--spacing-2xs) var(--spacing-xs); white-space: nowrap")]
    [InlineData("Sessions", ".delivery-economics__phase", "align-items: center; background: transparent; border: 0; border-radius: var(--border-radius-md); color: var(--color-text-primary); cursor: pointer; display: grid; font: inherit; gap: var(--spacing-sm); grid-template-columns: var(--delivery-economics-columns); min-width: 58rem; padding: var(--spacing-sm) var(--spacing-md); text-align: left; width: 100%")]
    [InlineData("Sessions", ".schedules-page__card .card__body", "display: flex; flex-direction: column; gap: var(--spacing-sm); height: 100%")]
    [InlineData("Sessions", ".btn-group.sessions-filter__options", "flex-wrap: wrap; gap: var(--spacing-xs)")]
    [InlineData("Sessions", ".model-prices", "display: grid; gap: var(--spacing-xs); margin: var(--spacing-sm) 0; position: relative")]
    [InlineData("DevbookPane", ".devbook-pane", "background: color-mix(in srgb, var(--color-background-alt) 82%, var(--color-background)); border: var(--border-width) solid var(--color-border); border-radius: var(--border-radius-lg); box-shadow: var(--shadow-md); min-width: 0; overflow: visible; padding: var(--spacing-lg)")]
    [InlineData("DevbookPane", ".devbook-empty", "background: var(--color-background); border: var(--border-width) dashed var(--color-border); border-radius: var(--border-radius-lg); color: var(--color-text-secondary); display: grid; gap: var(--spacing-sm); padding: var(--spacing-lg)")]
    [InlineData("DevbookPane", ".devbook-stack__section > .devbook-pane--arc42", "display: flex; flex-direction: column; max-height: 100%; min-height: 0; overflow: hidden")]
    [InlineData("DevbookPane", ".devbook-chapter-editor", "display: grid; gap: var(--spacing-sm)")]
    [InlineData("Devbook", ".lobes-atlas", "--lobes-atlas-glass: color-mix(in srgb, var(--color-background) 82%, transparent); --lobes-atlas-inset: var(--spacing-md); --lobes-atlas-side: 16.375rem; --lobes-atlas-target: 44px; contain: layout; display: flex; flex-direction: column; min-height: 0; overflow: hidden; position: relative")]
    [InlineData("Devbook", ".arc42-surface-nav", "background: var(--color-background-alt); border: var(--border-width) solid var(--color-border); border-radius: var(--border-radius-lg); display: flex; flex-direction: column; gap: var(--spacing-lg); padding: var(--spacing-md) var(--spacing-sm)")]
    [InlineData("Devbook", ".devbook-stack__section > .tech-devbook-pane", "max-height: 100%; min-height: 0; overflow: auto; scrollbar-gutter: stable")]
    [InlineData("Devbook", ".md-block--affordance:has(> .md-p > .devbook-c4-embed)", "padding-inline-end: 0")]
    [InlineData("Brain", ".brain-journal__day", "background: transparent; border: var(--border-width) solid transparent; border-radius: var(--border-radius-md); color: var(--color-text-secondary); cursor: pointer; display: flex; font: inherit; gap: var(--spacing-sm); justify-content: space-between; min-height: 2.25rem; padding: var(--spacing-xs) var(--spacing-sm); text-align: left; width: 100%")]
    [InlineData("Brain", ".brain-books", "display: flex; flex-direction: column; gap: var(--spacing-md); min-width: 0; padding: var(--spacing-md)")]
    [InlineData("Brain", ".devbook-capture__form", "display: flex; flex-direction: column; gap: var(--spacing-md)")]
    [InlineData("Tasks", ".entry-detail", "display: flex; flex: 1 1 auto; flex-direction: column; min-height: 0; min-width: 0; overflow: hidden")]
    [InlineData("Tasks", ".entry-detail__close", "align-items: center; background: transparent; border: var(--border-width) solid transparent; border-radius: var(--border-radius-sm); color: var(--color-text-disabled); cursor: pointer; display: inline-flex; font-size: var(--font-size-sm); height: 1.5rem; justify-content: center; line-height: 1; padding: 0; width: 1.5rem")]
    public void A_moved_rule_keeps_the_declarations_it_had(string module, string selector, string declarations)
    {
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, Find(module).File));

        Assert.Equal(declarations, Canonical(CssRules.Effective(css, selector)));
    }

    /// <summary>The narrow-window rules move too, under the same query: the
    /// Roadmap's four rules of the desktop's <c>@media (max-width: 72rem)</c>
    /// block, as it declared them.</summary>
    [Theory]
    [InlineData("Roadmap", ".roadmap-band", "padding: var(--spacing-sm) var(--spacing-md)")]
    [InlineData("Roadmap", ".roadmap-band__body--with-shelf", "grid-template-columns: minmax(0, 1fr); grid-template-rows: minmax(0, 1fr) auto")]
    [InlineData("Roadmap", ".roadmap-band__shelf", "border-left: none; border-top: var(--border-width) solid var(--color-border); max-height: 40vh; padding-left: 0; padding-top: var(--spacing-sm)")]
    [InlineData("Roadmap", ".roadmap-band__shelf .roadmap-shelf__list", "grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr))")]
    public void A_moved_narrow_window_rule_keeps_the_declarations_it_had(string module, string selector, string declarations)
    {
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, Find(module).File));
        var narrow = Regex.Match(css, @"@media \(max-width: 72rem\) \{(?<body>.*)\}\s*$", RegexOptions.Singleline);

        Assert.True(narrow.Success, $"{Find(module).File} has no @media (max-width: 72rem) block at its end.");
        Assert.Equal(declarations, Canonical(CssRules.Effective(narrow.Groups["body"].Value, selector)));
    }

    /// <summary>The Dashboard's narrow-card step moves with its timeline: the
    /// unnamed <c>@container (max-width: 36rem)</c> block that narrows the names'
    /// column, as the desktop declared it.</summary>
    [Fact]
    public void The_dashboard_narrow_card_step_moves_with_its_timeline()
    {
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, Find("Insights").File));
        var narrow = Regex.Match(css, @"@container \(max-width: 36rem\) \{(?<body>[^{}]*\{[^{}]*\}\s*)\}");

        Assert.True(narrow.Success, $"{Find("Insights").File} has no @container (max-width: 36rem) block.");
        Assert.Equal(
            "--dashboard-timeline-label: 8.5rem",
            Canonical(CssRules.Effective(narrow.Groups["body"].Value, ".dashboard-timeline__scroll")));
        Assert.True(
            css.IndexOf(".dashboard-timeline__scroll {", StringComparison.Ordinal) < narrow.Index
                && narrow.Index < css.IndexOf(".dashboard-timeline__grid {", StringComparison.Ordinal),
            "The narrow-card step sits between the timeline's scroll and grid rules, as it did in app.css.");
    }

    /// <summary>The tools pane's width steps move with it: the five
    /// <c>@container</c> blocks that answer to the pane and to its inventory,
    /// whose names the moved <c>.tools-panel</c> and <c>.tools-inventory</c>
    /// rules declare, and the reduced-motion block that stills its progress
    /// bar. The rail's two-column gate is checked as the desktop declared it;
    /// <see cref="The_desktop_stylesheet_no_longer_declares_the_module_classes"/>
    /// cannot see a container name, so none may be left in <c>app.css</c>.</summary>
    [Fact]
    public void The_tools_pane_width_steps_move_with_the_pane()
    {
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, Find("DevPc").File));
        var desktop = File.ReadAllText(Path.Combine(Repository.Root.FullName, App));

        string[] blocks =
        [
            "@container tools-panel (min-width: 74rem) {",
            "@container tools-panel (max-width: 56.25rem) {",
            "@container tools-panel (max-width: 36rem) {",
            "@container tools-panel (max-width: 32rem) {",
            "@container tools-inventory (max-width: 46rem) {",
        ];

        Assert.All(blocks, block => Assert.Contains(block, css, StringComparison.Ordinal));
        Assert.DoesNotMatch(@"@container tools-", desktop);
        Assert.Matches(@"@media \(prefers-reduced-motion: reduce\) \{\s*\.tools-run__progress-fill \{", css);

        Assert.Equal(
            "border-inline-start: var(--border-width) solid color-mix(in srgb, var(--color-primary) 22%, transparent); border-top: 0; "
            + "padding-inline-start: var(--spacing-md); padding-top: 0; position: sticky; top: var(--spacing-sm)",
            Canonical(CssRules.Effective(Body(css, blocks[0]), ".tools-panel__side")));
    }

    /// <summary>The Inbox pane's narrow step moves with it: the
    /// <c>@container inbox-pane (max-width: 56rem)</c> block, whose name the moved
    /// <c>.inbox-pane</c> rule declares, restacks the body and the split as the
    /// desktop declared it. No <c>inbox-pane</c> container query may be left in
    /// <c>app.css</c>, where nothing would name the container.</summary>
    [Fact]
    public void The_inbox_pane_narrow_step_moves_with_the_pane()
    {
        var css = File.ReadAllText(Path.Combine(Repository.Root.FullName, Find("Inbox").File));
        var desktop = File.ReadAllText(Path.Combine(Repository.Root.FullName, App));
        const string block = "@container inbox-pane (max-width: 56rem) {";

        Assert.Contains("container-name: inbox-pane;", css, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"@container inbox-", desktop);
        Assert.Equal(
            "grid-template-columns: minmax(0, 1fr); grid-template-rows: auto minmax(0, 1fr)",
            Canonical(CssRules.Effective(Body(css, block), ".inbox-pane__body")));
        Assert.Equal(
            "grid-template-columns: minmax(0, 1fr); grid-template-rows: auto auto",
            Canonical(CssRules.Effective(Body(css, block), ".inbox-pane__split")));
    }

    /// <summary>The desktop shell's scoped stylesheet was emptied and still
    /// produced a scoped-CSS bundle entry; the shell's rules are in
    /// <c>app.css</c>. It was the desktop's only scoped stylesheet, so with it
    /// gone the build writes no <c>Backlog.Desktop.styles.css</c> and the head
    /// links none. The head's bundle would also <c>@import</c> the scoped bundle
    /// of every referenced library, so the link has to come back the moment the
    /// desktop UI, the shared component library or any module UI gains a
    /// <c>.razor.css</c>.</summary>
    [Fact]
    public void The_desktop_head_links_the_scoped_bundle_exactly_when_one_is_built()
    {
        Assert.False(
            File.Exists(Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop.UI", "Shell", "MainLayout.razor.css")),
            "src/App/Backlog.Desktop.UI/Shell/MainLayout.razor.css is back. It is empty and only adds a scoped-CSS bundle entry.");

        var roots = new[]
        {
            Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop.UI"),
            Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop"),
            Path.Combine(Repository.Root.FullName, "src", "Core"),
            Path.Combine(Repository.Root.FullName, "src", "Modules"),
        };
        var scoped = roots
            .SelectMany(root => Directory.EnumerateFiles(root, "*.razor.css", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        var linked = File.ReadAllText(Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop", "wwwroot", "index.html"))
            .Contains("Backlog.Desktop.styles.css", StringComparison.Ordinal);

        Assert.True(
            linked == (scoped.Count > 0),
            scoped.Count > 0
                ? $"Scoped stylesheets exist ({string.Join(", ", scoped.Select(path => Path.GetRelativePath(Repository.Root.FullName, path)))}), so src/App/Backlog.Desktop/wwwroot/index.html must link Backlog.Desktop.styles.css."
                : "No project the desktop head references has a .razor.css, so the build writes no Backlog.Desktop.styles.css and index.html must not link it.");
    }

    private static ModuleStylesheet Find(string module) =>
        Modules.Single(candidate => candidate.Module == module);

    private static string Canonical(IReadOnlyDictionary<string, string> declarations) =>
        string.Join("; ", declarations
            .OrderBy(declaration => declaration.Key, StringComparer.Ordinal)
            .Select(declaration => $"{declaration.Key}: {declaration.Value}"));

    /// <summary>The style rules inside each <c>@media</c> and <c>@container</c>
    /// block, which <see cref="CssRules.TopLevel"/> leaves out: a module's
    /// narrow-window and narrow-card rules are its rules too.</summary>
    private static IEnumerable<CssRules.Rule> Conditional(string css) =>
        Regex.Matches(css, @"@(?:media|container)[^{]*\{")
            .SelectMany(match => CssRules.TopLevel(BodyFrom(css, match.Index + match.Length)));

    /// <summary>What the block opened by <paramref name="opening"/> holds, braces
    /// matched so its nested rules do not end it early.</summary>
    private static string Body(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);

        Assert.True(start >= 0, $"{opening} should exist.");

        return BodyFrom(css, start + opening.Length);
    }

    private static string BodyFrom(string css, int start)
    {
        var depth = 1;
        var end = start;
        for (; end < css.Length && depth > 0; end++)
        {
            depth += css[end] switch { '{' => 1, '}' => -1, _ => 0 };
        }

        return css[start..(end - 1)];
    }
}
