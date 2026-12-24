using Backlog.UI.Components.Diagrams.C4;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class DevbookStackLayoutTests
{
    [Fact]
    public void Devbook_stack_keeps_its_scroll_layout_last_in_the_cascade()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));

        var flexLayout = css.IndexOf(".devbook-stack {\n    display: flex;", StringComparison.Ordinal);
        var legacyStickyLayout = css.IndexOf(".devbook-stack {\n    position: sticky;", StringComparison.Ordinal);

        Assert.True(flexLayout >= 0, "The Devbook must keep its flex column layout.");
        Assert.True(legacyStickyLayout < 0 || legacyStickyLayout < flexLayout,
            "A later sticky/grid Devbook stack block overrides the flex layout and stretches the section tabs vertically.");
    }

    /// <summary>
    /// Stacked at a narrow window, the menu sits above the reader at its full height,
    /// and in the fixed-height Devbook surface that left a chapter about 90px with a
    /// scrollbar of its own at 900px. The stacked Devbook scrolls as a whole instead:
    /// the surface's stack scrolls, and a body with a menu and its section grow with
    /// their content. Later in the sheet than the base rules it overrides, because a
    /// media query adds no specificity: the stacking step follows the chrome's base
    /// rules in devbook-pane.css, and the surface's rules are the shell's, in
    /// app.css, which every host links after it.
    /// </summary>
    [Fact]
    public void Stacked_in_a_narrow_window_the_devbook_scrolls_as_a_whole()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var app = NormalizeLineEndings(File.ReadAllText(FindAppCss()));

        var step = css.IndexOf("@media (max-width: 900px) {\n    .devbook-stack__body {", StringComparison.Ordinal);
        Assert.True(step >= 0, "The 900px step that stacks the Devbook body should exist.");
        var shell = app.IndexOf("@media (max-width: 900px) {\n\n    /* Stacked, the menu sits above the reader", StringComparison.Ordinal);
        Assert.True(shell >= 0, "The shell's 900px step that scrolls the Devbook surface as a whole should exist.");
        var block = Block(app[shell..], "@media (max-width: 900px) {");

        Assert.Contains("overflow-y: auto;", RuleBody(block, ".workspace-surface > .devbook-stack {"), StringComparison.Ordinal);

        var body = RuleBody(block, ".workspace-surface > .devbook-stack > .devbook-stack__body:not(.devbook-stack__body--without-menu):not(:has(.tech-devbook-pane)) {");
        Assert.Contains("flex: 0 0 auto;", body, StringComparison.Ordinal);
        Assert.Contains("overflow: visible;", body, StringComparison.Ordinal);

        // The body is the menu's split, so the section sits in its end pane, and
        // both panes clip in the chrome's rules: here they grow with the section.
        Assert.Contains(
            "overflow: visible;",
            RuleBody(block, ".workspace-surface > .devbook-stack > .devbook-stack__body:not(.devbook-stack__body--without-menu):not(:has(.tech-devbook-pane)) > .split-pane__end {"),
            StringComparison.Ordinal);
        Assert.Contains(
            ".workspace-surface > .devbook-stack > .devbook-stack__body:not(.devbook-stack__body--without-menu):not(:has(.tech-devbook-pane)) > .split-pane__start,\n",
            block,
            StringComparison.Ordinal);
        Assert.Contains(
            "overflow: visible;",
            RuleBody(block, ".workspace-surface > .devbook-stack > .devbook-stack__body:not(.devbook-stack__body--without-menu):not(:has(.tech-devbook-pane)) > .split-pane__end > .devbook-stack__section {"),
            StringComparison.Ordinal);

        Assert.True(step > css.IndexOf(".devbook-stack__section {\n", StringComparison.Ordinal), "The step must follow the section's base rule.");
        Assert.True(step > css.IndexOf(".devbook-stack__body {\n", StringComparison.Ordinal), "The step must follow the body's base rule.");
    }

    [Fact]
    public void Devbook_section_tabs_do_not_stretch_to_the_pane_height()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var navRuleStart = css.IndexOf(".devbook-stack__repositories,", StringComparison.Ordinal);

        Assert.True(navRuleStart >= 0, "The Devbook section navigation rule should exist.");

        var nextRuleStart = css.IndexOf(".devbook-stack__section", navRuleStart, StringComparison.Ordinal);
        Assert.True(nextRuleStart > navRuleStart, "The Devbook section rule should follow the nav rule.");

        var navRule = css[navRuleStart..nextRuleStart];

        Assert.Contains("align-items: flex-start;", navRule, StringComparison.Ordinal);
    }

    /// <summary>
    /// The architecture surface (c4-zoom on): the pane clips at the section's height,
    /// so the height has to reach the column that scrolls. Reported as "no scrollbar
    /// for the markdown viewer" when the surface, the explorer and the chapter's layout
    /// grew to the chapter's length and the pane cut them off. Each of them now takes
    /// the height it is given, and the chapter's article and its right-hand panel
    /// scroll on their own.
    /// </summary>
    [Fact]
    public void On_the_architecture_surface_the_open_chapter_scrolls_inside_the_pane()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));
        var chrome = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));

        var surface = RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 > .arc42-surface {");
        Assert.Contains("flex: 1 1 auto;", surface, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", surface, StringComparison.Ordinal);

        Assert.Contains("flex: 1 1 auto;", RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 > .arc42-surface > .c4-zoom-explorer--surface {"), StringComparison.Ordinal);

        var layout = RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .arc42-devbook-layout {\n");
        Assert.Contains("grid-template-rows: minmax(0, 1fr);", layout, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", layout, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", layout, StringComparison.Ordinal);

        // The article is the scroll box, as it is on the Chapters tab.
        Assert.Contains("overflow: auto;", RuleBody(chrome, ".devbook-stack__section > .devbook-pane--arc42 .devbook-document {"), StringComparison.Ordinal);

        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));
        var grid = RuleBody(components, ".c4-zoom-explorer__surface {\n");
        Assert.Contains("grid-template-rows: minmax(0, 1fr);", grid, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", grid, StringComparison.Ordinal);
        Assert.Contains("overflow: auto;", RuleBody(components, ".c4-zoom-explorer__main,\n.c4-zoom-explorer__document {"), StringComparison.Ordinal);
    }

    /// <summary>
    /// On the architecture surface the C4 picture sat in a frame of its own fixed
    /// height (60vh), so at 1913x1155 the hint, the heading and the footer pushed the
    /// main column past its row: the bottom row of the picture was cut off and the
    /// column scrolled. The frame now fills what the column has left: the body takes
    /// the old height only as its flex basis, so an unbounded host draws it as before,
    /// and the frame grows from nothing to a floor of its own. The body and the stage
    /// keep their automatic minimum, the frame's floor, so a short window scrolls the
    /// column rather than letting the frame spill over the footer.
    /// </summary>
    [Fact]
    public void On_the_architecture_surface_the_c4_picture_fills_the_main_column()
    {
        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));
        var app = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));

        // The pane holding the surface is as tall as the section, so a short nav
        // and aside do not leave the picture short of the section's foot.
        Assert.Contains("height: 100%;", RuleBody(app, ".devbook-stack__section > .devbook-pane--arc42:has(> .arc42-surface) {"), StringComparison.Ordinal);

        var body = RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__main > .c4-zoom-explorer__body {");
        Assert.Contains("flex: 1 1 clamp(24rem, 60vh, 44rem);", body, StringComparison.Ordinal);
        Assert.Contains("flex-direction: column;", body, StringComparison.Ordinal);
        Assert.DoesNotContain("min-height: 0;", body, StringComparison.Ordinal);

        var stage = RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__stage {");
        Assert.Contains("display: flex;", stage, StringComparison.Ordinal);
        Assert.Contains("flex: 1 1 auto;", stage, StringComparison.Ordinal);
        Assert.Contains("flex-direction: column;", stage, StringComparison.Ordinal);
        Assert.DoesNotContain("min-height: 0;", stage, StringComparison.Ordinal);

        Assert.Contains("flex: 1 1 0;", RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__environment:not([hidden]) {"), StringComparison.Ordinal);
        Assert.Contains("display: none;", RuleBody(components, ".c4-zoom-explorer__environment[hidden] {"), StringComparison.Ordinal);

        var frame = RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__frame {");
        Assert.Contains("flex: 1 1 0;", frame, StringComparison.Ordinal);
        Assert.Contains("height: auto;", frame, StringComparison.Ordinal);
        Assert.Contains("min-height: 20rem;", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("clamp(", frame, StringComparison.Ordinal);

        // Everything else in the column keeps its own height.
        Assert.Contains("flex: 0 0 auto;", RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__main > :not(.c4-zoom-explorer__body) {"), StringComparison.Ordinal);

        // Off the surface the frame keeps its fixed height, untouched.
        Assert.Contains("height: clamp(24rem, 60vh, 44rem);", RuleBody(components, "\n\n.c4-zoom-explorer__frame {\n"), StringComparison.Ordinal);

        // The hint is kept short: the four moves in two columns.
        Assert.Contains("grid-template-columns: repeat(2, minmax(0, 1fr));", RuleBody(components, ".c4-zoom-explorer--surface .c4-zoom-explorer__moves {"), StringComparison.Ordinal);
    }

    [Fact]
    public void Architecture_outer_panel_clips_instead_of_owning_the_scrollbar()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var ruleStart = css.IndexOf(".devbook-stack__section > .devbook-pane--arc42 {", StringComparison.Ordinal);

        Assert.True(ruleStart >= 0, "The Architecture panel should keep its outer containment rule.");

        var ruleEnd = css.IndexOf("}\n", ruleStart, StringComparison.Ordinal);
        Assert.True(ruleEnd > ruleStart, "The outer containment rule should be complete.");

        var rule = css[ruleStart..ruleEnd];

        Assert.Contains("max-height: 100%;", rule, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", rule, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("overflow: auto;", rule, StringComparison.Ordinal);
    }

    [Fact]
    public void Architecture_documents_own_the_knowledge_scrollbar()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var ruleStart = css.IndexOf(".devbook-stack__section > .devbook-pane--arc42 .devbook-document {", StringComparison.Ordinal);

        Assert.True(ruleStart >= 0, "Architecture documents should keep the scroll container rule.");

        var ruleEnd = css.IndexOf("}\n", ruleStart, StringComparison.Ordinal);
        Assert.True(ruleEnd > ruleStart, "The document scroll rule should be complete.");

        var rule = css[ruleStart..ruleEnd];

        Assert.Contains("flex: 1 1 auto;", rule, StringComparison.Ordinal);
        Assert.Contains("max-height: 100%;", rule, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", rule, StringComparison.Ordinal);
        Assert.Contains("overflow: auto;", rule, StringComparison.Ordinal);
        Assert.Contains("scrollbar-gutter: stable;", rule, StringComparison.Ordinal);
    }

    /// <summary>
    /// The chapter sits inside the Chapters tab, so the pane's height has to pass
    /// through the tab strip's three wrappers to reach the document that scrolls.
    /// Left as blocks, they grow to the chapter's length, the pane clips them, and
    /// a long chapter has no scrollbar and no way to its end.
    /// </summary>
    [Fact]
    public void Architecture_tabs_hand_the_pane_height_down_to_the_document()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));

        var tabs = RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 > .tabs {");
        Assert.Contains("display: flex;", tabs, StringComparison.Ordinal);
        Assert.Contains("flex-direction: column;", tabs, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", tabs, StringComparison.Ordinal);

        var panels = RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 .tabs__panels {");
        Assert.Contains("display: flex;", panels, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", panels, StringComparison.Ordinal);

        // Scoped past `hidden`: a display rule on every panel would draw the
        // inactive tab's panel under the active one.
        var panel = RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 .tabs__panel:not([hidden]) {");
        Assert.Contains("display: flex;", panel, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chapter_shown_through_the_file_view_is_framed_once()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));

        var cardRuleStart = css.IndexOf(".design-token,\n.folder-section {", StringComparison.Ordinal);
        Assert.True(cardRuleStart >= 0, "The knowledge card rule should still exist for the documents that are lists of files rather than one file.");

        var cardRuleEnd = css.IndexOf("}\n", cardRuleStart, StringComparison.Ordinal);
        Assert.True(cardRuleEnd > cardRuleStart, "The knowledge card rule should be complete.");

        var cardRule = css[cardRuleStart..cardRuleEnd];

        // The architecture article holds a file view on every render, and the file
        // view draws its own edge, so a card here is a card around a card.
        Assert.DoesNotContain(".devbook-document", cardRule, StringComparison.Ordinal);
    }

    [Fact]
    public void Devbook_body_constrains_tall_panels_to_the_available_pane_height()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var ruleStart = css.IndexOf(".devbook-stack__body {", StringComparison.Ordinal);

        Assert.True(ruleStart >= 0, "The Devbook body layout rule should exist.");

        var ruleEnd = css.IndexOf("}\n", ruleStart, StringComparison.Ordinal);
        Assert.True(ruleEnd > ruleStart, "The Devbook body layout rule should be complete.");

        var rule = css[ruleStart..ruleEnd];

        Assert.Contains("display: grid;", rule, StringComparison.Ordinal);
        Assert.Contains("flex: 1 1 auto;", rule, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", rule, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", rule, StringComparison.Ordinal);
        Assert.Contains("align-items: stretch;", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("align-items: start;", rule, StringComparison.Ordinal);
    }

    /// <summary>
    /// The body is the library's split with the menu in its start pane, so the
    /// reader can widen a menu whose titles ended in an ellipsis. The split's grid
    /// gives the columns, so the body fixes none; its panes clip and leave the
    /// scrolling to the menu and the section, as when both were the body's own
    /// columns; a body with no menu folds the start pane and the edge away; and a
    /// narrow window or pane stacks the menu above the chapter with no edge to drag.
    /// </summary>
    [Fact]
    public void The_devbook_body_is_the_menu_split_and_hides_its_edge_when_stacked()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));

        var body = RuleBody(css, ".devbook-stack__body {\n");
        Assert.DoesNotContain("grid-template-columns", body, StringComparison.Ordinal);
        Assert.DoesNotContain("minmax(10rem, 16rem)", css, StringComparison.Ordinal);

        var start = RuleBody(css, ".devbook-stack__body > .split-pane__start {\n");
        Assert.Contains("grid-template-rows: minmax(0, 1fr);", start, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", start, StringComparison.Ordinal);

        var end = RuleBody(css, ".devbook-stack__body > .split-pane__end {\n");
        Assert.Contains("display: flex;", end, StringComparison.Ordinal);
        Assert.Contains("flex-direction: column;", end, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", end, StringComparison.Ordinal);

        Assert.Contains("display: none;", RuleBody(css, ".devbook-stack__body--without-menu > .split-pane__start,\n.devbook-stack__body--without-menu > .split-pane__separator {"), StringComparison.Ordinal);
        Assert.Contains("grid-column: 1;", RuleBody(css, ".devbook-stack__body--without-menu > .split-pane__end {"), StringComparison.Ordinal);

        var window = Block(css, "@media (max-width: 900px) {");
        Assert.Contains("grid-template-columns: minmax(0, 1fr);", RuleBody(window, ".devbook-stack__body {"), StringComparison.Ordinal);
        Assert.Contains("grid-column: 1;", RuleBody(window, ".devbook-stack__body > .split-pane__start,\n    .devbook-stack__body > .split-pane__end {"), StringComparison.Ordinal);
        Assert.Contains("display: none;", RuleBody(window, ".devbook-stack__body > .split-pane__separator {"), StringComparison.Ordinal);

        var pane = Block(css, "@container devbook-stack (max-width: 40rem) {");
        const string withMenu = ".devbook-stack__body:not(.devbook-stack__body--without-menu)";
        Assert.Contains("grid-template-rows: auto minmax(0, 1fr);", RuleBody(pane, withMenu + " {"), StringComparison.Ordinal);
        Assert.Contains("grid-row: 1;", RuleBody(pane, withMenu + " > .split-pane__start {"), StringComparison.Ordinal);
        Assert.Contains("grid-row: 2;", RuleBody(pane, withMenu + " > .split-pane__end {"), StringComparison.Ordinal);
        Assert.Contains("display: none;", RuleBody(pane, withMenu + " > .split-pane__separator {"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The surface's columns are SplitPanes: a folded column, and a chapter with no
    /// panel, has no edge; stacked, no split has one and both panes share the one
    /// column.
    /// </summary>
    [Fact]
    public void The_architecture_surface_splits_drop_their_edge_when_folded_solo_or_stacked()
    {
        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));

        Assert.Contains("grid-template-columns: 1.5rem 0 minmax(0, 1fr);", RuleBody(components, "\n.c4-zoom-split--folded {"), StringComparison.Ordinal);
        Assert.Contains("grid-template-columns: minmax(0, 1fr) 0 1.5rem;", RuleBody(components, "\n.c4-zoom-split--folded.split-pane--end {"), StringComparison.Ordinal);
        Assert.Contains(
            "display: none;",
            RuleBody(components, ".c4-zoom-split--folded > .split-pane__separator,\n.c4-zoom-split--solo > .split-pane__separator,\n.c4-zoom-split--solo > .split-pane__end {"),
            StringComparison.Ordinal);

        var narrow = Block(components, "@container c4-zoom-surface (max-width: 60rem) {");
        Assert.Contains("grid-template-columns: minmax(0, 1fr);", RuleBody(narrow, ".c4-zoom-split,\n    .c4-zoom-split--folded.split-pane--end {"), StringComparison.Ordinal);
        Assert.Contains("grid-column: 1;", RuleBody(narrow, ".c4-zoom-split > .split-pane__start,\n    .c4-zoom-split > .split-pane__end {"), StringComparison.Ordinal);
        Assert.Contains("display: none;", RuleBody(narrow, ".c4-zoom-split > .split-pane__separator {"), StringComparison.Ordinal);

        var stack = Block(css, "@container devbook-stack (max-width: 60rem) {");
        Assert.Contains(
            "display: none;",
            RuleBody(stack, ".arc42-surface .arc42-devbook-layout > .split-pane__separator,\n    .arc42-surface__chapters > .split-pane__separator {"),
            StringComparison.Ordinal);
    }

    /// <summary>The outer split's floor holds the content's floor, the right column's
    /// minimum and 1.5rem for the edge between them, so the right column gives way first.</summary>
    [Fact]
    public void On_the_architecture_surface_the_right_column_yields_before_the_navigation()
    {
        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));

        Assert.Equal(15, C4SurfaceColumns.PanelMinRem);
        Assert.Contains("--pane-min-width: 22rem;", RuleBody(components, "\n.c4-zoom-split {\n"), StringComparison.Ordinal);
        Assert.Contains("--pane-min-width: 38.5rem;", RuleBody(components, "\n.c4-zoom-split--outer {\n"), StringComparison.Ordinal);
    }

    /// <summary>Its own rule follows the split's at equal specificity, so a template in it
    /// would win over the width the reader set.</summary>
    [Fact]
    public void The_architecture_surface_leaves_its_columns_to_the_split()
    {
        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));

        Assert.DoesNotContain("grid-template-columns", RuleBody(components, "\n.c4-zoom-explorer__surface {\n"), StringComparison.Ordinal);
    }

    /// <summary>The round fold handle overhangs its column.</summary>
    [Fact]
    public void The_architecture_surface_panes_do_not_clip_the_fold_handle()
    {
        var components = NormalizeLineEndings(File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")));

        Assert.Contains("overflow: visible;", RuleBody(components, "\n.c4-zoom-split > .split-pane__start,\n.c4-zoom-split > .split-pane__end {"), StringComparison.Ordinal);
    }

    /// <summary>The measure is on the text blocks, so a table, a code block and a
    /// paragraph holding a picture keep the full column.</summary>
    [Fact]
    public void On_the_architecture_surface_the_measure_caps_prose_and_nothing_else()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));

        const string blocks = ".arc42-surface .devbook-document :is(.md-p, .md-list, .md-quote, .devbook-p, .devbook-list, .devbook-quote):not(:has(.devbook-c4-embed, .md-image))";
        var rule = RuleBody(css, blocks + ",\n");
        Assert.Contains("max-width: 70ch;", rule, StringComparison.Ordinal);
        Assert.Contains(".arc42-surface .arc42-decision__headline", rule, StringComparison.Ordinal);
        Assert.Contains(".arc42-surface .arc42-decision__consequences", rule, StringComparison.Ordinal);

        Assert.DoesNotContain("max-width", RuleBody(css, ".devbook-stack__section > .devbook-pane--arc42 .arc42-surface .arc42-devbook-layout {\n"), StringComparison.Ordinal);
    }

    /// <summary>The rules that find the architecture surface through the body's
    /// children reach it through the split's end pane, where the sections now sit.</summary>
    [Fact]
    public void The_architecture_surface_rule_reaches_the_section_through_the_split()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookCss()));

        Assert.Contains(
            "gap: var(--spacing-sm);",
            RuleBody(css, ".devbook-stack:has(> .devbook-stack__body > .split-pane__end > .devbook-stack__section > .devbook-pane--arc42 > .arc42-surface) {"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("> .devbook-stack__body > .devbook-stack__section", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Devbook_menu_content_aligns_to_the_top()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));
        var ruleStart = css.IndexOf(".devbook-stack__menu {", StringComparison.Ordinal);

        Assert.True(ruleStart >= 0, "The Devbook menu rule should exist.");

        var ruleEnd = css.IndexOf("}\n", ruleStart, StringComparison.Ordinal);
        Assert.True(ruleEnd > ruleStart, "The Devbook menu rule should be complete.");

        var rule = css[ruleStart..ruleEnd];

        Assert.Contains("display: grid;", rule, StringComparison.Ordinal);
        Assert.Contains("align-content: start;", rule, StringComparison.Ordinal);
        Assert.Contains("grid-auto-rows: max-content;", rule, StringComparison.Ordinal);
    }
    /// <summary>
    /// The Tools pane used to be docked to the right of the side stack, capped at
    /// 36rem so it did not stretch into a full-width horizontal pane when Backlog
    /// was hidden. It is a full-screen surface now, so that cap is not narrowed —
    /// it is meaningless, and the rule that carried it is gone. What replaces it is
    /// the containment the surface needs instead: the panel inside owns the
    /// scrollbar, so the header holding the control that closes the surface cannot
    /// be scrolled out of reach.
    /// </summary>
    [Fact]
    public void A_full_screen_surface_gives_its_panel_the_scrollbar()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindAppCss()));

        Assert.DoesNotContain(".side-pane-stack--right-docked", css, StringComparison.Ordinal);
        Assert.DoesNotContain(".side-pane-stack > .tools-panel", css, StringComparison.Ordinal);

        var surfaceStart = css.IndexOf(".workspace-surface {", StringComparison.Ordinal);
        Assert.True(surfaceStart >= 0, "A takeover needs a rule that fills the area below the header.");

        var surfaceEnd = css.IndexOf("}\n", surfaceStart, StringComparison.Ordinal);
        Assert.True(surfaceEnd > surfaceStart, "The takeover rule should be complete.");

        var surface = css[surfaceStart..surfaceEnd];

        Assert.Contains("flex: 1 1 auto;", surface, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", surface, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", surface, StringComparison.Ordinal);

        var panelStart = css.IndexOf(".workspace-surface > .tools-panel,", StringComparison.Ordinal);
        Assert.True(panelStart >= 0, "Both surface panels should share the scroll container rule.");

        var panelEnd = css.IndexOf("}\n", panelStart, StringComparison.Ordinal);
        Assert.True(panelEnd > panelStart, "The surface panel rule should be complete.");

        var panel = css[panelStart..panelEnd];

        Assert.Contains(".workspace-surface > .dashboard-panel", panel, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", panel, StringComparison.Ordinal);
        Assert.Contains("overflow: auto;", panel, StringComparison.Ordinal);
    }

    /// <summary>
    /// The workspace is the pane row and nothing else. The roadmap used to sit above
    /// the panes in a track capped at three tenths of the screen; it is a takeover of
    /// its own now, so the workspace grid has one row and no variant for a band.
    /// </summary>
    [Fact]
    public void The_workspace_is_the_pane_row_alone()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindAppCss()));
        var workspace = RuleBody(css, ".workspace {");

        Assert.Contains("grid-template-rows: minmax(0, 1fr);", workspace, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(workspace, "grid-template-rows:"));
        Assert.Contains("min-height: 0;", workspace, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", workspace, StringComparison.Ordinal);

        Assert.DoesNotContain("fit-content(30%)", css, StringComparison.Ordinal);
        Assert.DoesNotContain(".workspace--no-roadmap", css, StringComparison.Ordinal);
    }

    /// <summary>
    /// The roadmap fills its surface, and the scrollbar is the chart's: the view and
    /// the cell the chart is drawn in both clip, and hand their height down through
    /// zero-minimum tracks to the chart's frame, which is what scrolls. So the heading
    /// and the filters stay on screen whatever the plan's length.
    /// </summary>
    [Fact]
    public void The_roadmap_fills_its_view_and_scrolls_inside_the_chart()
    {
        var shell = NormalizeLineEndings(File.ReadAllText(FindAppCss()));

        // The roadmap is a view in the pane row's main column now, and fills it.
        var view = RuleBody(shell, ".roadmap-view {");
        Assert.Contains("min-height: 0;", view, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", view, StringComparison.Ordinal);
        Assert.Contains("flex: 1 1 auto;", RuleBody(shell, ".roadmap-view > .roadmap-band {"), StringComparison.Ordinal);

        // The band inside it is the Roadmap module's, and so are its rules.
        var css = NormalizeLineEndings(File.ReadAllText(FindRoadmapCss()));

        var band = RuleBody(css, "\n.roadmap-band {");
        Assert.Contains("min-height: 0;", band, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", band, StringComparison.Ordinal);

        var body = RuleBody(css, ".roadmap-band__body {");
        Assert.Contains("grid-template-rows: minmax(0, 1fr);", body, StringComparison.Ordinal);
        Assert.Contains("min-height: 0;", body, StringComparison.Ordinal);

        var content = RuleBody(css, ".roadmap-band__content {");
        Assert.Contains("grid-template-rows: minmax(0, 1fr);", content, StringComparison.Ordinal);
        Assert.Contains("align-content: stretch;", content, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", content, StringComparison.Ordinal);

        var chart = RuleBody(css, ".roadmap-band__timeline {");
        Assert.Contains("grid-template-rows: auto minmax(0, 1fr);", chart, StringComparison.Ordinal);

        var frame = RuleBody(css, ".roadmap-band__timeline .roadmap-timeline__frame {");
        Assert.Contains("min-height: 0;", frame, StringComparison.Ordinal);
        // The frame scrolls nothing itself; the track does, in both directions.
        Assert.DoesNotContain("overflow-y", frame, StringComparison.Ordinal);

        // `auto`, not `scroll`: a plan that fits shows no scrollbar at all.
        var track = RuleBody(css, ".roadmap-band__timeline .roadmap-timeline__scroll {");
        Assert.Contains("overflow-y: auto;", track, StringComparison.Ordinal);
    }

    /// <summary>
    /// A plan taller than the band keeps its horizontal scrollbar and its week ruler in
    /// view. When the frame scrolled the rows, the scrollbar sat under the last lane and
    /// the ruler above the first. The track scrolls both ways instead, the ruler sticks to
    /// its top, and the names column scrolls with it — hiding its own scrollbar, and padded
    /// by the track's scrollbar height so both end on the same lane.
    /// </summary>
    [Fact]
    public void The_roadmap_keeps_its_horizontal_scrollbar_and_week_ruler_in_view()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindRoadmapCss()));

        var sidebar = RuleBody(css, ".roadmap-band__timeline .roadmap-timeline__sidebar {");
        Assert.Contains("overflow-y: auto;", sidebar, StringComparison.Ordinal);
        Assert.Contains("scrollbar-width: none;", sidebar, StringComparison.Ordinal);
        Assert.Contains("padding-bottom: var(--roadmap-scrollbar-height, 0px);", sidebar, StringComparison.Ordinal);

        var ruler = RuleBody(
            css,
            ".roadmap-band__timeline .roadmap-timeline__axis,\n.roadmap-band__timeline .roadmap-timeline__sidebar-axis {");
        Assert.Contains("position: sticky;", ruler, StringComparison.Ordinal);
        Assert.Contains("top: 0;", ruler, StringComparison.Ordinal);
    }

    /// <summary>
    /// The unplanned work is a column beside the chart while there is any, scrolling on
    /// its own so neither can push the other off the surface — and under the chart,
    /// capped, on a window too narrow for two columns.
    /// </summary>
    [Fact]
    public void The_unplanned_work_sits_beside_the_chart_and_scrolls_on_its_own()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindRoadmapCss()));

        Assert.Contains(
            "grid-template-columns: minmax(0, 1fr) 22rem;",
            RuleBody(css, ".roadmap-band__body--with-shelf {"),
            StringComparison.Ordinal);

        var shelf = RuleBody(css, ".roadmap-band__shelf {");
        Assert.Contains("min-height: 0;", shelf, StringComparison.Ordinal);
        Assert.Contains("overflow-y: auto;", shelf, StringComparison.Ordinal);

        var narrow = Block(css, "@media (max-width: 72rem) {");
        Assert.Contains(".roadmap-band__body--with-shelf {\n        grid-template-columns: minmax(0, 1fr);", narrow, StringComparison.Ordinal);
        Assert.Contains("max-height: 40vh;", narrow, StringComparison.Ordinal);

        // A surface of its own has the whole height, so the short-window steps that
        // dropped the band's description and then the band are gone.
        Assert.DoesNotContain("@media (max-height: 34rem)", css, StringComparison.Ordinal);
        Assert.DoesNotContain("@media (max-height: 34rem)", File.ReadAllText(FindAppCss()), StringComparison.Ordinal);
    }

    private static string RuleBody(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");

        return css[start..css.IndexOf("}\n", start, StringComparison.Ordinal)];
    }

    /// <summary>
    /// A cap measured off the viewport overruns the row it is in by however tall
    /// whatever sits above it is; the row's own height is the honest ceiling. The
    /// side-pane stack carried that cap until the Devbook took the screen and the
    /// stack went; the Devbook's menu carries it still, inside its surface.
    /// </summary>
    [Fact]
    public void The_devbook_menu_is_capped_by_its_row_rather_than_the_viewport()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindDevbookPaneCss()));

        Assert.DoesNotContain(".side-pane-stack", NormalizeLineEndings(File.ReadAllText(FindAppCss())), StringComparison.Ordinal);

        foreach (var selector in new[] { ".devbook-stack__menu {" })
        {
            var ruleStart = css.IndexOf(selector, StringComparison.Ordinal);
            Assert.True(ruleStart >= 0, $"{selector} should still exist.");

            var ruleEnd = css.IndexOf("}\n", ruleStart, StringComparison.Ordinal);
            Assert.True(ruleEnd > ruleStart, $"{selector} should be complete.");

            var rule = css[ruleStart..ruleEnd];

            Assert.Contains("max-height: 100%;", rule, StringComparison.Ordinal);
            Assert.DoesNotContain("100vh", rule, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Active_repository_scope_chip_keeps_readable_brand_state()
    {
        var css = NormalizeLineEndings(File.ReadAllText(FindAppCss()));

        var scopeRuleStart = css.IndexOf(".chip--scope {", StringComparison.Ordinal);
        var activeScopeRuleStart = css.IndexOf(".chip--scope.chip--active {", StringComparison.Ordinal);

        Assert.True(scopeRuleStart >= 0, "Repository scope chips should have their own base surface rule.");
        Assert.True(activeScopeRuleStart > scopeRuleStart,
            "The selected repository scope chip must override the base scope background so inverse text is not rendered on a dark surface.");

        var activeScopeRuleEnd = css.IndexOf("}\n", activeScopeRuleStart, StringComparison.Ordinal);
        Assert.True(activeScopeRuleEnd > activeScopeRuleStart, "The selected repository scope chip rule should be complete.");

        var activeScopeRule = css[activeScopeRuleStart..activeScopeRuleEnd];

        Assert.Contains("background: var(--color-primary);", activeScopeRule, StringComparison.Ordinal);
        Assert.Contains("color: var(--color-text-inverse);", activeScopeRule, StringComparison.Ordinal);
        Assert.Contains("border-color: var(--color-primary);", activeScopeRule, StringComparison.Ordinal);
    }

    /// <summary>The body of the at-rule opened by <paramref name="opening"/>, read
    /// by counting braces rather than by stopping at the first <c>}</c> — inside an
    /// at-rule the first closing brace belongs to a rule within it, not to the
    /// query, so the sibling helpers' <c>IndexOf("}\n")</c> would cut it short.</summary>
    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");

        var depth = 0;

        for (var index = start + opening.Length - 1; index < css.Length; index++)
        {
            if (css[index] == '{')
            {
                depth++;
            }
            else if (css[index] == '}' && --depth == 0)
            {
                return css[start..index];
            }
        }

        Assert.Fail($"{opening} is never closed.");
        return string.Empty;
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;

        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0;
             index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n");

    private static string FindAppCss() =>
        RepositoryRoot.File("src", "App", "Backlog.Desktop.UI", "wwwroot", "app.css");

    private static string FindDevbookPaneCss() =>
        RepositoryRoot.File("src", "Modules", "Devbook", "Backlog.Modules.Devbook.UI", "wwwroot", "devbook-pane.css");

    private static string FindDevbookCss() =>
        RepositoryRoot.File("src", "Modules", "Devbook", "Backlog.Modules.Devbook.UI", "wwwroot", "devbook.css");

    private static string FindRoadmapCss() =>
        RepositoryRoot.File("src", "Modules", "Work", "Backlog.Modules.Work.UI", "wwwroot", "roadmap.css");
}
