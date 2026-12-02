using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Chapters;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

public sealed class Arc42DevbookStore : IDisposable
{
    private readonly IDevbookFolderSource _source;

    /// <summary>Every chapter parsed so far, kept while its file stays as it was.
    /// The panel that shows this catalog is disposed on every tab switch and asks
    /// for the folder again on the way back; without this that was thirty-nine
    /// files parsed to redraw one. See <see cref="DevbookFileCache{T}"/>.</summary>
    private readonly DevbookFileCache<DevbookDocument> _documents = new();

    public Arc42DevbookStore(IDevbookFolderSource source)
    {
        _source = source;
        _source.Changed += _documents.Clear;
    }

    /// <summary>Lets go of the folder source. The store is a singleton and so is
    /// the source, so nothing leaks in the app — but a host that tears its
    /// container down, as the tests do, must find no handler left behind.</summary>
    public void Dispose() => _source.Changed -= _documents.Clear;

    public event Action? Changed
    {
        add => _source.Changed += value;
        remove => _source.Changed -= value;
    }

    public async Task<Arc42DevbookCatalog> LoadAsync(string? repositoryAlias = null)
    {
        // Prepared rather than resolved: the catalog parses every chapter in
        // the folder, so this is the moment a branch's architecture chapters
        // are fetched — the whole area, once, and never again until it moves.
        var location = await _source.PrepareContentAsync(".arc42", repositoryAlias).ConfigureAwait(false);
        if (!location.Available || location.FullPath is null)
        {
            return Arc42DevbookCatalog.Missing(location.RootPath ?? location.FullPath ?? string.Empty);
        }

        // The root travels with the folder, because the index inside a folder
        // spells its entries relative to the repository, not to the folder. A
        // folder pointed at docs/arch carries entries reading docs/arch/..., and
        // resolving those against the folder's own parent would look for them
        // under docs/docs/arch and list nothing at all.
        // The reader knows nothing about where the folder came from, so the
        // editability the resolution decided is stamped on afterwards rather
        // than threaded through a loader that would only carry it.
        //
        // On the thread pool, because the caller is a component and its
        // continuation is the dispatcher: in the desktop host that is the UI
        // thread, and a folder parse there is a pane that does not paint until it
        // is over.
        var folderPath = location.FullPath;
        var rootPath = location.RootPath;
        var catalog = await Task.Run(() => Arc42DevbookReader.LoadFolder(folderPath, rootPath, _documents)).ConfigureAwait(false);

        return catalog with { CanEdit = location.CanEdit, RepositoryArchived = location.RepositoryArchived, Branch = location.Branch };
    }

    /// <summary>
    /// Set a decision or debt record's state, which is the subject store's and
    /// not the chapter's: under devbook's branch-true decision a record's workflow
    /// state is kept by the tool, so no file is written and no status writer is
    /// asked.
    /// <para>
    /// That is also why a branch snapshot takes it. A file written there would be
    /// gone at the next fetch, and the folder refuses it; a state in the store is
    /// not in the snapshot to be discarded, as a remark is not. An archived
    /// repository refuses it all the same (local ADR 0029 §4) — before the store is
    /// asked, so nothing is kept to replicate.
    /// </para>
    /// <para>
    /// The store is handed in rather than held, so the panel's own resolution —
    /// the host's store, or a session one where the host composed none — is the one
    /// written to. Who set it is this host; the caller never says.
    /// </para>
    /// <para>
    /// Every no is an outcome, never a throw (guideline ADR 0004): the contract's
    /// refusals as <see cref="DevbookSubjectOutcome.Refused"/>, and an archived
    /// repository as <see cref="DevbookSubjectOutcome.Archived"/> — the host's own
    /// refusal, outside the contract's closed set. Either makes
    /// <see cref="DevbookSubjectOutcome.IsRefused"/> true, so a caller that branches
    /// on that alone reports it.
    /// </para>
    /// </summary>
    public DevbookSubjectOutcome SetSubjectState(IDevbookSubjectStateStore subjects, string? repositoryAlias, DevbookSubject subject, string state)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        ArgumentNullException.ThrowIfNull(subject);

