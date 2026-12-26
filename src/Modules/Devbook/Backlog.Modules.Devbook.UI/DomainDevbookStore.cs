using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.Devbook.Chapters;
using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;

namespace Backlog.Desktop.UI.Devbook;

public sealed class DomainDevbookStore : IDisposable
{
    private readonly IDevbookFolderSource source;

    /// <summary>Every document parsed so far, kept while its file stays as it
    /// was — see <see cref="DevbookFileCache{T}"/>. The index already spares this
    /// store the corpus on load; this spares it the same context's six files on
    /// every return to the Domain tab, and the context map on every load.</summary>
    private readonly DevbookFileCache<DomainDevbookDocument> _documents = new();

    public DomainDevbookStore(IDevbookFolderSource source)
    {
        this.source = source;
        this.source.Changed += _documents.Clear;
    }

    /// <summary>Lets go of the folder source. The store is a singleton and so is
    /// the source, so nothing leaks in the app — but a host that tears its
    /// container down, as the tests do, must find no handler left behind.</summary>
    public void Dispose() => source.Changed -= _documents.Clear;

    private static readonly Regex Heading = new("^(#{1,6})[ \\t]+(.+?)\\s*$", RegexOptions.Compiled);
    private static readonly Regex DevbookLink = new("\\.(?:domain|arc42|backlog|tech|design)/[^\\s)`>,]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>
    /// The order a bounded context's files read in, by kind, as <c>devbook-domain.md</c>
    /// gives it, legacy files included. A split file is its base's
    /// kind, so it reads after its base; an invariants subpage is placed after its domain
    /// page by <see cref="InReadingOrder"/>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-the-menu-lists-the-files-in-reading-order</remarks>
    private static readonly DomainDevbookDocumentKind[] ContextReadingOrder =
    [
        DomainDevbookDocumentKind.Context,
        DomainDevbookDocumentKind.Domain,
        DomainDevbookDocumentKind.Other,
        DomainDevbookDocumentKind.Actors,
        DomainDevbookDocumentKind.Features,
        DomainDevbookDocumentKind.Skills,
        DomainDevbookDocumentKind.Requirements,
        DomainDevbookDocumentKind.Invariants,
        DomainDevbookDocumentKind.Model,
        DomainDevbookDocumentKind.Dependencies,
        DomainDevbookDocumentKind.Page
    ];

    /// <summary>The files a split file may be named after —
    /// <c>&lt;file&gt;.&lt;name&gt;.md</c>. <c>context.md</c> never splits (it is the
    /// root, small by construction), and <c>actors.md</c> and
    /// <c>dependencies.md</c> are themselves what <c>context.md</c> splits
    /// into.</summary>
    private static readonly Dictionary<string, DomainDevbookDocumentKind> SplittableFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["domain"] = DomainDevbookDocumentKind.Domain,
        ["features"] = DomainDevbookDocumentKind.Features,
        ["skills"] = DomainDevbookDocumentKind.Skills,
        ["requirements"] = DomainDevbookDocumentKind.Requirements,
        ["invariants"] = DomainDevbookDocumentKind.Invariants,
        ["model"] = DomainDevbookDocumentKind.Model
    };

    /// <summary>Re-published from the folder source so an open panel can reload
    /// when the configured folder moves.</summary>
    public event Action? Changed
    {
        add => source.Changed += value;
        remove => source.Changed -= value;
    }

