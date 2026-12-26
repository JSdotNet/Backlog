using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// An atlas is drawn from graph rows rather than from the Markdown behind them, so what
/// is worth pinning is the arranging: which edges are drawn, and how the documents come
/// out as a readable handful of clusters.
/// </summary>
public sealed class DevbookAtlasReaderTests
{
    /// <summary>Two folders, and one link of each kind the generator writes.</summary>
    private static DevbookAtlasGraph Read() => DevbookAtlasReader.Read(
        [
            Node(".domain/tasks/domain.md", "Tasks Domain", "domain", "file", "active", ".domain/tasks/domain.md"),
            Node(".domain/tasks/domain.md#entries", "Entries", "domain", "chapter", "draft", ".domain/tasks/domain.md"),
            Node(".domain/tasks/model.md", "Tasks Model", "domain", "file", "draft", ".domain/tasks/model.md"),
            Node(".domain/inbox/domain.md", "Inbox Domain", "domain", "file", "active", ".domain/inbox/domain.md"),
            Node(".domain/inbox/domain.md#capture", "Capture", "domain", "chapter", "proposed", ".domain/inbox/domain.md"),
            Node(".domain/context-map.md", "Context Map", "domain", "file", "active", ".domain/context-map.md"),
            Node(".arc42/05-building-block-view.md#backlog", "Backlog Building Block", "arc42", "chapter", "active", ".arc42/05-building-block-view.md", outOfScope: true)
        ],
        [
            new("contains", ".domain/tasks/domain.md", ".domain/tasks/domain.md#entries"),
            new("contains", ".domain/inbox/domain.md", ".domain/inbox/domain.md#capture"),
            new("related", ".domain/tasks/domain.md", ".domain/inbox/domain.md"),
            new("related", ".domain/inbox/domain.md", ".domain/tasks/domain.md"),
            new("depends-on", ".domain/tasks/model.md", ".domain/context-map.md"),
            new("implements", ".domain/tasks/domain.md", ".arc42/05-building-block-view.md#backlog"),
            new("related", ".domain/context-map.md", ".domain/nowhere.md")
        ]);

    private static DevbookAtlasSourceNode Node(string id, string label, string folder, string type, string status, string path, bool outOfScope = false) =>
        new(id, label, folder, type, status, path, outOfScope);

    /// <summary><c>contains</c> is the hierarchy, not a relationship. Drawing it
    /// would put an edge between every chapter and its own file — most of the
    /// graph, saying what the clustering already says.</summary>
    [Fact]
    public void The_hierarchy_is_never_drawn()
    {
        var graph = Read();

        Assert.DoesNotContain(graph.Edges, edge => edge.Kind == "contains");
        Assert.Contains(graph.Edges, edge => edge.Kind == "related");
        Assert.Contains(graph.Edges, edge => edge.Kind == "depends-on");
    }

    /// <summary><c>implements</c> belonged to the retiring <c>.backlog</c> folder,
    /// and contract 16 stopped drawing it. An index that still carries one keeps it
    /// out of the picture rather than claiming a relationship the convention no
    /// longer does.</summary>
    [Fact]
    public void An_implements_edge_is_no_longer_drawn()
    {
        var graph = Read();

        Assert.DoesNotContain(graph.Edges, edge => edge.Kind == "implements");
        Assert.DoesNotContain(graph.Edges, edge => edge.Target == ".arc42/05-building-block-view.md#backlog");
    }

    /// <summary><c>related</c> is written on both chapters, so the same pair
    /// arrives twice and would be drawn at double weight.</summary>
    [Fact]
    public void A_link_written_from_both_ends_is_drawn_once()
    {
        var graph = Read();

        var between = graph.Edges.Count(edge =>
            (edge.Source == ".domain/tasks/domain.md" && edge.Target == ".domain/inbox/domain.md")
            || (edge.Source == ".domain/inbox/domain.md" && edge.Target == ".domain/tasks/domain.md"));

        Assert.Equal(1, between);
    }