        if (_source.Resolve(".arc42", repositoryAlias).RepositoryArchived)
        {
            return DevbookSubjectOutcome.Archived(DevbookWriteGuard.ArchivedMessage("Architecture"));
        }

        return subjects.SetState(repositoryAlias, subject, state, DevbookLocalAuthor.Name);
    }

    /// <summary>
    /// The <c>sync</c> state of every block in one document: where each sits, read
    /// from the Markdown with the blocks above it, and the direction in force
    /// there, read from <paramref name="stated"/> — the repository's direction map.
    /// Read from whatever the folder resolves to, branch snapshot included. There is
    /// no write beside it: a direction is the map's, and nothing writes
    /// <c>sync</c> into a file.
    /// </summary>
    public Task<DevbookSyncReading> ReadSyncAsync(
        string? repositoryAlias,
        string documentPath,
        Func<string, string?> stated,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stated);

        var location = _source.Resolve(".arc42", repositoryAlias);
        if (!location.Available || location.FullPath is null) return Task.FromResult(DevbookSyncReading.None);

        var folderPath = location.FullPath;
        return Task.Run(() => DevbookSyncReading.Read(folderPath, Backlog.SharedKernel.Devbook.DevbookFolder.Arc42, documentPath, stated), cancellationToken);
    }
}

public static class Arc42DevbookReader
{
    public static Task<Arc42DevbookCatalog> LoadAsync(string rootDirectory) =>
        LoadFolderAsync(Path.Combine(rootDirectory, ".arc42"), rootDirectory);

    /// <summary>Reads one arc42 folder into a catalog.
    /// <para>
    /// <paramref name="repositoryRoot"/> is the repository the folder sits in, for
    /// a caller that knows it. Every path this catalog carries is spelled relative
    /// to that root — which is also the spelling the index generator writes, so
    /// the two agree for a folder wherever it has been pointed. Without it the
    /// folder's own parent stands in, which is the same answer for the
    /// conventional folder at the repository root and the only answer available
    /// for a folder configured somewhere off the clone entirely.
    /// </para></summary>
    public static Task<Arc42DevbookCatalog> LoadFolderAsync(string arc42Directory, string? repositoryRoot = null) =>
        Task.FromResult(LoadFolder(arc42Directory, repositoryRoot, cache: null));

    /// <summary>
    /// The same read, synchronous and remembering.
    /// <para>
    /// <paramref name="cache"/> is the store's: a chapter whose file has not
    /// changed since it was last parsed is handed back as the same record, which
    /// is also what lets the panel's reference-identity guard skip re-reading a
    /// chapter that a reload brought back unchanged. Null parses everything, which
    /// is what the tests and the standalone page want.
    /// </para>
    /// <para>
    /// Synchronous on purpose: the caller decides which thread pays, and the
    /// store puts it on the pool.
    /// </para>
    /// </summary>
    internal static Arc42DevbookCatalog LoadFolder(string arc42Directory, string? repositoryRoot, DevbookFileCache<DevbookDocument>? cache)
    {
        var rootDirectory = ResolveRoot(arc42Directory, repositoryRoot);
        if (!Directory.Exists(arc42Directory))
        {
            return Arc42DevbookCatalog.Missing(rootDirectory);
        }

        var documentPaths = IndexedPaths(arc42Directory, rootDirectory)
            ?? ScannedPaths(arc42Directory, rootDirectory);

        var documents = new List<DevbookDocument>();
        foreach (var relativePath in documentPaths)
        {
            var fullPath = Path.Combine(rootDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath)) continue;

            var documentPath = relativePath.Replace('\\', '/');
            documents.Add(cache is null
                ? DevbookMarkdownParser.Parse(documentPath, File.ReadAllText(fullPath))
                : cache.GetOrAdd(fullPath, () => DevbookMarkdownParser.Parse(documentPath, File.ReadAllText(fullPath))));
        }

