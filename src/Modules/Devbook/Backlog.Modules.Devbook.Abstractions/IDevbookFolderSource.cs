using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Answers "where does this knowledge area live right now?" for a repository
/// scope, and "which folders are configured for that scope?".
/// <para>
/// The answer comes from the repository settings and from wherever a branch
/// snapshot is cached, and knowing either is exactly what Devbook must not have
/// to. Reaching for the backlog's root store to find out would make this
/// context depend on Tasks, which the strategic rules of
/// <c>.devbook/arc42/08-crosscutting-concepts.md</c> call a Partnership that
/// coordinates by id rather than by reaching across.
/// The adapter that implements this port sees both; the panels see only this.
/// An unscoped question — no repository alias — is answered with no folders and
/// a location that says to pick one, unless the composition chose a fallback.
/// </para>
/// </summary>
public interface IDevbookFolderSource
{
    /// <summary>Raised when a folder or a repository moves, when the snapshot
    /// cache does, or when a folder's content was replaced under it, so open
    /// panels can reload.</summary>
    event Action? Changed;

    /// <summary>
    /// Announce that a folder's content was replaced wholesale — a clone pulled to
    /// its latest version, say — so open panels reload the way they already do
    /// when a folder moves.
    /// <para>
    /// This sits on the same port as <see cref="Changed"/> rather than on one of
    /// its own, because the two are one mechanism: a port that publishes an event
    /// and hides who may raise it leaves the raiser reaching for the adapter, and
    /// reaching for the adapter is the thing this port exists to stop. Moving and
    /// being overwritten are the same news to every subscriber — the folder you
    /// read is not the folder you have — so they arrive as the same event.
    /// </para>
    /// </summary>
    void NotifyContentChanged();

    /// <summary>The configured folders for a scope: the repository's when one is
    /// named, none otherwise.</summary>
    IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias);

    /// <summary>
    /// The repository's review folders (local ADR 0077): repository-relative paths
    /// outside its devbook, in the order the registry lists them. Each one resolves,
    /// lists and prepares through this port by its <see cref="DevbookReviewFolders.Key"/>,
    /// as a section does by its own key.
    /// <para>
    /// A default rather than abstract, because none is what every fake predating
    /// review folders should keep answering.
    /// </para>
    /// </summary>
    IReadOnlyList<string> ReviewFolders(string? repositoryAlias) => [];

    /// <summary>Where one area's folder is, or why it is not available.
    /// Synchronous and offline: it runs on every panel load, and one that
    /// reached the network would put GitHub in front of opening a tab.</summary>
    DevbookFolderLocation Resolve(string key, string? repositoryAlias = null);

    /// <summary>
    /// Makes the folder listable, then resolves it.
    /// <para>
    /// A local folder is always listable and this is <see cref="Resolve"/>. A
    /// branch is listable once its index — every path the commit contains, which
    /// is all the menu's reading order is derived from — is on this machine, so
    /// the first call for a branch nobody has fetched goes and gets that, and
    /// nothing else: no chapter is downloaded to draw a menu. Every later call
    /// answers from disk.
    /// </para>
    /// <para>
    /// A default rather than abstract, because "needs nothing" is what a local
    /// folder answers and what every fake predating branch loading should keep
    /// answering.
    /// </para>
    /// </summary>
    Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(Resolve(key, repositoryAlias));

    /// <summary>
    /// Puts the files a reader is about to open on disk, then resolves the
    /// folder.
    /// <para>
    /// A local folder has them already. For a branch, the whole area's folder is
    /// fetched when <paramref name="relativePaths"/> is null — that is what the
    /// area stores read, and they read it whole — or only what the paths name:
    /// a file by its folder-relative path, a subtree by a trailing <c>/</c>, a
    /// file at any depth by a <c>**/</c> prefix. Files already on disk at the
    /// commit's version are not fetched again, so this is one call for the reader
    /// to make before every read rather than a step to be remembered.
    /// </para>
    /// <para>
    /// Failure leaves what was on disk readable: the location comes back
    /// available when the folder already holds something, and unavailable — with
    /// GitHub's reason — only when it holds nothing at all.
    /// </para>
    /// </summary>
    Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Resolve(key, repositoryAlias));

    /// <summary>
    /// The branch a repository's remarks are kept under — the one
    /// <see cref="DevbookFolderLocation.Branch"/> carries — answered without
    /// resolving any folder: the named branch when the repository is read from that
    /// branch's snapshot, null for a clone or the default branch.
    /// <para>
    /// For a caller that wants a repository's remarks and nothing on disk or on the
    /// network, which <see cref="Resolve"/> cannot promise: resolving a branch starts
    /// its fetch. A default rather than abstract, because null — the default branch —
    /// is what every fake predating branch keys should keep answering.
    /// </para>
    /// </summary>
    string? RemarkBranch(string? repositoryAlias) => null;

    /// <summary>
    /// The repository's evidence source with its index current, or null when it has
    /// none: a ref the repository never published, a composition that reads no branch,
    /// a repository that is not configured.
    /// <para>
    /// Fetched on demand like a branch snapshot — the index only, its head re-read at
    /// most once per recheck interval, a failure remembered as long — and never for an
    /// archived repository, whose snapshot on disk is served as it is. A default rather
    /// than abstract, because "no evidence" is what every fake predating evidence
    /// branches should keep answering, and it is exactly today's behaviour.
    /// </para>
    /// </summary>
    Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult<DevbookEvidence?>(null);

    /// <summary>
    /// A feature branch's evidence ref — devbook's <c>evidence/&lt;branch-slug&gt;</c>, one
    /// <c>&lt;short-sha&gt;/</c> folder per published run — with its index current, or null
    /// when the ref does not exist, the repository's evidence source is off, the repository
    /// is not configured, or <paramref name="evidenceRef"/> is the repository's own evidence
    /// ref, which is the default branch's.
    /// <para>
    /// Read whole: the evidence ref and folder a repository configures are the default
    /// branch's alone. Fetched and rationed per ref like <see cref="PrepareEvidenceAsync"/>,
    /// a missing ref remembered for the recheck interval, so a list that asks for every
    /// row's branch costs GitHub one request per branch per interval. The first ask of a
    /// ref with nothing on disk waits on that one index download — the caller asks off its
    /// render — and every later ask answers from disk. A default rather than abstract, for
    /// the reason <see cref="PrepareEvidenceAsync"/> gives.
    /// </para>
    /// </summary>
    Task<DevbookEvidence?> PrepareBranchEvidenceAsync(string? repositoryAlias, string evidenceRef, CancellationToken cancellationToken = default) =>
        Task.FromResult<DevbookEvidence?>(null);

    /// <summary>
    /// Puts the named files of an evidence source on disk at its commit's version —
    /// a run's <c>run.json</c> before it is read, a screenshot before it is drawn.
    /// Full paths outside the evidence are ignored; a failure leaves what was on disk.
    /// </summary>
    Task PrepareEvidenceFilesAsync(DevbookEvidence evidence, IReadOnlyCollection<string> fullPaths, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    /// <summary>What a resolved folder contains, from whoever knows — the disk
    /// for a local folder, the branch's index for a snapshot, which lists every
    /// file whether or not it has been fetched.</summary>
    IDevbookFileTree FileTree(DevbookFolderLocation location) => DevbookDiskFileTree.Instance;
}

