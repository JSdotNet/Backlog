using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests.FileSystem;

/// <summary>Where a scope's committed graph is found on disk, against a real
/// repository folder.</summary>
public sealed class DevbookGraphDocumentsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devbook-graph-documents-tests");

    [Fact]
    public void A_folder_scope_reads_the_graph_in_that_folder()
    {
        WriteGraph("root", "_meta");
        WriteGraph("domain", ".domain", "_meta");

        Assert.Equal(new DevbookGraphDocument(true, "domain"), Read(".domain", (".domain", ".domain")));
    }

    [Fact]
    public void A_folder_scope_with_no_graph_is_available_without_one()
    {
        WriteGraph("root", "_meta");

        Assert.Equal(new DevbookGraphDocument(true, null), Read(".domain", (".domain", ".domain")));
    }

    [Fact]
    public void A_folder_that_does_not_resolve_is_not_available()
    {
        Assert.Equal(new DevbookGraphDocument(false, null), Read(".arc42", (".domain", ".domain")));
    }

    [Fact]
    public void The_whole_repository_reads_the_graph_beside_its_folders()
    {
        WriteGraph("root", "_meta");
        WriteGraph("domain", ".domain", "_meta");

        Assert.Equal(new DevbookGraphDocument(true, "root"), Read(null, (".domain", ".domain")));
    }

    [Fact]
    public void The_whole_repository_prefers_the_graph_inside_the_devbook_folder()
    {
        WriteGraph("root", "_meta");
        WriteGraph("devbook", ".devbook", "_meta");

        Assert.Equal(new DevbookGraphDocument(true, "devbook"), Read(null, (".domain", ".devbook/domain")));
    }

    [Fact]
    public void The_whole_repository_looks_above_the_devbook_folder_when_it_holds_no_graph()
    {
        WriteGraph("root", "_meta");

        Assert.Equal(new DevbookGraphDocument(true, "root"), Read(null, (".domain", ".devbook/domain")));
    }

    /// <summary>The instructions resolve a level deeper than the folders at the root, so
    /// the first folder asked is not always the one that leads to the graph.</summary>
    [Fact]
    public void The_whole_repository_tries_every_folder_until_one_leads_to_the_graph()
    {
        WriteGraph("root", "_meta");

        Assert.Equal(
            new DevbookGraphDocument(true, "root"),
            Read(null, ("instructions", ".github/instructions"), (".domain", ".domain")));
    }

    [Fact]
    public void The_whole_repository_with_no_graph_anywhere_is_available_without_one()
    {
        Assert.Equal(new DevbookGraphDocument(true, null), Read(null, (".domain", ".domain")));
    }

    [Fact]
    public void The_whole_repository_with_no_folder_is_not_available()
    {
        Assert.Equal(new DevbookGraphDocument(false, null), Read(null));
    }

    [Fact]
    public void A_folder_that_is_turned_off_does_not_lead_to_the_graph()
    {
        WriteGraph("root", "_meta");
        var documents = new DevbookGraphDocuments(new Folders(_temp.Path, [(".domain", ".domain")], enabled: false));

        Assert.Equal(new DevbookGraphDocument(false, null), documents.Read(null, "backlog"));
    }

    public void Dispose() => _temp.Dispose();

    private DevbookGraphDocument Read(string? folderKey, params (string Key, string Path)[] folders) =>
        new DevbookGraphDocuments(new Folders(_temp.Path, folders, enabled: true)).Read(folderKey, "backlog");

    private void WriteGraph(string text, params string[] folder)
    {
        var path = Path.Combine([_temp.Path, .. folder]);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "graph.json"), text);
    }

    // Differs from StubFolderSource: each folder sits where the test puts it, in either layout.
    private sealed class Folders(string root, (string Key, string Path)[] folders, bool enabled) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void NotifyContentChanged()
        {
        }

        IReadOnlyList<DevbookFolderSetting> IDevbookFolderSource.Folders(string? repositoryAlias) =>
            [.. folders.Select(folder => new DevbookFolderSetting(folder.Key, folder.Key, folder.Path) { Enabled = enabled })];

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
        {
            foreach (var folder in folders)
            {
                if (folder.Key == key)
                    return new DevbookFolderLocation(key, true, null, null, null, Path.GetFullPath(Path.Combine(root, folder.Path)), root);
            }

            return DevbookFolderLocation.Unavailable(key, "Not configured.");
        }
    }
}