        return new Arc42DevbookCatalog(rootDirectory, true, documents);
    }

    /// <summary>
    /// The directory every path in this catalog is spelled relative to.
    /// <para>
    /// The offered root is believed only while the folder is actually inside it.
    /// A configured folder may name somewhere off the clone entirely, and
    /// spelling its documents relative to a repository that does not contain them
    /// would produce a path climbing out of the root the writer later checks
    /// against — so that case falls back to the folder's own parent, and the
    /// documents keep the last-segment spelling the resolver already reads.
    /// </para>
    /// </summary>
    internal static string ResolveRoot(string arc42Directory, string? repositoryRoot)
    {
        var parent = Directory.GetParent(arc42Directory)?.FullName ?? arc42Directory;
        if (string.IsNullOrWhiteSpace(repositoryRoot)) return parent;

        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryRoot));
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(arc42Directory));

            return folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? root : parent;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return parent;
        }
    }

    /// <summary>
    /// The chapters this folder holds, in reading order, or <see langword="null"/>
    /// when nothing has indexed it and the caller should scan the directory.
    ///
    /// <para>This used to parse <c>_meta/index.json</c> here, with its own pair of
    /// DTOs and — the part that mattered — no <c>schemaVersion</c> check at all, so
    /// a file written by a generator this app had never heard of was read as though
    /// it were the shape it expected. <see cref="DevbookIndexDocument"/> is the
    /// reader that already knows how to refuse that, and asking it means arc42
    /// reads the generated database like every other area rather than being the one
    /// that still opens a JSON file of its own.</para>
    ///
    /// <para>What it does not buy, and is worth saying plainly: the documents are
    /// still parsed from Markdown afterwards. A catalog carries rendered blocks, not
    /// just titles, so the saving here is the index read rather than the corpus
    /// read. Deferring the parse per chapter is what <c>LazyDevbookList</c> does
    /// for <c>.domain</c>, and arc42 has not been moved onto it.</para>
    /// </summary>
    private static List<string>? IndexedPaths(string arc42Directory, string rootDirectory)
    {
        if (DevbookIndexDocument.TryRead(arc42Directory) is not { } index) return null;

        var paths = index.Files
            .Select(entry => entry.Path)
            .Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.Exists(Path.Combine(rootDirectory, path.Replace('/', Path.DirectorySeparatorChar))))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // An index that names nothing this folder actually has is no more use than
        // no index: the scan still finds the chapters.
        return paths.Count == 0 ? null : paths;
    }

    /// <summary>
    /// The chapters on disk, for a folder nothing has indexed.
    ///
    /// <para>Recursive, because the folder is. <c>adr/</c> and <c>tdr/</c> are where
    /// this repository keeps its decision records, and <c>adr/guidelines/</c> is a
    /// level below that again. The menu walks the whole folder whether or not an
    /// index exists, so a scan that stopped at the top left the menu offering
    /// chapters this catalog then had no document for — and an unmatched selection
    /// keeps the chapter already on screen, so the tree row went active while the
    /// prose beside it stayed put. That reads as a click that did nothing rather
    /// than as something that failed, which is why it went unnoticed for as long as
    /// it did.</para>
    ///
    /// <para>ADR 0004 is where the requirement comes from: an index is an
    /// optimisation, and a repository nobody has indexed still browses. It has to
    /// browse the whole folder to be the same repository.</para>
    ///
    /// <para>Underscored segments are left out on the rule the menu already leaves
    /// them out on, so the two agree on what the folder holds rather than agreeing
    /// by coincidence: <c>_meta</c> is the index itself, <c>_c4</c> is read by the
    /// surface that owns it rather than as chapters, and <c>_archify</c> is another
    /// repository's leftover renders, never shown (local ADR 0057 §4).</para>
    /// </summary>
    private static List<string> ScannedPaths(string arc42Directory, string rootDirectory) =>
        [.. Directory.EnumerateFiles(arc42Directory, "*.md", Recursive)
            .Where(path => !IsUnderscored(Path.GetRelativePath(arc42Directory, path)))
            .Select(path => Path.GetRelativePath(rootDirectory, path))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Walking the folder rather than its top, and skipping what it is not
    /// allowed to read. <see cref="SearchOption.AllDirectories"/> would do the first
    /// and not the second — it throws on the first unreadable subdirectory, which
    /// over a whole tree means one protected folder costs the reader every chapter
    /// in the area rather than the ones inside it. The menu already degrades that
    /// way round, and nothing above this call catches.
    ///
    /// <para>The other two are spelled out because <see cref="EnumerationOptions"/>
    /// does not default to what the <see cref="SearchOption"/> overload did, and the
    /// difference here is meant to be recursion and tolerance and nothing else. A
    /// dot-prefixed file counts as hidden on Unix, and these folders are named
    /// <c>.arc42</c>, so leaving the default in place would drop chapters on one
    /// platform and keep them on another.</para>
    ///
    /// <para><see cref="C4DevbookInputs"/> stamps the C4 model's inputs with a copy
    /// of this walk; change the two together.</para></summary>
    internal static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        MatchType = MatchType.Win32,
    };

    /// <summary>Whether any segment of a folder-relative path is one the menu hides.
    /// Checked against the folder rather than the repository, so a clone that itself
    /// sits under an underscored directory does not hide every chapter in it.
    /// <see cref="C4DevbookInputs"/> keeps a copy for its stamp; change the two
    /// together.</summary>
    internal static bool IsUnderscored(string relativePath) =>
        relativePath.Split('/', '\\').Any(segment => segment.StartsWith('_'));
}

