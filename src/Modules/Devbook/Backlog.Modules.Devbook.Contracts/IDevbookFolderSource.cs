using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// Answers "where does this knowledge area live right now?" for a repository
/// scope, and "which folders are configured for that scope?" — from the repository
/// settings and the snapshot cache, which Devbook itself must not know. An unscoped
/// question is answered with no folders and a location that says to pick one, unless
/// the composition chose a fallback.
/// </summary>
public interface IDevbookFolderSource
{
    /// <summary>Raised when a folder or a repository moves, when the snapshot
    /// cache does, or when a folder's content was replaced under it, so open
    /// panels can reload.</summary>
    event Action? Changed;

    /// <summary>
    /// Announce that a folder's content was replaced wholesale — a clone pulled to
    /// its latest version, say — so open panels reload as when a folder moves. On this
    /// port beside <see cref="Changed"/>, so a raiser never reaches for the adapter.
    /// </summary>
    void NotifyContentChanged();

    /// <summary>The configured folders for a scope: the repository's when one is
    /// named, none otherwise.</summary>
    IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias);

    /// <summary>
    /// The repository's review folders (local ADR 0089 §4): repository-relative paths
    /// outside its devbook, in the order the registry lists them, each resolved through
    /// this port by its <see cref="DevbookReviewFolders.Key"/>. Defaults to none.
    /// </summary>
    IReadOnlyList<string> ReviewFolders(string? repositoryAlias) => [];

    /// <summary>Where one area's folder is, or why it is not available.
    /// Synchronous and offline: it runs on every panel load, and one that
    /// reached the network would put GitHub in front of opening a tab.</summary>
    DevbookFolderLocation Resolve(string key, string? repositoryAlias = null);

    /// <summary>
    /// Makes the folder listable, then resolves it. A local folder is always listable;
    /// a branch is once its index of every path is on this machine, so the first call
    /// fetches that and no chapter. Every later call answers from disk. Defaults to
    /// <see cref="Resolve"/>.
    /// </summary>
    Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(Resolve(key, repositoryAlias));

    /// <summary>
    /// Puts the files a reader is about to open on disk, then resolves the folder. For a
    /// branch: the whole area when <paramref name="relativePaths"/> is null, else a file
    /// folder-relative, a subtree by a trailing <c>/</c>, any depth by a <c>**/</c> prefix;
    /// files already at the commit's version are not fetched again. A failure leaves what
    /// was on disk readable, unavailable with GitHub's reason only when there is nothing.
    /// </summary>
    Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Resolve(key, repositoryAlias));

    /// <summary>
    /// The branch a repository's remarks are kept under — the one
    /// <see cref="DevbookFolderLocation.Branch"/> carries — answered without resolving
    /// any folder, so without starting a fetch: the named branch for a branch snapshot,
    /// null for a clone or the default branch (the default).
    /// </summary>
    string? RemarkBranch(string? repositoryAlias) => null;

    /// <summary>
    /// The ref the repository is configured to read its evidence from, whether or not it was
    /// ever published; null when its evidence source is turned off. Read from the settings
    /// alone, so it starts no fetch. Defaults to <see cref="DevbookEvidence.DefaultRef"/>.
    /// </summary>
    string? EvidenceRef(string? repositoryAlias) => DevbookEvidence.DefaultRef;

    /// <summary>
    /// The repository's evidence source with its index current, or null when it has
    /// none: a ref never published, a composition that reads no branch, a repository not
    /// configured. Fetched on demand like a branch snapshot — the index only, its head
    /// re-read at most once per recheck interval, a failure remembered as long — and never
    /// for an archived repository. Defaults to null.
    /// </summary>
    Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult<DevbookEvidence?>(null);

    /// <summary>
    /// A feature branch's evidence ref (<c>evidence/&lt;branch-slug&gt;</c>) with its index
    /// current, or null when the ref does not exist, the evidence source is off, the
    /// repository is not configured, or <paramref name="evidenceRef"/> is its own evidence
    /// ref. Rationed per ref like <see cref="PrepareEvidenceAsync"/>; the first ask with
    /// nothing on disk waits on the index download, so ask off the render. Defaults to null.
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
/// Where a devbook folder resolved to, or why it did not; the repository is named, since
/// a module may not reference <c>GitHubRepositoryRef</c>. <see cref="Pending"/>: on its
/// way, a branch's first fetch running: show it as news and reload on <see cref="IDevbookFolderSource.Changed"/>. <see cref="RepositoryArchived"/>: nothing is
/// written, no remark either (local ADR 0102 §2) — refuse a remark on this, not on
/// <see cref="CanEdit"/>. <see cref="Branch"/>: the branch a remark is keyed by, null for
/// the default branch. <see cref="ReadOnly"/>: a review folder (local ADR 0089 §4).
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
    /// Whether a caller may write to what it just resolved: only a clone of an active
    /// repository, and never a review folder (local ADR 0102 §2, local ADR 0089 §4). A
    /// branch snapshot would lose the edit at the next fetch, so the panels offer none.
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
