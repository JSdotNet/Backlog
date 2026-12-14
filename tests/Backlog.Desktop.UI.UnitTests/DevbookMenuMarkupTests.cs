using AngleSharp.Dom;
using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class DevbookMenuTreeViewTests
{
    [Fact]
    public void Domain_heading_has_single_open_in_vscode_action_and_nested_rows_have_none()
    {
        using var context = new BunitContext();
        var root = BuildDomainTree();

        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.IsNodeSelected, _ => false)
            .Add(view => view.IsNodeExpanded, node => node.Kind == DevbookMenuNodeKind.Folder)
            .Add(view => view.NodeClass, _ => "devbook-menu__item")
            .Add(view => view.IsFolderOpening, _ => false));

        Assert.Single(component.FindAll("[data-testid='devbook-open-vscode-button']"));
        Assert.Single(component.FindAll(".devbook-stack__menu-heading [data-testid='devbook-open-vscode-button']"));
        Assert.Empty(component.FindAll(".devbook-menu__row [data-testid='devbook-open-vscode-button']"));

        var labels = component.FindAll(".devbook-menu__label").Select(label => label.TextContent.Trim()).ToArray();
        Assert.Contains("Intake", labels);
        Assert.Contains("Domain", labels);
        Assert.Contains("Specs", labels);
    }

    [Fact]
    public void Menu_keeps_error_between_heading_and_tree_and_preserves_callbacks()
    {
        using var context = new BunitContext();
        var root = BuildDomainTree();
        DevbookMenuNode? opened = null;
        DevbookMenuNode? selected = null;

        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.OpenErrorMessage, "Open failed")
            .Add(view => view.IsNodeSelected, _ => false)
            .Add(view => view.IsNodeExpanded, node => node.Kind == DevbookMenuNodeKind.Folder)
            .Add(view => view.NodeClass, _ => "devbook-menu__item")
            .Add(view => view.IsFolderOpening, _ => false)
            .Add(view => view.OnOpenFolder, (DevbookMenuNode node) => opened = node)
            .Add(view => view.OnNodeSelected, (DevbookMenuNode node) => selected = node));

        var nav = component.Find("nav.devbook-stack__menu");
        var children = nav.Children.OfType<IElement>().ToArray();
        var headingIndex = Array.FindIndex(children, child => child.ClassList.Contains("devbook-stack__menu-heading"));
        var errorIndex = Array.FindIndex(children, child => string.Equals(child.GetAttribute("data-testid"), "devbook-menu-open-error", StringComparison.Ordinal));
        var treeIndex = Array.FindIndex(children, child => child.ClassList.Contains("devbook-menu"));

        Assert.True(headingIndex >= 0);
        Assert.True(errorIndex > headingIndex);
        Assert.True(treeIndex > errorIndex);

        component.Find(".devbook-stack__menu-heading [data-testid='devbook-open-vscode-button']").Click();
        Assert.Same(root, opened);

        var nestedNode = component.FindAll(".devbook-menu__row button").Single(button => button.TextContent.Contains("Domain", StringComparison.Ordinal));
        nestedNode.Click();
        Assert.Equal("intake/domain.md", selected?.Path);
    }

    /// <summary>A scenarios file's row carries the scenario glyph and one dot for all
    /// its journeys in the leading mark column — never run when any journey is, in the
    /// dot's precedence; every other row carries no mark.</summary>
    [Fact]
    public void A_scenarios_file_row_carries_the_scenario_glyph_and_its_journeys_state_dot()
    {
        using var context = new BunitContext();
        var root = BuildDomainTree();
        var file = Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioPageParser.ParseFile(
            "# Specs\n\n## Done\n\n```meta\ntype: scenario\n```\n\n### Done\n- **Then** it is done\n\n" +
            "## Undone\n\n```meta\ntype: scenario\n```\n\n### Undone\n- **Then** it is undone\n",
            ".devbook/domain/intake/specs/spec.md");
        var catalog = new DevbookScenarioCatalog(
        [
            new DevbookScenario(file.Scenarios[0], "intake/specs/spec.md", "00000000", null, Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioState.Passed, "unused"),
            new DevbookScenario(file.Scenarios[1], "intake/specs/spec.md", "00000000", null, Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioState.NeverRun, "unused")
        ]);

        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.IsNodeExpanded, node => node.Kind == DevbookMenuNodeKind.Folder)
            .Add(view => view.NodeMark, node => catalog.ForPath(node.Path) is { Count: > 0 } found && node.Kind != DevbookMenuNodeKind.Folder
                ? builder =>
                {
                    builder.OpenComponent<DevbookScenarioMark>(0);
                    builder.AddComponentParameter(1, nameof(DevbookScenarioMark.Journeys), found);
                    builder.CloseComponent();
                }
                : null));

        var mark = Assert.Single(component.FindAll("[data-testid='devbook-scenario-mark']"));
        Assert.Equal("done undone", mark.GetAttribute("data-journeys"));
        Assert.Single(mark.QuerySelectorAll(".devbook-type-marker--scenario"));
        Assert.Equal("never-run", mark.QuerySelector("[data-testid='devbook-scenario-dot']")!.GetAttribute("data-state"));
        Assert.Equal("Scenario never run", mark.QuerySelector("[data-testid='devbook-scenario-dot']")!.GetAttribute("aria-label"));
    }

    /// <summary>requirements.md#requirement-a-scenarios-files-dot-shows-its-worst-journey.</summary>
    [Fact]
    public void One_journey_never_run()
    {
        // Given: a scenarios file whose journeys passed, failed and never ran.
        using var context = new BunitContext();
        var root = BuildDomainTree();
        var file = Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioPageParser.ParseFile(
            "# Specs\n\n## Done\n\n```meta\ntype: scenario\n```\n\n### Done\n- **Then** it is done\n\n" +
            "## Broken\n\n```meta\ntype: scenario\n```\n\n### Broken\n- **Then** it breaks\n\n" +
            "## Undone\n\n```meta\ntype: scenario\n```\n\n### Undone\n- **Then** it is undone\n",
            ".devbook/domain/intake/specs/spec.md");
        var catalog = new DevbookScenarioCatalog(
        [
            new DevbookScenario(file.Scenarios[0], "intake/specs/spec.md", "00000000", null, Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioState.Passed, "unused"),
            new DevbookScenario(file.Scenarios[1], "intake/specs/spec.md", "00000000", null, Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioState.Failed, "unused"),
            new DevbookScenario(file.Scenarios[2], "intake/specs/spec.md", "00000000", null, Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios.ScenarioState.NeverRun, "unused")
        ]);

        // When
        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.IsNodeExpanded, node => node.Kind == DevbookMenuNodeKind.Folder)
            .Add(view => view.NodeMark, node => catalog.ForPath(node.Path) is { Count: > 0 } found && node.Kind != DevbookMenuNodeKind.Folder
                ? builder =>
                {
                    builder.OpenComponent<DevbookScenarioMark>(0);
                    builder.AddComponentParameter(1, nameof(DevbookScenarioMark.Journeys), found);
                    builder.CloseComponent();
                }
                : null));

        // Then
        var dot = Assert.Single(component.FindAll("[data-testid='devbook-scenario-dot']"));
        Assert.Equal("never-run", dot.GetAttribute("data-state"));
        Assert.Equal("Scenario never run", dot.GetAttribute("aria-label"));
    }

    /// <summary>A kind row in the Domain menu shows how many pages it holds
    /// at its far edge, read as part of its name.</summary>
    [Fact]
    public void A_counted_row_shows_its_count_after_its_label()
    {
        using var context = new BunitContext();
        var split = new DevbookMenuNode("financieel/features.geld-eruit.md", "Geld eruit", "financieel/features.geld-eruit.md", DevbookMenuNodeKind.File, "domain", [], true);
        var features = new DevbookMenuNode("financieel/features.md", "Features", "financieel/features.md", DevbookMenuNodeKind.File, "domain", [split], true) { Count = 1 };
        var root = new DevbookMenuNode("domain", "Domain", "domain", DevbookMenuNodeKind.Folder, "domain", [features], true);

        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.IsNodeExpanded, _ => true));

        var count = Assert.Single(component.FindAll("[data-testid='devbook-menu-count']"));
        Assert.Equal("devbook-menu__trail", count.ParentElement!.ClassName);
        var button = count.ParentElement!.ParentElement!;
        var accessibleName = string.Concat(button.ChildNodes
            .Where(node => node is not IElement element || !element.HasAttribute("aria-hidden"))
            .Select(node => node.TextContent));
        Assert.Equal("Features, 1 item", accessibleName.Trim());
    }

    [Fact]
    public void The_devbook_menu_draws_no_marks()
    {
        // The type marks belong to the file view alone: the document header and the
        // chapter headings. A menu row's visible label already says which file it
        // is, and the glyph beside it was a second column of chrome saying the
        // same thing — so a `.domain` folder, the one area whose files ever had
        // a mark, renders every row as plain label.
        using var context = new BunitContext();

        var root = MarkedDomainTree();
        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Domain")
            .Add(view => view.RootFolder, root)
            .Add(view => view.Nodes, root.Children)
            .Add(view => view.IsNodeExpanded, node => node.Kind == DevbookMenuNodeKind.Folder));

        Assert.Empty(component.FindAll(".devbook-menu__mark"));
        Assert.Empty(component.FindAll(".devbook-type-marker"));

        // Eight rows — the context map, the folder and its six files — and every
        // one reads out as its label and nothing else.
        var rows = component.FindAll(".devbook-menu__row button");
        Assert.Equal(8, rows.Count);
        Assert.Equal("Context Map", rows[0].TextContent);
    }

    [Fact]
    public void A_row_takes_its_icon_from_its_path_and_never_from_its_label()
    {
        // A chapter shows a humanized title, so only its path can say it is
        // Markdown. A folder's path may be its index.md, and it is still a folder.
        using var context = new BunitContext();
        var chapter = new DevbookMenuNode("05", "Building block view", ".arc42/05-building-block-view.md", DevbookMenuNodeKind.File, "arc42", [], true);
        var config = new DevbookMenuNode("cfg", "Configuration", ".devbook/config.json", DevbookMenuNodeKind.File, "arc42", [], true);
        var folder = new DevbookMenuNode("adr", "Decisions", ".arc42/adr/index.md", DevbookMenuNodeKind.Folder, "arc42", [chapter, config], true);

        var component = context.Render<DevbookMenuTreeView>(parameters => parameters
            .Add(view => view.HeadingLabel, "Architecture")
            .Add(view => view.Nodes, new[] { folder })
            .Add(view => view.IsNodeExpanded, _ => true));

        var rows = component.FindAll(".devbook-menu__row button");
        Assert.Equal(3, rows.Count);
        Assert.NotNull(rows[0].QuerySelector(".devbook-menu__icon svg.folder-icon"));
        Assert.Empty(rows[0].QuerySelectorAll(".file-type-icon"));
        Assert.Equal("text", rows[1].QuerySelector(".devbook-menu__icon svg.file-type-icon")!.GetAttribute("data-file-type"));
        Assert.Equal("json", rows[2].QuerySelector(".devbook-menu__icon svg.file-type-icon")!.GetAttribute("data-file-type"));
        Assert.Equal("Building block view", rows[1].TextContent);
    }

    /// <summary>A `.domain` folder as the Devbook menu builds one: the context
    /// map at the root and one bounded context's six files under it, each of a
    /// kind the type marker has a glyph for.</summary>
    private static DevbookMenuNode MarkedDomainTree()
    {
        DevbookMenuNode File(string path, string label) =>
            new(path, label, path, DevbookMenuNodeKind.File, "domain", [], true);

        var inbox = new DevbookMenuNode("inbox", "Inbox", "inbox", DevbookMenuNodeKind.Folder, "domain",
        [
            File("inbox/domain.md", "Domain"),
            File("inbox/model.md", "Model"),
            File("inbox/features.md", "Features"),
            File("inbox/flow.md", "Flow"),
            File("inbox/dependencies.md", "Dependencies"),
            File("inbox/naming.md", "Naming")
        ], true);

        return new DevbookMenuNode("domain", "Domain", "domain", DevbookMenuNodeKind.Folder, "domain",
            [File("context-map.md", "Context Map"), inbox], true);
    }

    private static DevbookMenuNode BuildDomainTree()
    {
        var domainDoc = new DevbookMenuNode("intake/domain.md", "Domain", "intake/domain.md", DevbookMenuNodeKind.File, "domain", [], true);
        var specsDoc = new DevbookMenuNode("intake/specs/spec.md", "Specs", "intake/specs/spec.md", DevbookMenuNodeKind.File, "domain", [], true);
        var specsFolder = new DevbookMenuNode("intake/specs", "Specs", "intake/specs", DevbookMenuNodeKind.Folder, "domain", [specsDoc], true);
        var intakeFolder = new DevbookMenuNode("intake", "Intake", "intake", DevbookMenuNodeKind.Folder, "domain", [domainDoc, specsFolder], true);
        var contextMap = new DevbookMenuNode("context-map.md", "Context Map", "context-map.md", DevbookMenuNodeKind.File, "domain", [], true);

        return new DevbookMenuNode("domain", "Domain", "domain", DevbookMenuNodeKind.Folder, "domain", [contextMap, intakeFolder], true);
    }
}
