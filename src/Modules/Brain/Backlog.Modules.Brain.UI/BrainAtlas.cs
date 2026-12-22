using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Brain.UI;

/// <summary>The Brain's atlas (local ADR 0092 §10): its notes and links from the Brain's own database, each <c>repo:</c> link an edge to a repository chapter
/// node labelled with its alias and dashed where this machine cannot follow it (<see cref="BrainRepoLinkResolver"/>). No Brain, no database, or one that
/// will not open says so rather than drawing an empty map; nothing is read from or written to a repository.</summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#atlas-edges.</remarks>
public sealed class BrainAtlas(IDevbookFolderSource repositories)
{
    public Task<DevbookAtlasGraph> ReadBrainAsync(IBrainFolderSource brain, CancellationToken cancellationToken = default) =>
        ReadBrainAsync(brain, DatabaseFor, cancellationToken);

    /// <summary>Where a Brain folder's database is: the app's storage, unless a
    /// test points it at a scratch folder.</summary>
    internal Func<string, string?> DatabaseFor { get; init; } = BrainDatabaseLocation.ForBrainFolder;

    /// <param name="brain">The Brain, asked for its folder on every read so a
    /// moved setting is followed at once.</param>
    /// <param name="databaseFor">Where that folder's database is.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    internal Task<DevbookAtlasGraph> ReadBrainAsync(IBrainFolderSource brain, Func<string, string?> databaseFor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(databaseFor);

        var scope = DevbookAtlasScope.Brain;
        if (brain.BrainRoot is not { Length: > 0 } root)
        {
            return Task.FromResult(DevbookAtlasGraph.Unavailable(scope, NoBrainFolder));
        }

        return Task.Run(() => ReadBrain(scope, root, databaseFor), cancellationToken);
    }

    private DevbookAtlasGraph ReadBrain(DevbookAtlasScope scope, string root, Func<string, string?> databaseFor)
    {
        try
        {
            using var database = DevbookDatabase.TryOpen(databaseFor(root));
            if (database is null) return DevbookAtlasGraph.Unavailable(scope, BrainIndexMissing);

            var nodes = database.Nodes()
                .Select(node => new DevbookAtlasSourceNode(
                    node.Id,
                    node.Label ?? string.Empty,
                    node.Folder ?? string.Empty,
                    node.Type,
                    node.Status ?? string.Empty,
                    node.Path ?? string.Empty,
                    node.OutOfScope))
                .ToList();

            var edges = database.Edges()
                .Select(edge => new DevbookAtlasSourceEdge(edge.Type, edge.Source, edge.Target))
                .ToList();

            var resolver = new BrainRepoLinkResolver(repositories);
            return BrainAtlasReader.ReadBrain(scope, nodes, edges, resolver.Resolve);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            // Busy, or replaced by a rebuild under the read. The next change asks
            // again.
            return DevbookAtlasGraph.Unavailable(scope, $"The Brain atlas could not be read: {ex.Message}");
        }
    }

    /// <summary>The Lobes atlas: the Brain and the devbook of every registered repository in one graph, read from their databases alone, each <c>repo:</c>
    /// link resolved as the Brain atlas resolves it and drawn to its chapter node, or into a ghost devbook for an unregistered alias. No Brain folder or
    /// index says so; a repository with no index is still a scope, unavailable, holding only the chapters the notes name.</summary>
    /// <remarks>Rule: .devbook/domain/brain/features.md#lobes-atlas.</remarks>
    /// <param name="brain">The Brain, asked for its folder on every read.</param>
    /// <param name="repositoryAliases">The registered repositories that have a devbook, in the order their scopes are offered.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public Task<DevbookLobesGraph> ReadLobesAsync(IBrainFolderSource brain, IReadOnlyList<string> repositoryAliases, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(repositoryAliases);

        if (brain.BrainRoot is not { Length: > 0 } root)
        {
            return Task.FromResult(DevbookLobesGraph.Unavailable(NoBrainFolder));
        }

        return Task.Run(() => ReadLobes(root, brain.Areas(), repositoryAliases, DatabaseFor, cancellationToken), cancellationToken);
    }

    private DevbookLobesGraph ReadLobes(string root, IReadOnlyList<BrainArea> declared, IReadOnlyList<string> repositoryAliases, Func<string, string?> databaseFor, CancellationToken cancellationToken)
    {
        try
        {
            BrainLobesNotes brain;
            using (var database = DevbookDatabase.TryOpen(databaseFor(root)))
            {
                if (database is null) return DevbookLobesGraph.MissingBrainIndex(BrainIndexMissing);

                var para = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var values in database.Attributes("para"))
                {
                    if (values.FirstOrDefault() is { Length: > 0 } value) para[values.Key] = value;
                }

                brain = new BrainLobesNotes(
                    DevbookAtlasService.SourceNodes(database.Nodes()),
                    DevbookAtlasService.SourceEdges(database.Edges()),
                    para,
                    [.. database.Outline(DevbookDatabaseSchema.RepositoryScope)
                        .Where(row => row.Type == "area")
                        .Select(row => row.Path)],
                    declared,
                    DevbookAtlasService.IndexedAt(database));
            }

            var devbookAtlas = new DevbookAtlasService(repositories);
            var devbooks = new List<DevbookLobesDevbookSource>();
            foreach (var alias in repositoryAliases.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                devbooks.Add(devbookAtlas.ReadLobesDevbook(alias));
            }

            return BrainLobesReader.Read(brain, devbooks, new BrainRepoLinkResolver(repositories).Resolve);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            return DevbookLobesGraph.Unavailable($"The Lobes atlas could not be read: {ex.Message}");
        }
    }

    /// <summary>What the Brain atlas says while no Brain folder is set.</summary>
    internal const string NoBrainFolder = "No Brain folder is set, so there is no Brain to map.";

    /// <summary>What the Brain atlas says before the Brain's index exists.</summary>
    internal const string BrainIndexMissing =
        "The Brain atlas needs the Brain's index, which has not been built yet. Backlog builds it in the background when the Brain is opened — try again in a moment.";
}