    public async Task<DomainDevbookView> LoadAsync(string? repositoryAlias = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Prepared rather than resolved: the view walks every context folder,
        // so a branch's domain folder is fetched here, whole, once.
        var location = await source.PrepareContentAsync(".domain", repositoryAlias, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!location.Available || location.FullPath is null)
        {
            return DomainDevbookView.Unavailable(location.Message ?? "Domain is unavailable.");
        }

        var root = location.FullPath;
        // Devbook contract 39 drops context-map.md for the C4 workspace, so a folder
        // without one is a migrated folder, not a broken one: its contexts still load,
        // and the view's ContextMap is the empty document.
        var contextMapPath = Path.Combine(root, "context-map.md");
        var hasContextMap = File.Exists(contextMapPath);

        // On the pool: the caller is a component whose continuation is the
        // dispatcher, and in the desktop host that is the UI thread.
        return await Task.Run(() =>
        {
            // The context map is what the panel opens on, so it is the one document
            // worth reading up front. Everything else waits until a context is
            // selected — see ReadContextsFromIndex.
            var contextMap = hasContextMap
                ? ReadDocument(contextMapPath, root, DomainDevbookDocumentKind.ContextMap)
                : DomainDevbookDocument.Empty;
            // The index answers the fuller question — what is in the folder, in
            // the order the writer derived, and what does it already know about
            // each context — so the files behind the answer never have to be
            // opened at all. The scan is the fallback for a folder with no
            // readable index, and it orders the contexts by the same convention
            // from their names alone, as .tech and .design do.
            var index = DevbookIndexDocument.TryRead(root);
            var contexts = index is null
                ? ReadContexts(root)
                : ReadContextsFromIndex(index, root);
            contexts = [.. contexts.Select(context => context with { MapChapter = MapChapterFor(contextMap, context.Slug) })];
            return new DomainDevbookView(location.ScopeLabel ?? "storage", location.RootPath ?? root, root, null, contextMap, contexts, location.CanEdit, location.RepositoryArchived, location.Branch);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The <c>sync</c> state of every block in one document: where each sits, read
    /// from the Markdown with its page, its context and the context map, and the
    /// direction in force there, read from <paramref name="stated"/> — the
    /// repository's direction map. Read from whatever the folder resolves to,
    /// branch snapshot included. There is no write beside it: a direction is the
    /// map's, and nothing writes <c>sync</c> into a file. The Domain view's As
    /// written reading asks it for the file it shows.
    /// </summary>
    public Task<DevbookSyncReading> ReadSyncAsync(
        string? repositoryAlias,
        string documentPath,
        Func<string, string?> stated,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stated);

        var location = source.Resolve(".domain", repositoryAlias);
        if (!location.Available || location.FullPath is null) return Task.FromResult(DevbookSyncReading.None);

        var folderPath = location.FullPath;
        return Task.Run(() => DevbookSyncReading.Read(folderPath, DevbookFolder.Domain, documentPath, stated), cancellationToken);
    }

    /// <summary>
    /// Builds the bounded contexts from the generated <c>_meta/index.json</c>: slug, name and
    /// status from the index, the documents not read until the context is opened. A context
    /// whose root document changed since the index was written is read for its own name and
    /// status, so an edit is never shown stale.
    /// </summary>
    private IReadOnlyList<DomainDevbookContext> ReadContextsFromIndex(DevbookIndexDocument index, string root)
    {
        var contexts = new List<DomainDevbookContext>();

        foreach (var directory in index.Directories)
        {
            var slug = directory.Name;
            if (string.IsNullOrWhiteSpace(slug)) continue;

            var files = InReadingOrder(directory.Children?.Where(child => child.IsFile) ?? [], child => child.Name).ToList();

            // context.md when the context has one, whatever the outline marked:
            // it is the root document under contract 16, and an outline written
            // before contract 11 marks domain.md instead.
            var rootEntry = files.FirstOrDefault(child => KindFromFile(child.Name) == DomainDevbookDocumentKind.Context)
                ?? directory.RootDocument;
            var fresh = rootEntry is not null && index.IsStale(rootEntry)
                ? ReadDocument(index.FullPath(rootEntry), root, KindFromFile(rootEntry.Name))
                : null;

            var title = fresh?.Title ?? FirstNonEmpty(rootEntry?.Title, directory.Title);
            var displayName = string.IsNullOrWhiteSpace(title)
                ? Humanize(slug)
                : title.Replace("Domain: ", string.Empty, StringComparison.OrdinalIgnoreCase);
            var status = fresh?.Status ?? rootEntry?.StatusOrNone ?? "none";

            contexts.Add(new DomainDevbookContext(slug, displayName, status,
                new LazyDevbookList<DomainDevbookDocument>(() => ReadIndexedDocuments(index, root, files))));
        }

        return contexts;
    }

    private IReadOnlyList<DomainDevbookDocument> ReadIndexedDocuments(DevbookIndexDocument index, string root, IReadOnlyList<DevbookIndexEntry> files) =>
        [.. files.Where(index.Exists).Select(file => ReadDocument(index.FullPath(file), root, KindFromFile(file.Name)))];

    private static string FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate)) ?? string.Empty;

    /// <summary>
    /// Every bounded context by scanning the folder, in the order the folder
    /// convention reads them (<see cref="DevbookReadingConvention"/>): the
    /// context map is the root and is not a context, so the contexts follow by
    /// name — or by number, should a repository number its context folders.
    /// Names only; no <c>_reading-order.json</c> is read (local ADR 0089 §2).
    /// </summary>
    private IReadOnlyList<DomainDevbookContext> ReadContexts(string root)
    {
        var dirs = Directory.EnumerateDirectories(root)
            .Where(p => !Path.GetFileName(p).StartsWith('_') && !Path.GetFileName(p).StartsWith('.'))
            .Select(p => new { Slug = Path.GetFileName(p), Path = p })
            .Where(item => !string.IsNullOrWhiteSpace(item.Slug))
            .ToDictionary(item => item.Slug!, item => item.Path, StringComparer.OrdinalIgnoreCase);
        return [.. DevbookReadingConvention.Order("domain", 0, dirs.Keys).Select(slug => ReadContext(slug, dirs[slug], root))];
    }

