namespace Backlog.UI.Components.UnitTests;

public sealed class TreeViewTests
{
    private static readonly TreeNode Child = TreeNode.Leaf("intake/domain.md", "Domain");
    private static readonly TreeNode Unavailable = TreeNode.Leaf("intake/draft.md", "Draft", available: false, message: "Not written yet");
    private static readonly TreeNode Folder = new("intake", "Intake", TreeNodeKind.Folder, true, null, [Child, Unavailable]);
    private static readonly TreeNode Root = new("domain", "Domain", TreeNodeKind.Folder, true, null, [Folder]);

    [Fact]
    public void Nested_nodes_render_as_a_tree_of_treeitems()
    {
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true);

        Assert.Equal("Devbook chapters", tree.Find("[role='tree']").GetAttribute("aria-label"));
        Assert.Equal("group", tree.Find("[role='tree'] ul").GetAttribute("role"));

        var labels = tree.FindAll("[role='treeitem']").Select(item => item.TextContent.Trim()).ToArray();
        Assert.Contains(labels, label => label.Contains("Intake", StringComparison.Ordinal));
        Assert.Contains(labels, label => label.Contains("Domain", StringComparison.Ordinal));
    }

    [Fact]
    public void Children_only_appear_while_their_parent_is_expanded()
    {
        using var context = new BunitContext();

        var collapsed = Render(context, expanded: _ => false);
        var expanded = Render(context, expanded: _ => true);

        Assert.Equal("false", collapsed.Find("[role='treeitem']").GetAttribute("aria-expanded"));
        Assert.DoesNotContain("Domain", collapsed.Find("[role='tree']").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", expanded.Find("[role='treeitem']").GetAttribute("aria-expanded"));
        Assert.Contains("Domain", expanded.Find("[role='tree']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_selected_node_is_the_one_the_host_says_is_selected()
    {
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true, selected: node => node.Id == Child.Id);
        var selected = tree.FindAll("[role='treeitem']")
            .Where(item => item.GetAttribute("aria-selected") == "true")
            .ToArray();

        Assert.Single(selected);
        Assert.Contains("Domain", selected[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unavailable_node_is_disabled_and_says_why()
    {
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true);
        var draft = tree.FindAll("[role='treeitem']").Single(item => item.TextContent.Contains("Draft", StringComparison.Ordinal));

        Assert.True(draft.HasAttribute("disabled"));
        Assert.Equal("Not written yet", draft.GetAttribute("title"));
    }

    [Fact]
    public void A_message_node_is_text_rather_than_a_control()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { new TreeNode("empty", string.Empty, TreeNodeKind.Message, true, "Nothing here yet") }));

        var message = tree.Find("[role='treeitem']");

        Assert.Equal("p", message.NodeName.ToLowerInvariant());
        Assert.Equal("Nothing here yet", message.TextContent);
    }

    [Fact]
    public void Selecting_a_node_hands_back_the_node_the_host_passed_in()
    {
        // The host keeps its own richer node type and finds it again by identity,
        // so the tree has to return the same instance, not a copy.
        using var context = new BunitContext();
        TreeNode? selected = null;

        var tree = Render(context, expanded: _ => true, onSelected: node => selected = node);
        tree.FindAll("[role='treeitem']").Single(item => item.TextContent.Contains("Domain", StringComparison.Ordinal)).Click();

        Assert.Same(Child, selected);
    }

    [Fact]
    public void Only_a_row_with_children_carries_a_chevron_but_every_row_keeps_the_twisty_column()
    {
        // A leaf keeps the column, empty, so a folder's files line their icons
        // and labels up with the folder's own; only the chevron is the folder's.
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true);

        var folder = tree.FindAll("[role='treeitem']").Single(item => item.TextContent.Contains("Intake", StringComparison.Ordinal));
        var leaf = tree.FindAll("[role='treeitem']").Single(item => item.TextContent.Contains("Domain", StringComparison.Ordinal));

        Assert.Single(folder.QuerySelectorAll(".devbook-menu__twisty svg.devbook-menu__chevron"));

        var empty = Assert.Single(leaf.QuerySelectorAll(".devbook-menu__twisty"));
        Assert.Empty(empty.Children);
        Assert.True(string.IsNullOrWhiteSpace(empty.TextContent));
        Assert.Equal("true", empty.GetAttribute("aria-hidden"));
        Assert.Equal("devbook-menu__twisty", leaf.FirstElementChild?.ClassName);
    }

    [Fact]
    public void A_folder_row_leads_with_the_folder_icon_and_a_file_row_with_its_type()
    {
        // The type comes from FileName, never the label: "Domain" says nothing
        // about the file, its name does.
        using var context = new BunitContext();
        var file = TreeNode.Leaf("intake/settings", "Settings") with { FileName = "intake/appsettings.JSON" };
        var folder = new TreeNode("intake", "Intake", TreeNodeKind.Folder, true, null, [file, TreeNode.Leaf("intake/plain", "Plain")]);

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { folder })
            .Add(v => v.IsNodeExpanded, _ => true));

        var rows = tree.FindAll("[role='treeitem']");
        var folderIcon = Assert.Single(rows[0].QuerySelectorAll(".devbook-menu__icon svg"));
        var fileIcon = Assert.Single(rows[1].QuerySelectorAll(".devbook-menu__icon svg"));
        var plainIcon = Assert.Single(rows[2].QuerySelectorAll(".devbook-menu__icon svg"));

        Assert.Contains("folder-icon", folderIcon.ClassList);
        Assert.Contains("file-type-icon", fileIcon.ClassList);
        Assert.Equal("json", fileIcon.GetAttribute("data-file-type"));
        Assert.Equal("file", plainIcon.GetAttribute("data-file-type"));

        foreach (var row in rows)
        {
            var icon = row.QuerySelector(".devbook-menu__icon")!;
            Assert.Equal("true", icon.GetAttribute("aria-hidden"));
            Assert.Equal("false", icon.QuerySelector("svg")!.GetAttribute("focusable"));
            Assert.True(string.IsNullOrWhiteSpace(icon.TextContent));
            // The icon sits between the twisty column and the label.
            Assert.Equal("devbook-menu__twisty", icon.PreviousElementSibling?.ClassName);
            Assert.Equal("devbook-menu__label", icon.NextElementSibling?.ClassName);
        }

        // Exactly the labels: the icon and the empty twisty add no text, not even whitespace.
        Assert.Equal(["Intake", "Settings", "Plain"], rows.Select(row => row.TextContent));
    }

    [Fact]
    public void A_mark_takes_the_icon_column_in_place_of_the_type_icon()
    {
        // A scenario's glyph already says what the file is; a page icon beside it
        // would say it twice.
        using var context = new BunitContext();
        var marked = TreeNode.Leaf("intake/flow.md", "Flow") with { FileName = "intake/flow.md" };
        var plain = TreeNode.Leaf("intake/notes.md", "Notes") with { FileName = "intake/notes.md" };

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { marked, plain })
            .Add(v => v.NodeMark, node => node.Id == marked.Id
                ? builder => builder.AddMarkupContent(0, "<span data-testid=\"mark\"></span>")
                : null));

        var rows = tree.FindAll("[role='treeitem']");

        Assert.Single(rows[0].QuerySelectorAll(".devbook-menu__mark [data-testid='mark']"));
        Assert.Empty(rows[0].QuerySelectorAll(".devbook-menu__icon"));
        Assert.Empty(rows[0].QuerySelectorAll(".file-type-icon"));

        Assert.Empty(rows[1].QuerySelectorAll(".devbook-menu__mark"));
        Assert.Equal("text", rows[1].QuerySelector(".devbook-menu__icon svg")!.GetAttribute("data-file-type"));
    }

    [Fact]
    public void A_message_row_draws_no_icon()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { new TreeNode("empty", string.Empty, TreeNodeKind.Message, true, "Nothing here yet") }));

        Assert.Empty(tree.FindAll("svg"));
    }

    [Fact]
    public void A_twisty_draws_a_chevron_and_adds_no_text_to_its_row()
    {
        // The row's text is what a host finds it by and what a screen reader
        // reads, so a "+" or "-" would have joined the label in both. The glyph
        // is turned by the stylesheet off aria-expanded, not by a second drawing.
        using var context = new BunitContext();

        foreach (var open in new[] { false, true })
        {
            var tree = Render(context, expanded: _ => open);

            var twisty = tree.Find(".devbook-menu__twisty");
            Assert.Single(twisty.QuerySelectorAll("svg.devbook-menu__chevron"));
            Assert.True(string.IsNullOrWhiteSpace(twisty.TextContent));
            Assert.Equal("true", twisty.GetAttribute("aria-hidden"));
        }
    }

    [Fact]
    public void A_nested_group_carries_its_parents_depth_for_the_indent_guide()
    {
        // The guide is drawn under the parent's twisty, so the group needs the
        // depth its parent row was indented by.
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true);

        Assert.Equal("--devbook-menu-depth: 0", tree.Find("[role='group']").GetAttribute("style"));
    }

    [Fact]
    public void The_class_prefix_renames_every_row_class()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.ClassPrefix, "chapter-menu")
            .Add(v => v.Nodes, new[] { Child }));

        Assert.NotNull(tree.Find("nav.chapter-menu .chapter-menu__heading"));
        Assert.Equal("chapter-menu", tree.Find("[role='tree']").GetAttribute("class"));
        Assert.Equal("chapter-menu__item", tree.Find("[role='treeitem']").GetAttribute("class"));
    }

    [Fact]
    public void Only_an_available_root_folder_gets_the_open_action()
    {
        using var context = new BunitContext();
        TreeNode? opened = null;

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.RootFolder, Root)
            .Add(v => v.Nodes, Root.Children)
            .Add(v => v.OpenButtonTestId, "open-folder")
            .Add(v => v.OnOpenFolder, (TreeNode node) => opened = node));

        tree.Find("[data-testid='open-folder']").Click();

        Assert.Same(Root, opened);
        Assert.Empty(tree.FindAll(".devbook-menu__row [data-testid='open-folder']"));
    }

    /// <summary>
    /// A tree that has not arrived yet is drawn as rows in the shape of one, not
    /// as a sentence saying so. The guidance sends lists and trees to the
    /// skeleton (.devbook/design/interaction-guidelines.md, Loading States), and
    /// a line of grey text on an empty column reads the same as a column that
    /// failed to draw.
    /// </summary>
    [Fact]
    public void Loading_draws_skeleton_rows_rather_than_a_sentence()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.IsLoading, true)
            .Add(v => v.Nodes, new[] { Folder }));

        var placeholder = tree.Find("[data-testid='tree-loading']");

        Assert.Equal("true", placeholder.GetAttribute("aria-hidden"));
        Assert.NotEmpty(placeholder.QuerySelectorAll(".skeleton"));
        Assert.Empty(tree.FindAll("[role='tree']"));
        Assert.DoesNotContain("Loading", tree.Markup, StringComparison.Ordinal);
        Assert.Equal("true", tree.Find("nav").GetAttribute("aria-busy"));
    }

    [Fact]
    public void A_tree_that_has_arrived_is_not_busy()
    {
        using var context = new BunitContext();

        var tree = Render(context, expanded: _ => true);

        Assert.Empty(tree.FindAll("[data-testid='tree-loading']"));
        Assert.Null(tree.Find("nav").GetAttribute("aria-busy"));
    }

    [Fact]
    public void A_trail_sits_after_the_label_and_a_row_without_one_draws_no_wrapper()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { Folder })
            .Add(v => v.IsNodeExpanded, _ => true)
            .Add(v => v.NodeTrail, node => node.Id == Folder.Id ? builder => builder.AddContent(0, "2") : null));

        var trail = Assert.Single(tree.FindAll(".devbook-menu__trail"));
        Assert.Equal("2", trail.TextContent);
        Assert.Equal("devbook-menu__label", trail.PreviousElementSibling?.ClassName);
        Assert.Contains("Intake", trail.ParentElement!.TextContent, StringComparison.Ordinal);
    }

    /// <summary>Beside the row's button, never in it: a button cannot hold another.</summary>
    [Fact]
    public void An_action_is_a_control_of_its_own_beside_the_rows_button()
    {
        using var context = new BunitContext();

        var tree = context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { Folder })
            .Add(v => v.IsNodeExpanded, _ => true)
            .Add(v => v.NodeAction, node => node.Id == Folder.Id ? builder => builder.AddMarkupContent(0, "<button id='act'>2</button>") : null));

        var action = Assert.Single(tree.FindAll(".devbook-menu__action"));
        Assert.Equal("treeitem", action.PreviousElementSibling?.GetAttribute("role"));
        Assert.Null(tree.Find("#act").Closest("[role='treeitem']"));
    }

    private static IRenderedComponent<TreeView> Render(
        BunitContext context,
        Func<TreeNode, bool> expanded,
        Func<TreeNode, bool>? selected = null,
        Action<TreeNode>? onSelected = null) =>
        context.Render<TreeView>(parameters => parameters
            .Add(v => v.Nodes, new[] { Folder })
            .Add(v => v.IsNodeExpanded, expanded)
            .Add(v => v.IsNodeSelected, selected ?? (_ => false))
            .Add(v => v.OnNodeSelected, (TreeNode node) => onSelected?.Invoke(node)));
}