    /// <summary>There is no second end to draw it to.</summary>
    [Fact]
    public void A_link_to_something_the_index_does_not_describe_is_dropped()
    {
        var graph = Read();

        Assert.DoesNotContain(graph.Edges, edge => edge.Target == ".domain/nowhere.md");
    }

    /// <summary>The folders are the clusters — grouping by document would be hundreds
    /// of them.</summary>
    [Fact]
    public void The_nodes_group_by_folder()
    {
        var graph = Read();

        Assert.Equal("Domain", NodeFor(graph, ".domain/tasks/domain.md").Group);
        Assert.Equal("Architecture", NodeFor(graph, ".arc42/05-building-block-view.md#backlog").Group);
        Assert.Equal(2, graph.GroupCount);
    }

    /// <summary>Every group gets an index, and every node an ordinal within it, so
    /// the layout is the same twice for the same graph.</summary>
    [Fact]
    public void Groups_and_ordinals_are_assigned_so_the_picture_is_repeatable()
    {
        var first = Read();
        var second = Read();

        Assert.Equal(
            first.Nodes.Select(node => (node.Id, node.Group, node.GroupIndex, node.Ordinal)),
            second.Nodes.Select(node => (node.Id, node.Group, node.GroupIndex, node.Ordinal)));

        foreach (var group in first.Nodes.GroupBy(node => node.Group, StringComparer.Ordinal))
        {
            Assert.Equal([.. Enumerable.Range(0, group.Count())], [.. group.Select(node => node.Ordinal).Order()]);
        }
    }

    [Fact]
    public void Degrees_are_counted_from_the_drawn_edges_only()
    {
        var graph = Read();

        // One `related` (deduplicated) out; nothing in. The `contains` edge to its
        // own chapter is not counted, and neither is the `implements` edge, which
        // is no longer drawn.
        var backlog = NodeFor(graph, ".domain/tasks/domain.md");

        Assert.Equal(1, backlog.OutDegree);
        Assert.Equal(0, backlog.InDegree);

        Assert.Equal(1, NodeFor(graph, ".domain/context-map.md").InDegree);
    }

    /// <summary>The folders' vocabularies sit side
    /// by side, and one shared list would have to be wrong about one of them:
    /// <c>proposed</c> is a real status in <c>.domain</c> and no status at all in
    /// <c>.tech</c>.</summary>
    [Fact]
    public void Each_node_wears_the_tone_its_own_folders_vocabulary_gives_it()
    {
        var graph = Read();

        Assert.Equal(
            DevbookStatus.Vocabulary(DevbookFolder.Domain).SlugFor("proposed"),
            NodeFor(graph, ".domain/inbox/domain.md#capture").ToneSlug);

        Assert.Equal(
            DevbookStatus.Vocabulary(DevbookFolder.Arc42).SlugFor("active"),
            NodeFor(graph, ".arc42/05-building-block-view.md#backlog").ToneSlug);
    }

    /// <summary>A node the index flagged is carried through, because the sheet
    /// says so rather than leaving the reader at a dead end.</summary>
    [Fact]
    public void A_node_from_outside_the_scope_is_kept_and_flagged()
    {
        var graph = Read();

        var outside = Assert.Single(graph.Nodes, node => node.OutOfScope);

        Assert.Equal(".arc42/05-building-block-view.md#backlog", outside.Id);
        Assert.Equal("Architecture", outside.Folder);
    }

    [Fact]
    public void An_index_that_names_no_documents_says_so()
    {
        var graph = DevbookAtlasReader.Read([], []);

        Assert.False(graph.Available);
        Assert.NotNull(graph.Message);
        Assert.Empty(graph.Nodes);
    }

    private static DevbookAtlasNode NodeFor(DevbookAtlasGraph graph, string id) =>
        Assert.Single(graph.Nodes, node => node.Id == id);
}