    private DomainDevbookContext ReadContext(string slug, string path, string root)
    {
        var docs = EnumerateContextDocuments(path).Select(p => ReadDocument(p, root, KindFromFile(Path.GetFileName(p)))).ToList();
        var rootDocument = ContextRoot(docs);
        var name = rootDocument?.Title.Replace("Domain: ", string.Empty, StringComparison.OrdinalIgnoreCase) ?? Humanize(slug);
        return new DomainDevbookContext(slug, name, rootDocument?.Status ?? "none", docs);
    }

    /// <summary>
    /// The document a context takes its name and status from: <c>context.md</c>,
    /// the root document since contract 11, and <c>domain.md</c> for a context
    /// written before it — then whatever reads first.
    /// </summary>
    internal static DomainDevbookDocument? ContextRoot(IReadOnlyList<DomainDevbookDocument> documents) =>
        documents.FirstOrDefault(document => document.Kind == DomainDevbookDocumentKind.Context)
        ?? documents.FirstOrDefault(document => document.Kind == DomainDevbookDocumentKind.Domain)
        ?? documents.FirstOrDefault();

    /// <summary>
    /// The <c>bounded-context</c> chapter in <c>context-map.md</c> that stands for this
    /// context, or nothing: the one whose <c>related</c> names this <c>context.md</c>, else
    /// the one whose heading slugs to the context folder's name.
    /// </summary>
    internal static DomainDevbookSection? MapChapterFor(DomainDevbookDocument contextMap, string slug)
    {
        var chapters = contextMap.Sections
            .Where(section => section.Metadata.TryGetValue("type", out var type)
                && string.Equals(type.Trim(), "bounded-context", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var contextFile = $"/{slug}/context.md";
        return chapters.FirstOrDefault(section => section.Metadata.TryGetValue("related", out var related)
                && ListValues(related).Any(value => ReferencePath(value).EndsWith(contextFile, StringComparison.OrdinalIgnoreCase)))
            ?? chapters.FirstOrDefault(section => string.Equals(Slug(section.Title), slug, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A reference's path, without its anchor and with <c>/</c>
    /// separators, so a <c>.devbook/domain/…</c> and a <c>.domain/…</c> spelling
    /// both end in the same <c>/&lt;slug&gt;/context.md</c>.</summary>
    private static string ReferencePath(string value)
    {
        var path = value.Replace('\\', '/');
        var hash = path.IndexOf('#');
        return hash < 0 ? path : path[..hash];
    }

    /// <summary>A block value as its entries: <c>[a, b]</c>, <c>a, b</c> — the
    /// flattened shape <see cref="MetadataFence.Flat"/> leaves a list in — or one plain
    /// value.</summary>
    private static IEnumerable<string> ListValues(string value) =>
        value.Trim().Trim('[', ']')
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Trim('"', '\''))
            .Where(entry => entry.Length > 0);

    private static IReadOnlyList<string> EnumerateContextDocuments(string path) =>
        [.. InReadingOrder(
            Directory.EnumerateFiles(path, "*.md", SearchOption.TopDirectoryOnly)
                .Where(file => !Path.GetFileName(file).StartsWith('_')),
            file => Path.GetFileName(file))];

    /// <summary>
    /// A context's files in the convention's reading order (<see cref="ContextReadingOrder"/>):
    /// kind, then the base file ahead of its splits, then filename. Applied to the index's
    /// outline too, since its generator can lag the convention.
    /// </summary>
    internal static IEnumerable<T> InReadingOrder<T>(IEnumerable<T> files, Func<T, string> fileName) =>
        files
            .OrderBy(file => ReadingRank(fileName(file)))
            .ThenBy(file => IsSplitFile(PageOf(fileName(file))) ? 1 : 0)
            .ThenBy(file => PageOf(fileName(file)), StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => IsInvariantsSubpage(fileName(file)) ? 1 : 0);

    /// <summary>Where a file ranks. An invariants subpage is an
    /// <see cref="DomainDevbookDocumentKind.Invariants"/> file that reads with its
    /// domain page, so it ranks as that page does.</summary>
    private static int ReadingRank(string file)
    {
        var kind = IsInvariantsSubpage(file) ? DomainDevbookDocumentKind.Domain : KindFromFile(file);
        var rank = Array.IndexOf(ContextReadingOrder, kind);
        return rank < 0 ? ContextReadingOrder.Length : rank;
    }

    /// <summary>The page a file reads beside: an invariants subpage's domain page
    /// — <c>domain.order.invariants.md</c> is <c>domain.order.md</c>'s — and any
    /// other file itself.</summary>
    private static string PageOf(string file)
    {
        var name = Path.GetFileName(file);
        return IsInvariantsSubpage(name) ? name[..^InvariantsSubpageSuffix.Length] + ".md" : name;
    }

    private const string InvariantsSubpageSuffix = ".invariants.md";

    /// <summary>Whether a file is the invariants subpage of a domain page —
    /// <c>domain.invariants.md</c>, <c>domain.&lt;name&gt;.invariants.md</c>. Since
    /// contract 17 a context's invariants live there rather than in a file of
    /// their own; the trailing <c>.invariants</c> makes the file
    /// <c>type: invariants</c>, not a split of <c>domain.md</c>.</summary>
    internal static bool IsInvariantsSubpage(string file)
    {
        var name = Path.GetFileName(file);
        return name.StartsWith("domain.", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(InvariantsSubpageSuffix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a file is <c>&lt;file&gt;.&lt;name&gt;.md</c> for a file that
    /// splits — <c>domain.order.md</c>, <c>requirements.checkout.md</c>.</summary>
    internal static bool IsSplitFile(string file) => SplitBase(file) is not null;

    private static DomainDevbookDocumentKind? SplitBase(string file)
    {
        var name = Path.GetFileName(file);
        if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var stem = name[..^3];
        var dot = stem.IndexOf('.');
        if (dot <= 0 || dot == stem.Length - 1) return null;

        return SplittableFiles.TryGetValue(stem[..dot], out var kind) ? kind : null;
    }

    /// <summary>
    /// The Markdown of a document <paramref name="view"/> listed, as it is on disk
    /// — for a page that reads its chapters whole rather than as this store's
    /// excerpts: the Domain view's Domain page (local ADR 0090 §4). Read from the
    /// folder the view was prepared from, so a branch snapshot reads the branch.
    /// </summary>
    public static string ReadText(DomainDevbookView view, DomainDevbookDocument document) =>
        File.ReadAllText(FullPath(view, document));

    /// <summary>Where <paramref name="document"/> sits on disk under <paramref name="view"/>'s folder.</summary>
    public static string FullPath(DomainDevbookView view, DomainDevbookDocument document)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(document);

        var within = document.Path.StartsWith(".domain/", StringComparison.OrdinalIgnoreCase)
            ? document.Path[".domain/".Length..]
            : document.Path;
        return Path.Combine(view.RootPath, within.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// Puts repository-relative files of the repository's other devbook folders on disk,
    /// each through the enabled folder whose path it lies under, the innermost: a branch snapshot
    /// fetched the domain folder alone. A clone has every file already, and a path no
    /// folder holds or the branch's listing lacks is not asked for.
    /// </summary>
    public async Task PrepareRepositoryFilesAsync(string? repositoryAlias, IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var folders = source.Folders(repositoryAlias)
            .Where(folder => folder.Enabled)
            .SelectMany(folder => folder.SpelledPaths.Select(path => (folder.Key, Prefix: DevbookPaths.NormalizeKeepingDotFolder(path).TrimEnd('/'))))
            .Where(folder => folder.Prefix.Length > 0)
            .OrderByDescending(folder => folder.Prefix.Length)
            .ToList();

        var byFolder = paths
            .Select(path => DevbookPaths.NormalizeKeepingDotFolder(path))
            .Select(path => (Path: path, Folder: folders.FirstOrDefault(folder => path.StartsWith(folder.Prefix + "/", StringComparison.OrdinalIgnoreCase))))
            .Where(file => file.Folder.Key is not null)
            .GroupBy(file => file.Folder);

        foreach (var group in byFolder)
        {
            var location = await source.PrepareListingAsync(group.Key.Key, repositoryAlias, cancellationToken).ConfigureAwait(false);
            if (!location.Available || location.FullPath is null || location.Source is not DevbookSourceKind.Branch) continue;

            var files = source.FileTree(location);
            var wanted = group
                .Select(file => file.Path[(group.Key.Prefix.Length + 1)..])
                .Where(relative => files.FileExists(Path.Combine(location.FullPath, relative.Replace('/', Path.DirectorySeparatorChar))))
                .ToList();

            if (wanted.Count > 0) await source.PrepareContentAsync(group.Key.Key, repositoryAlias, wanted, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A chapter of the architecture folder beside <paramref name="view"/>'s domain
    /// folder — the first folder of <see cref="ArchitectureFoldersBeside"/> there is — as its repository-relative path, which
    /// a relative link in it resolves against, and its text; <see langword="null"/>
    /// when there is none. Devbook contract 39 moved the published languages and the
    /// strategic rules there, into chapter 8.
    /// </summary>
    public static (string Path, string Text)? ReadArchitectureChapter(DomainDevbookView view, string fileName)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (ArchitectureFoldersBeside(view.RootPath).FirstOrDefault(candidate => Directory.Exists(candidate.FullPath)) is not { Path: { } folder } found) return null;

        var file = Path.Combine(found.FullPath, fileName);
        return File.Exists(file) ? ($"{folder}/{fileName}", File.ReadAllText(file)) : null;
    }

    /// <summary>Every place <see cref="ReadArchitectureChapter"/> looks for <paramref name="fileName"/>,
    /// in the order it looks; none when the view has no folder.</summary>
    public static IReadOnlyList<string> ArchitectureChapterCandidates(DomainDevbookView view, string fileName)
    {
        ArgumentNullException.ThrowIfNull(view);

        return [.. ArchitectureFoldersBeside(view.RootPath).Select(folder => Path.Combine(folder.FullPath, fileName))];
    }

    /// <summary>
    /// Where the architecture folder may sit beside a domain folder, in reading order, each
    /// with its repository-relative path: its names under <c>.devbook/</c>
    /// (<see cref="DevbookPaths.FolderSpellings"/>), then the legacy <c>.arc42</c>. Beside a
    /// legacy <c>.domain</c> the new name is left out: there the parent is the repository's
    /// root, whose own <c>architecture/</c> is no devbook folder.
    /// </summary>
    internal static IReadOnlyList<(string FullPath, string Path)> ArchitectureFoldersBeside(string? domainRoot)
    {
        if (string.IsNullOrEmpty(domainRoot)) return [];

        var full = Path.GetFullPath(domainRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Path.GetDirectoryName(full) is not { } parent) return [];

        var legacy = Path.GetFileName(full).StartsWith('.');
        return
        [
            .. DevbookPaths.FolderSpellings(DevbookPaths.ArchitectureArea)
                .Where(name => !legacy || name != DevbookPaths.ArchitectureFolder)
                .Select(name => (Path.Combine(parent, name), $"{DevbookPaths.DevbookRoot}/{name}")),
            (Path.Combine(parent, $".{DevbookPaths.ArchitectureArea}"), $".{DevbookPaths.ArchitectureArea}"),
        ];
    }

    /// <summary>
    /// The repository's <c>.devbook/config.json</c> beside <paramref name="view"/>'s
    /// folders, whose policy names the testing level the Quality tab reads claims
    /// against when no trace does; null when there is none or it cannot be read.
    /// </summary>
    public static string? ReadDevbookConfig(DomainDevbookView view)
    {
        if (string.IsNullOrWhiteSpace(view.RepositoryRoot)) return null;

        try
        {
            var file = Path.Combine(view.RepositoryRoot, ".devbook", "config.json");
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private DomainDevbookDocument ReadDocument(string path, string root, DomainDevbookDocumentKind kind) =>
        _documents.GetOrAdd(path, () => ParseDocument(path, root, kind));

    private static DomainDevbookDocument ParseDocument(string path, string root, DomainDevbookDocumentKind kind)
    {
        var relative = ".domain/" + Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
        var lines = File.ReadAllText(path).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var title = Path.GetFileName(path);
        var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<DomainDevbookSection>();
        var intro = new List<string>();
        var i = 0;
        while (i < lines.Length)
        {
            var match = Heading.Match(lines[i]);
            if (match.Success && match.Groups[1].Value.Length == 1)
            {
                title = match.Groups[2].Value.Trim();
                i++;
                if (MetadataFence.At(lines, i) is { } titleFence)
                {
                    metadata = titleFence.Flat();
                    i = titleFence.End;
                }

                break;
            }
            i++;
        }

        var sectionStart = -1;
        while (i < lines.Length)
        {
            var match = Heading.Match(lines[i]);
            if (match.Success && match.Groups[1].Value.Length == 2)
            {
                if (sectionStart >= 0) sections.Add(ReadSection(lines, sectionStart, i, relative));
                sectionStart = i;
            }
            else if (sectionStart < 0)
            {
                intro.Add(lines[i]);
            }
            i++;
        }
        if (sectionStart >= 0) sections.Add(ReadSection(lines, sectionStart, lines.Length, relative));

        // A review note under the title is about the document, not in it: its
        // quote, its links and any sample it holds stay out of the summary.
        intro = [.. WithoutAnnotationFences(intro)];
        var diagrams = new List<DomainDevbookDiagram>();
        CollectDiagrams(intro, title, diagrams);
        diagrams.AddRange(sections.SelectMany(s => s.Diagrams));
        var links = new SortedSet<string>(sections.SelectMany(s => s.Links), StringComparer.OrdinalIgnoreCase);
        foreach (var link in metadata.Values.SelectMany(FindLinks)) links.Add(link);
        foreach (var link in FindLinks(string.Join('\n', intro))) links.Add(link);

        return new DomainDevbookDocument(relative, title, kind, Status(metadata), metadata, Quote(intro), diagrams, sections, [.. links])
        {
            Demos = DemosBeside(path, relative)
        };
    }

    /// <summary>
    /// The demos beside a page that pair with it by name
    /// (<see cref="DevbookReadingConvention.DemoPage"/>), spelled as the page is —
    /// <c>.domain/ordering/features.demo.html</c> beside
    /// <c>.domain/ordering/features.md</c>. A demo is not a document: it has no
    /// <c>meta</c> block and no reading position, so it rides on its page rather
    /// than taking a place in the context's list.
    /// </summary>
    private static IReadOnlyList<string> DemosBeside(string path, string relative)
    {
        var directory = Path.GetDirectoryName(path);
        if (directory is null) return [];

        string[] names;
        try
        {
            names = [.. Directory.EnumerateFiles(directory, "*.html", SearchOption.TopDirectoryOnly).Select(file => Path.GetFileName(file))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var prefix = relative[..(relative.LastIndexOf('/') + 1)];
        return [.. DevbookReadingConvention.DemosOf(Path.GetFileName(path), names).Select(name => prefix + name)];
    }
    private static DomainDevbookSection ReadSection(string[] lines, int start, int end, string documentPath)
    {
        var heading = Heading.Match(lines[start]);
        var title = heading.Success ? heading.Groups[2].Value.Trim() : "Section";
        var level = heading.Success ? heading.Groups[1].Value.Length : 2;
        var index = start + 1;
        var fence = MetadataFence.At(lines, index);
        var metadata = fence?.Flat() ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (fence is not null) index = Math.Min(fence.End, end);
        var body = lines[index..end].ToList();
        var diagrams = new List<DomainDevbookDiagram>();
        CollectDiagrams(body, title, diagrams);
        var readable = WithoutFences(body);
        var links = new SortedSet<string>(metadata.Values.SelectMany(FindLinks), StringComparer.OrdinalIgnoreCase);
        foreach (var link in FindLinks(string.Join('\n', readable))) links.Add(link);
        return new DomainDevbookSection(title, level, Status(metadata), metadata, Excerpt(readable), diagrams, [.. links], $"{documentPath}#{Slug(title)}");
    }


    /// <summary>
    /// The <c>mermaid</c> fences in a run of lines, as diagrams. Fences are read by
    /// CommonMark's rule (<see cref="MarkdownFence"/>) and stepped over whole, so a sample
    /// quoted inside an <c>annotation</c> note is never a diagram of the context.
    /// </summary>
    private static void CollectDiagrams(IReadOnlyList<string> lines, string title, ICollection<DomainDevbookDiagram> diagrams)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (MarkdownFence.Open(lines[i]) is not { } fence) continue;
            var code = new List<string>();
            i++;
            while (i < lines.Count && !fence.IsClosedBy(lines[i])) code.Add(lines[i++]);
            if (string.Equals(fence.Language, "mermaid", StringComparison.OrdinalIgnoreCase)) diagrams.Add(new DomainDevbookDiagram(title, MermaidKind(code), string.Join('\n', code), "mermaid"));
        }
    }

    /// <summary>A run of lines with every fence taken out — what an excerpt and
    /// a section's links are read from. That includes every devbook
    /// <c>annotation</c> note: a note is review chatter about the chapter, not the
    /// chapter, and an excerpt quoting a reviewer's question would put it on the
    /// context map as though it were what the context says
    /// (<c>devbook-annotations.md</c>, "An annotation is not chapter
    /// content").</summary>
    private static IReadOnlyList<string> WithoutFences(IReadOnlyList<string> lines) => Without(lines, _ => true);

    /// <summary>A run of lines with only the <c>annotation</c> fences taken out,
    /// for the part of a document read as content with its other fences left in —
    /// the introduction above the first section, whose diagrams, quote and links
    /// are all read from it.</summary>
    private static IReadOnlyList<string> WithoutAnnotationFences(IReadOnlyList<string> lines) =>
        Without(lines, fence => DevbookAnnotationFence.IsAnnotationBlock(fence.Language));

    private static IReadOnlyList<string> Without(IReadOnlyList<string> lines, Func<MarkdownFence, bool> cut)
    {
        var output = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (MarkdownFence.Open(lines[i]) is not { } fence)
            {
                output.Add(lines[i]);
                continue;
            }

            var remove = cut(fence);
            if (!remove) output.Add(lines[i]);
            i++;
            while (i < lines.Count && !fence.IsClosedBy(lines[i]))
            {
                if (!remove) output.Add(lines[i]);
                i++;
            }

            if (i < lines.Count && !remove) output.Add(lines[i]);
        }

        return output;
    }

    private static IReadOnlyList<string> FindLinks(string text) => [.. DevbookLink.Matches(text).Select(m => m.Value.TrimEnd('.', ',', ';', ']')).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string Quote(IEnumerable<string> lines) => string.Join(" ", lines.Select(l => l.Trim()).Where(l => l.StartsWith('>')).Select(l => l.TrimStart('>').Trim()).Where(l => l.Length > 0).Take(2));

    private static string Excerpt(IEnumerable<string> lines) => string.Join(" ", lines.Select(l => l.Trim()).Where(l => l.Length > 0).Where(l => !l.StartsWith('|')).Where(l => !l.StartsWith('#')).Select(l => l.StartsWith('>') ? l.TrimStart('>').Trim() : l.TrimStart('-', '*').Trim()).Where(l => l.Length > 0).Take(3));

    private static string Status(IReadOnlyDictionary<string, string> metadata) => metadata.TryGetValue("status", out var status) && !string.IsNullOrWhiteSpace(status) ? status.Trim().ToLowerInvariant() : "none";

    /// <summary>
    /// What a <c>.domain</c> file is, read off its name; internal so the Devbook menu marks a
    /// row as the panel would. An invariants subpage is
    /// <see cref="DomainDevbookDocumentKind.Invariants"/>, a split file its base's kind, a
    /// pre-contract-11 <c>index.md</c> <see cref="DomainDevbookDocumentKind.Other"/>, and any
    /// other unnamed file an additional page.
    /// </summary>
    internal static DomainDevbookDocumentKind KindFromFile(string file) => Path.GetFileName(file).ToLowerInvariant() switch
    {
        "context-map.md" => DomainDevbookDocumentKind.ContextMap,
        "context.md" => DomainDevbookDocumentKind.Context,
        "domain.md" => DomainDevbookDocumentKind.Domain,
        "actors.md" => DomainDevbookDocumentKind.Actors,
        "features.md" => DomainDevbookDocumentKind.Features,
        "skills.md" => DomainDevbookDocumentKind.Skills,
        "requirements.md" => DomainDevbookDocumentKind.Requirements,
        "invariants.md" => DomainDevbookDocumentKind.Invariants,
        "model.md" => DomainDevbookDocumentKind.Model,
        "dependencies.md" => DomainDevbookDocumentKind.Dependencies,
        "index.md" => DomainDevbookDocumentKind.Other,
        var name when IsInvariantsSubpage(name) => DomainDevbookDocumentKind.Invariants,
        var name when name.EndsWith(".md", StringComparison.Ordinal) => SplitBase(name) ?? DomainDevbookDocumentKind.Page,
        _ => DomainDevbookDocumentKind.Other
    };

    /// <summary>
    /// A document's text as written, by the path a <see cref="DomainDevbookDocument"/>
    /// spells it with (<c>.domain/work/domain.md</c>) under the folder the view was
    /// read from — or null when it is not there. The parsed document keeps only an
    /// excerpt of each chapter; the Domain view's Model page reads the whole of the
    /// domain chapters and the model's relationship notes through this.
    /// </summary>
    public static string? ReadText(DomainDevbookView view, string documentPath)
    {
        const string Prefix = ".domain/";
        if (view.Error is not null || !documentPath.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;

        try
        {
            return WithinRoot(view.RootPath, documentPath[Prefix.Length..]) is { } file && File.Exists(file)
                ? File.ReadAllText(file)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The full path <paramref name="relative"/> names under
    /// <paramref name="root"/>, or null when it leaves the folder — a <c>..</c>
    /// step, or a rooted path such as <c>C:/secret.md</c> that
    /// <see cref="Path.Combine(string, string)"/> would take whole.</summary>
    internal static string? WithinRoot(string root, string relative)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? full
            : null;
    }

    private static string MermaidKind(IReadOnlyList<string> lines)
    {
        var first = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim() ?? "mermaid";
        if (first.StartsWith("classDiagram", StringComparison.OrdinalIgnoreCase)) return "domain model";
        if (first.StartsWith("flowchart", StringComparison.OrdinalIgnoreCase) || first.StartsWith("graph", StringComparison.OrdinalIgnoreCase)) return "context map";
        if (first.StartsWith("stateDiagram", StringComparison.OrdinalIgnoreCase)) return "state flow";
        if (first.StartsWith("sequenceDiagram", StringComparison.OrdinalIgnoreCase)) return "sequence flow";
        return "mermaid";
    }

    private static string Humanize(string slug) => string.Join(' ', slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    /// <summary>The run-collapsing slug the writers find a heading by, not
    /// <see cref="HeadingAnchor.Of"/>: a section's stored address and a reference
    /// written in the collapsed form would change.</summary>
    private static string Slug(string heading) => DevbookHeadingDocument.Slug(heading);
}

/// <param name="CanEdit">Whether this view's documents may be written to; false for a
/// branch snapshot, where the panel offers no status selectors, editor or launchers.</param>
/// <param name="RepositoryArchived">Whether the repository is archived (local ADR 0102 §2):
/// the panel then takes no new remark, which <paramref name="CanEdit"/> does not decide.</param>
/// <param name="Branch">The branch this view was read from, as the remark store
/// keys it: the name for a named-branch snapshot, null for a clone or the default
/// branch (<see cref="DevbookFolderLocation.Branch"/>).</param>
public sealed record DomainDevbookView(string RepositoryLabel, string RepositoryRoot, string RootPath, string? Error, DomainDevbookDocument ContextMap, IReadOnlyList<DomainDevbookContext> Contexts, bool CanEdit = true, bool RepositoryArchived = false, string? Branch = null)
{
    public bool IsReady => Error is null;
    public static DomainDevbookView Unavailable(string error) => new(string.Empty, string.Empty, string.Empty, error, DomainDevbookDocument.Empty, []);
}

/// <param name="MapChapter">The <c>bounded-context</c> chapter in
/// <c>context-map.md</c> that stands for this context, when the map has one —
/// see <see cref="DomainDevbookStore.MapChapterFor"/>. Read with the map, which is
/// read up front, so it costs nothing.</param>
public sealed record DomainDevbookContext(string Slug, string DisplayName, string Status, IReadOnlyList<DomainDevbookDocument> Documents, DomainDevbookSection? MapChapter = null)
{
    /// <summary>The context's root document — <c>context.md</c>, or for a context
    /// written before contract 11, <c>domain.md</c>. Reading it reads the context's
    /// documents, which the index route otherwise defers until they are
    /// shown.</summary>
    public DomainDevbookDocument? RootDocument => DomainDevbookStore.ContextRoot(Documents);
}

public sealed record DomainDevbookDocument(string Path, string Title, DomainDevbookDocumentKind Kind, string Status, IReadOnlyDictionary<string, string> Metadata, string Summary, IReadOnlyList<DomainDevbookDiagram> Diagrams, IReadOnlyList<DomainDevbookSection> Sections, IReadOnlyList<string> Links)
{
    /// <summary>The <c>*.demo.html</c> beside this page that pair with it by
    /// name — <c>features.demo.html</c> with <c>features.md</c>, <c>demo.html</c>
    /// with <c>context.md</c> — spelled as <see cref="Path"/> is.</summary>
    public IReadOnlyList<string> Demos { get; init; } = [];

    /// <summary>Every place the page's own <c>demo</c> field names.</summary>
    public IReadOnlyList<DevbookDemoReference> DemoReferences =>
        DevbookReadingConvention.DemoField(Metadata.GetValueOrDefault("demo"));

    public static DomainDevbookDocument Empty { get; } = new(string.Empty, string.Empty, DomainDevbookDocumentKind.Other, "none", new Dictionary<string, string>(), string.Empty, [], [], []);
    public string KindLabel => Kind switch
    {
        DomainDevbookDocumentKind.ContextMap => "Strategic context map",
        DomainDevbookDocumentKind.Context => "Bounded context",
        DomainDevbookDocumentKind.Domain => "Domain model narrative",
        DomainDevbookDocumentKind.Actors => "Actors",
        DomainDevbookDocumentKind.Features => "Features",
        DomainDevbookDocumentKind.Skills => "Skills",
        DomainDevbookDocumentKind.Requirements => "Requirements",
        DomainDevbookDocumentKind.Invariants => "Invariants",
        DomainDevbookDocumentKind.Model => "Structural model",
        DomainDevbookDocumentKind.Dependencies => "Dependencies",
        // A scenario page is an additional page that says what it is.
        DomainDevbookDocumentKind.Page when DevbookTypeMarkers.IsScenario(Metadata.GetValueOrDefault("type")) => "Scenario page",
        DomainDevbookDocumentKind.Page => "Additional page",
        _ => "Domain document"
    };
}

public sealed record DomainDevbookSection(string Title, int Level, string Status, IReadOnlyDictionary<string, string> Metadata, string Excerpt, IReadOnlyList<DomainDevbookDiagram> Diagrams, IReadOnlyList<string> Links, string Anchor)
{
    /// <summary>Every place the chapter's <c>demo</c> field names.</summary>
    public IReadOnlyList<DevbookDemoReference> DemoReferences =>
        DevbookReadingConvention.DemoField(Metadata.GetValueOrDefault("demo"));
}
public sealed record DomainDevbookDiagram(string Title, string Kind, string Source, string Language);

/// <summary>What a <c>.domain</c> file is — contract 19's file types, plus the
/// two this module needs of its own: an additional page, whose type is its own
/// filename, and <see cref="Other"/>, which claims nothing.</summary>
public enum DomainDevbookDocumentKind
{
    ContextMap,
    Context,
    Domain,
    Actors,
    Features,
    Skills,
    Requirements,
    Invariants,
    Model,
    Dependencies,

    /// <summary>A file the convention does not name, added by the context for
    /// something no listed file holds. Its type is its filename.</summary>
    Page,

    /// <summary>A legacy <c>index.md</c>, or a document nobody has classified —
    /// the map's empty stand-in.</summary>
    Other
}