/// <summary>
/// Where a devbook folder resolved to, or why it did not.
/// <para>
/// The repository is named rather than handed over: this record is part of a
/// module's published surface and <c>GitHubRepositoryRef</c> belongs to an
/// infrastructure adapter, which a module may not reference. A caller that wants
/// to show which repository a folder came from wants the name; a caller that
/// wants the repository itself has the alias to look it up with.
/// </para>
/// <para>
/// <see cref="Pending"/> is true when an unavailable folder is on its way rather
/// than absent — a branch whose first fetch is running. A caller shows that as
/// news rather than as an error, and reloads on
/// <see cref="IDevbookFolderSource.Changed"/> rather than telling anybody to fix
/// anything.
/// </para>
/// <para>
/// <see cref="RepositoryArchived"/> is true when the repository the folder
/// belongs to is archived (local ADR 0029 §4). Its devbook still reads, from its
/// clone or its snapshot as it is, but nothing is written into it — no edit and no
/// new remark — so a caller that refuses a remark asks this rather than
/// <see cref="CanEdit"/>, which a branch snapshot also answers false.
/// </para>
/// <para>
/// <see cref="Branch"/> is the branch a remark on this folder is keyed by: the
/// name when the repository is read from a named branch's snapshot, and null for a
/// clone or the default branch's snapshot. Null is the default branch for the
/// annotation store, so every fake predating it keeps meaning what it meant.
/// </para>
/// <para>
/// <see cref="ReadOnly"/> is true when what resolved is never written, wherever it
/// is read from: a review folder (local ADR 0077 §2), the repository's published
/// Markdown read for review.
/// </para>
/// </summary>
public sealed record DevbookFolderLocation(
    string Key,
    bool Available,
    string? Message,
    string? RepositoryFullName,
    DevbookFolderSetting? Folder,
    string? FullPath,
    string? RootPath = null,
    string? ScopeLabel = null,
    string? RepositoryAlias = null,
    DevbookSourceKind Source = DevbookSourceKind.LocalFolder,
    bool Pending = false,
    bool RepositoryArchived = false,
    string? Branch = null,
    bool ReadOnly = false)
{
    /// <summary>
    /// Whether a caller may write to what it just resolved.
    /// <para>
    /// A branch snapshot is a copy of somebody else's commit, and the only thing
    /// editing it could achieve is losing the edit at the next fetch. So the
    /// panels do not offer the edit at all rather than offering one that is
    /// quietly discarded — the same reasoning
    /// <c>DevbookChapterEditor</c> already applies to a chapter it could not
    /// place on disk.
    /// </para>
    /// <para>
    /// Only a clone of an active repository is editable (local ADR 0029 §4): an
    /// archived repository's clone reads as before, with every edit refused.
    /// </para>
    /// <para>
    /// A review folder is never editable, in a clone or on a snapshot (local ADR
    /// 0077 §2): it is the repository's published Markdown, read for review.
    /// </para>
    /// </summary>
    public bool CanEdit => Source is DevbookSourceKind.LocalFolder && !RepositoryArchived && !ReadOnly;

    public static DevbookFolderLocation Unavailable(
        string key,
        string message,
        string? repositoryFullName = null,
        DevbookFolderSetting? folder = null,
        string? fullPath = null,
        string? rootPath = null,
        string? scopeLabel = null,
        string? repositoryAlias = null,
        DevbookSourceKind source = DevbookSourceKind.LocalFolder,
        bool pending = false,
        bool repositoryArchived = false) =>
        new(key, false, message, repositoryFullName, folder, fullPath, rootPath, scopeLabel, repositoryAlias, source, pending, repositoryArchived);
}
