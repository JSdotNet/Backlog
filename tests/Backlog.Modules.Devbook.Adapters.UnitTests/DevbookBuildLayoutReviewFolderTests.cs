using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Adapters.Sqlite.Building;

namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// A review folder is read in the pane and never indexed (local ADR 0077 §4): the
/// derived database stays the devbook's, so search, the atlas and the parity with
/// the reference builder see only the sections. Asserted on the walk the builder
/// fingerprints and on the graph it builds, for a folder that looks like a devbook
/// — <c>defaults/arc42/…</c> beside the real <c>.devbook/arc42</c>.
/// </summary>
public sealed class DevbookBuildLayoutReviewFolderTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-build-layout-review");

    [Fact]
    public void The_devbook_layout_indexes_no_review_folder()
    {
        Write(".devbook/arc42/05-building-block-view.md", "# Building blocks\n");
        WriteReviewFolder();

        var layout = DevbookBuildLayout.Discover(_temp.Path);

        Assert.Equal([".devbook/arc42"], layout.Folders);
        AssertNothingUnder("defaults/", layout);
        Assert.Null(layout.FolderKindForPath("defaults/arc42/adr/0001-use-sqlite.md"));
    }

    [Fact]
    public void The_root_layout_indexes_no_review_folder()
    {
        Write(".arc42/05-building-block-view.md", "# Building blocks\n");
        WriteReviewFolder();

        var layout = DevbookBuildLayout.Discover(_temp.Path);

        Assert.Equal([".arc42"], layout.Folders);
        AssertNothingUnder("defaults/", layout);
        Assert.Null(layout.FolderKindForPath("defaults/arc42/adr/0001-use-sqlite.md"));
    }

    /// <summary>A review folder shaped like a devbook: sections, a decision record,
    /// and a loose file.</summary>
    private void WriteReviewFolder()
    {
        Write("defaults/arc42/05-building-block-view.md", "# Default building blocks\n");
        Write("defaults/arc42/adr/0001-use-sqlite.md", "# ADR 0001: Use SQLite\n");
        Write("defaults/domain/context-map.md", "# Default context map\n");
        Write("defaults/guide.md", "# Guide\n");
    }

    private void AssertNothingUnder(string prefix, DevbookBuildLayout layout)
    {
        var inputs = DevbookDatabaseBuilder.InputsText(_temp.Path, layout).TrimEnd('\n').Split('\n');
        Assert.Contains(inputs, line => line.Contains("05-building-block-view.md", StringComparison.Ordinal));
        Assert.DoesNotContain(inputs, line => line.StartsWith(prefix, StringComparison.Ordinal));

        var graph = DevbookGraphBuilder.Build(_temp.Path, layout);
        Assert.NotEmpty(graph.Nodes);
        Assert.DoesNotContain(graph.Nodes, node => node.Path?.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal) == true);
    }

    private void Write(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose() => _temp.Dispose();
}
