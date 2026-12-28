using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.FileSystem;
using Microsoft.Data.Sqlite;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The atlas out of the generated database.
///
/// <para>The graph is stored once, unprojected, so the scope that used to be a
/// file is applied while reading. Two things are worth holding here and neither is
/// visible from the map itself: that a folder scope keeps the boundary nodes its
/// outbound references reach, exactly as the scoped <c>graph.json</c> did, and that
/// a repository with no database still says the index has not been generated rather
/// than drawing an empty map. That message is the one rung of ADR 0089 §8's ladder a
/// reader is meant to see, and slice 4's search-unavailable state is modelled on
/// it.</para>
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookAtlasDatabaseTests : IDisposable
{
    private static readonly DevbookAtlasScope DomainScope = new("domain", "Domain", ".domain");

    private readonly TemporaryDirectory _temp = new("backlog-atlas-database-tests");

    [Fact]
    public async Task A_folder_scope_draws_from_the_database_and_keeps_its_boundary_nodes()
    {
        var source = Arrange(withDatabase: true);
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(DomainScope, null, TestContext.Current.CancellationToken);

        Assert.True(graph.Available);
        Assert.Null(graph.Message);

        // The file and its two chapters, plus the .arc42 chapter one of them depends
        // on, which comes in as a stub rather than as a member of the scope. The
        // .tech chapter it also depends on is left out: the atlas does not draw the
        // technology stack.
        Assert.Equal(4, graph.Nodes.Count);

        var boundary = Assert.Single(graph.Nodes, node => node.OutOfScope);
        Assert.Equal(".arc42/04-solution-strategy.md#technology-choices", boundary.Id);
        Assert.Equal("Architecture", boundary.Folder);

        var edge = Assert.Single(graph.Edges);
        Assert.Equal(".domain/inbox/domain.md#inbox", edge.Source);
        Assert.Equal(".arc42/04-solution-strategy.md#technology-choices", edge.Target);
    }

    [Fact]
    public async Task The_whole_repository_scope_keeps_every_folder_but_the_technology_stack()
    {
        var source = Arrange(withDatabase: true);
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(DevbookAtlasScope.All, null, TestContext.Current.CancellationToken);

        Assert.True(graph.Available);
        Assert.Equal(4, graph.Nodes.Count);
        Assert.DoesNotContain(graph.Nodes, node => node.OutOfScope);
        Assert.Equal(["Architecture", "Domain"], graph.Nodes.Select(node => node.Folder).Distinct().Order());
    }

    /// <summary>
    /// The atlas is the one knowledge consumer that does not fall back to Markdown,
    /// and that is correct: a map of the references between chapters cannot be
    /// drawn from the handful of files on screen. So it says what is missing.
    /// </summary>
    [Fact]
    public async Task With_no_database_and_no_committed_graph_the_atlas_says_the_index_is_not_generated()
    {
        var source = Arrange(withDatabase: false);
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(DomainScope, null, TestContext.Current.CancellationToken);

        Assert.False(graph.Available);
        Assert.Empty(graph.Nodes);
        Assert.Contains("has not been built yet", graph.Message);
    }

    [Fact]
    public async Task The_database_is_read_before_a_committed_graph()
    {
        var source = Arrange(withDatabase: true);
        WriteGraph(".domain");
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(DomainScope, null, TestContext.Current.CancellationToken);

        Assert.True(graph.Available);
        Assert.DoesNotContain(graph.Nodes, node => node.Id == CommittedNode);
    }

    [Theory]
    [InlineData(".domain", ".domain")]
    [InlineData(null, "")]
    public async Task With_no_database_a_committed_graph_is_drawn(string? folderKey, string graphFolder)
    {
        var source = Arrange(withDatabase: false);
        WriteGraph(graphFolder);
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(new DevbookAtlasScope("scope", "Scope", folderKey), null, TestContext.Current.CancellationToken);

        Assert.True(graph.Available);
        Assert.Equal(CommittedNode, Assert.Single(graph.Nodes).Id);
    }

    [Fact]
    public async Task A_folder_the_repository_does_not_have_is_not_available()
    {
        var source = Arrange(withDatabase: false);
        var service = new DevbookAtlasService(source, new DevbookGraphDocuments(source));

        var graph = await service.ReadAsync(new DevbookAtlasScope("design", "Design", ".design"), null, TestContext.Current.CancellationToken);

        Assert.False(graph.Available);
        Assert.Equal("Design is not available for this repository.", graph.Message);
    }

    /// <summary>A chapter only the committed graph names, so a test can tell which source
    /// the map came from.</summary>
    private const string CommittedNode = ".domain/committed.md";

    private void WriteGraph(string folder)
    {
        var meta = Path.Combine(_temp.Path, folder, "_meta");
        Directory.CreateDirectory(meta);
        File.WriteAllText(Path.Combine(meta, "graph.json"), $$"""
            { "elements": { "nodes": [ { "data": { "id": "{{CommittedNode}}", "label": "Committed", "folder": "domain", "type": "file", "status": "active", "path": "{{CommittedNode}}" } } ], "edges": [] } }
            """);
    }

    private IDevbookFolderSource Arrange(bool withDatabase)
    {
        Directory.CreateDirectory(_temp.Combine(".domain"));
        Directory.CreateDirectory(_temp.Combine(".tech"));

        if (withDatabase) WriteDatabase();

        return new FixedDevbookFolderSource(_temp.Path);
    }

    private void WriteDatabase()
    {
        var databasePath = DevbookDatabaseLocation.ForRepositoryRoot(_temp.Path)!;
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString());

        connection.Open();
        Execute(connection, "PRAGMA journal_mode = WAL");

        // The schema both writers load (tools/devbook/devbook-schema.sql), not a copy.
        Execute(connection, DevbookDatabaseSchema.Ddl);
        Execute(
            connection,
            $"INSERT INTO meta (key, value) VALUES ('schemaVersion', '{DevbookDatabaseSchema.Version}')");

        Execute(connection, """
            INSERT INTO node (id, type, label, folder, path, slug, level, line, status, out_of_scope, effort, kind, version, issue)
            VALUES ('.domain/inbox/domain.md', 'file', 'domain.md', 'domain', '.domain/inbox/domain.md',
                    NULL, NULL, NULL, NULL, 0, NULL, NULL, NULL, NULL),
                   ('.domain/inbox/domain.md#inbox', 'chapter', 'Inbox', 'domain', '.domain/inbox/domain.md',
                    'inbox', 2, 7, 'active', 0, NULL, NULL, NULL, NULL),
                   ('.domain/inbox/domain.md#capture', 'chapter', 'Capture', 'domain', '.domain/inbox/domain.md',
                    'capture', 2, 21, 'draft', 0, NULL, NULL, NULL, NULL),
                   ('.arc42/04-solution-strategy.md#technology-choices', 'chapter', 'Technology Choices', 'arc42', '.arc42/04-solution-strategy.md',
                    'technology-choices', 2, 5, 'active', 0, NULL, NULL, NULL, NULL),
                   ('.tech/shared.md#net', 'chapter', '.NET', 'tech', '.tech/shared.md',
                    'net', 2, 3, 'adopted', 0, NULL, NULL, NULL, NULL)
            """);

        Execute(connection, """
            INSERT INTO edge (id, type, source, target)
            VALUES ('contains-1', 'contains', '.domain/inbox/domain.md', '.domain/inbox/domain.md#inbox'),
                   ('contains-2', 'contains', '.domain/inbox/domain.md', '.domain/inbox/domain.md#capture'),
                   ('depends-1', 'depends-on', '.domain/inbox/domain.md#inbox', '.tech/shared.md#net'),
                   ('depends-2', 'depends-on', '.domain/inbox/domain.md#inbox', '.arc42/04-solution-strategy.md#technology-choices')
            """);

        SqliteConnection.ClearPool(connection);
        connection.Close();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>The devbook folders of one repository on disk, with nothing else
    /// the port can do — no settings file, no clone, no branch snapshot.</summary>
    // Differs from StubFolderSource: resolves the current layout of one repository on disk.
    private sealed class FixedDevbookFolderSource(string root) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public string StorageDirectory => root;

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) =>
            [new(".domain", "Domain", ".domain"), new(".tech", "Technology", ".tech")];

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
        {
            var setting = Folders(repositoryAlias).FirstOrDefault(folder => folder.Key == key);

            return setting is null
                ? DevbookFolderLocation.Unavailable(key, "Not configured.")
                : new DevbookFolderLocation(
                    key,
                    true,
                    null,
                    "JSdotNet/Backlog",
                    setting,
                    Path.Combine(root, setting.DefaultRelativePath),
                    root);
        }

        public void NotifyContentChanged()
        {
        }
    }
}