/// <param name="CanEdit">Whether these documents may be written to. False for a
/// branch snapshot; the panel then leaves out the status selector and renders
/// the chapter read-only.</param>
/// <param name="RepositoryArchived">Whether the repository these documents
/// belong to is archived (local ADR 0029 §4). The panel then takes no new
/// remark, which <paramref name="CanEdit"/> alone does not decide: a branch
/// snapshot of an active repository still takes remarks.</param>
/// <param name="Branch">The branch these documents were read from, as the remark
/// store keys it: the name for a named-branch snapshot, null for a clone or the
/// default branch (<see cref="DevbookFolderLocation.Branch"/>).</param>
public sealed record Arc42DevbookCatalog(string RootDirectory, bool Exists, IReadOnlyList<DevbookDocument> Documents, bool CanEdit = true, bool RepositoryArchived = false, string? Branch = null)
{
    public static Arc42DevbookCatalog Missing(string rootDirectory) => new(rootDirectory, false, []);

    public int DiagramCount => Documents.Sum(document => document.DiagramCount);

    public int DecisionRecordCount => Documents.Count(document => IsDecisionRecord(document.Path));

    /// <summary>Whether the path is an ADR or TDR, in either layout: the
    /// catalog spells paths relative to the repository, so a folder under
    /// <c>.devbook/</c> names them <c>.devbook/arc42/adr/…</c>.</summary>
    public static bool IsDecisionRecord(string path) =>
        Within(path).StartsWith(".arc42/adr/", StringComparison.OrdinalIgnoreCase) ||
        Within(path).StartsWith(".arc42/tdr/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the path is an ADR, in either layout. The index beside the
    /// records is not one.</summary>
    public static bool IsArchitectureDecision(string path)
    {
        var within = Within(path);
        return within.StartsWith(".arc42/adr/", StringComparison.OrdinalIgnoreCase)
            && !within.EndsWith("/README.md", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the path is a guideline ADR, adopted from elsewhere into
    /// <c>adr/guidelines/</c>. Guidelines number from 0001 as the local records do, so
    /// the number alone never says which record "ADR 0004" is.</summary>
    public static bool IsGuideline(string path) =>
        IsArchitectureDecision(path)
        && Within(path)[".arc42/adr/".Length..].StartsWith("guidelines/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the path is a decision record of this repository: directly in
    /// <c>adr/</c>, so neither the index nor a guideline.</summary>
    public static bool IsLocalDecision(string path) =>
        IsArchitectureDecision(path)
        && !Within(path)[".arc42/adr/".Length..].Contains('/', StringComparison.Ordinal);

    /// <summary>Whether the path is a TDR, in either layout. The index beside the
    /// records is not one.</summary>
    public static bool IsDebtRecord(string path) => DevbookDocument.IsDebtRecordPath(path);

    /// <summary>Whether the path is a building block's own file,
    /// <c>arc42/building-blocks/&lt;slug&gt;.md</c>, in either layout — the one file
    /// whose <c>code</c> field the model reads. The folder's index is not one.</summary>
    public static bool IsBuildingBlock(string path)
    {
        var within = Within(path);
        const string folder = ".arc42/building-blocks/";
        return within.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && within.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            && !within[folder.Length..].Contains('/', StringComparison.Ordinal)
            && !within.EndsWith("/README.md", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the path sits in the arc42 folder, in either layout — not in
    /// another devbook folder such as <c>domain/</c>.</summary>
    public static bool IsArc42Path(string path) =>
        Within(path).StartsWith(".arc42/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A document path as the classifiers above read it: a path already under
    /// <c>.arc42/</c> or <c>.devbook/arc42/</c> unchanged, and one under a folder the
    /// repository points arc42 at — <c>defaults/arc42/adr/0001-x.md</c> — in the
    /// conventional spelling, <c>.arc42/adr/0001-x.md</c>.
    /// <para>
    /// The catalog spells its documents from the repository down, because that is
    /// where the editor, the sync reading and the remark digests find the file; but
    /// whether a document is a record, a building block or a chapter, and which
    /// section a link to it opens, is a question about its place inside the arc42
    /// folder. <see cref="DevbookChapterKey.Canonical"/> already answers that for the
    /// remark keys, so the same mapping answers it here rather than each classifier
    /// learning the configured folder. A path no arc42 folder claims comes back as it
    /// was, so another section's path is never pulled into this one.
    /// </para>
    /// </summary>
    /// <param name="folders">The repository's configured devbook folders.</param>
    public static string ConventionalPath(string path, IReadOnlyList<DevbookFolderSetting>? folders)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (IsArc42Path(path)) return path;

        var canonical = DevbookChapterKey.Canonical(path, folders);
        return IsArc42Path(canonical) ? canonical : path;
    }

    /// <summary>
    /// This folder with every document spelled by <see cref="ConventionalPath"/>, for
    /// the readers that classify — the surface's lists, its find field and an open
    /// chapter's links. The catalog itself when every path already reads that way, as
    /// it does for every repository that keeps arc42 at <c>.arc42</c> or
    /// <c>.devbook/arc42</c>. Never handed to anything that reads or writes a file:
    /// the path it changes is the one that names the file on disk.
    /// </summary>
    public Arc42DevbookCatalog InConventionalSpelling(IReadOnlyList<DevbookFolderSetting>? folders)
    {
        if (Documents.All(document => IsArc42Path(document.Path))) return this;

        return this with { Documents = [.. Documents.Select(document => InConventionalSpelling(document, folders))] };
    }

    /// <summary>One document spelled by <see cref="ConventionalPath"/>; the document
    /// itself where its path already reads that way. The same caveat as the catalog's:
    /// never a document whose path a file is read or written by.</summary>
    public static DevbookDocument InConventionalSpelling(DevbookDocument document, IReadOnlyList<DevbookFolderSetting>? folders)
    {
        ArgumentNullException.ThrowIfNull(document);

        var path = ConventionalPath(document.Path, folders);
        return string.Equals(path, document.Path, StringComparison.Ordinal) ? document : document with { Path = path };
    }

    /// <summary>A path folded to the legacy spelling, <c>.arc42/…</c>, whichever
    /// layout wrote it.</summary>
    private static string Within(string path)
    {
        var normalized = path.Replace('\\', '/');
        var devbook = DevbookFolderSetting.DevbookRoot + "/";
        return normalized.StartsWith(devbook, StringComparison.OrdinalIgnoreCase)
            ? "." + normalized[devbook.Length..]
            : normalized;
    }
}
