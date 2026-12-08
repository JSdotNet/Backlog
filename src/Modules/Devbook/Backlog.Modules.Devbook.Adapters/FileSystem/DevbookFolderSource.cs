using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Infrastructure.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// Resolves a repository's configured devbook folders to local directories —
/// its clone, or the cached snapshot of its branch.
/// <para>
/// A devbook belongs to a repository. The storage folder used to carry one of
/// its own, read whenever no repository was scoped; it no longer does, so an
/// unscoped question has one honest answer — no folders, and a location that
/// says to pick a repository — except in the composition that asks for the
/// first configured repository instead. This still lives in the adapter rather
/// than in Devbook because resolving a branch needs the snapshot cache, whose
/// root the workspace settings own, and the workspace root moving is still
/// news the panels reload on.
/// </para>
/// </summary>
public sealed class DevbookFolderSource : IDevbookFolderSource
{
    private readonly GitHubSettingsStore _settings;
    private readonly WorkspaceSettingsStore _store;
    private readonly bool _useRepositoryFallbackWhenNoAlias;

    /// <summary>
    /// The branch snapshots, or null where nothing composed one.
    /// <para>
    /// Optional rather than required because a snapshot needs a network client
    /// and several compositions — tests, and anything that only ever reads a
    /// local folder — have no business constructing one. Where it is absent, a
    /// repository with no clone answers exactly what it answered before branch
    /// loading existed.
    /// </para>
    /// </summary>
    private readonly IDevbookSnapshotCache? _snapshots;

    /// <summary>
    /// What keeps a branch snapshot present and current on its own. Present
    /// exactly when <see cref="_snapshots"/> is, because it is the network half
    /// of the same thing: a cache nothing fills is a cache that reports "not
    /// fetched" forever, which is what the Settings rows used to show.
    /// </summary>
    private readonly DevbookSnapshotAutoFetch? _autoFetch;

    public DevbookFolderSource(GitHubSettingsStore settings, WorkspaceSettingsStore store)
        : this(settings, store, useRepositoryFallbackWhenNoAlias: false)
    {
    }

    public DevbookFolderSource(GitHubSettingsStore settings, WorkspaceSettingsStore store, IDevbookSnapshotCache? snapshots)
        : this(settings, store, useRepositoryFallbackWhenNoAlias: false, snapshots)
    {
    }

    /// <summary>The devbook-only composition: an unscoped question falls back
    /// to the first configured repository rather than answering nothing.</summary>
    public DevbookFolderSource(GitHubSettingsStore settings)
        : this(
            settings,
            new WorkspaceSettingsStore(Path.Combine(Path.GetTempPath(), "backlog-devbook-source")),
            useRepositoryFallbackWhenNoAlias: true)
    {
    }

    public DevbookFolderSource(
        GitHubSettingsStore settings,
        WorkspaceSettingsStore store,
        bool useRepositoryFallbackWhenNoAlias,
        IDevbookSnapshotCache? snapshots = null,
        TimeProvider? time = null,
        TimeSpan? recheckInterval = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(store);

        _settings = settings;
        _store = store;
        _useRepositoryFallbackWhenNoAlias = useRepositoryFallbackWhenNoAlias;
        _snapshots = snapshots;

        if (snapshots is not null)
        {
            _autoFetch = new DevbookSnapshotAutoFetch(snapshots, NotifyContentChanged, time, recheckInterval);

            // The evidence ref is rationed the same way and never waited on: a reader
            // is served what is on disk, and a fetch that moved the ref announces it
            // so open panels read the new runs.
            _evidenceFetch = new DevbookSnapshotAutoFetch(snapshots, NotifyContentChanged, time, recheckInterval);

            // A feature branch's evidence ref is rationed the same way but announces
            // nothing: its one reader waits on the first fetch and draws the answer,
            // and a pull request list probing N branches must not reload every open
            // Devbook panel N times.
            _branchEvidenceFetch = new DevbookSnapshotAutoFetch(snapshots, static () => { }, time, recheckInterval);

            // A settings change may be the very thing a remembered failure was
            // about — a token added, a branch re-pointed — so the memory goes
            // with it and the next resolve asks again rather than waiting out
            // the interval to notice.
            _settings.Changed += _autoFetch.Forget;
            _settings.Changed += _evidenceFetch.Forget;
            _settings.Changed += _branchEvidenceFetch.Forget;
        }
    }

    /// <summary>What keeps each repository's evidence ref (<see cref="DevbookEvidence"/>)
    /// present and current; present exactly when <see cref="_snapshots"/> is.</summary>
    private readonly DevbookSnapshotAutoFetch? _evidenceFetch;

    /// <summary>What keeps each feature branch's evidence ref present and current,
    /// silently; present exactly when <see cref="_snapshots"/> is.</summary>
    private readonly DevbookSnapshotAutoFetch? _branchEvidenceFetch;

    /// <summary>The background fetch running for this repository's evidence ref, or
    /// null. Exposed for tests.</summary>
    public Task? PendingEvidenceFetch(GitHubRepositoryRef repository) =>
        EvidenceRefOf(repository) is { } evidenceRef ? _evidenceFetch?.InFlight(repository, evidenceRef) : null;

    /// <summary>The ref a repository's evidence is read from: the one its settings
    /// name, <see cref="DevbookEvidence.DefaultRef"/> when they name none, and null
    /// when they name an empty one — the evidence source turned off.</summary>
    internal static string? EvidenceRefOf(GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return repository.EvidenceRef switch
        {
            null => DevbookEvidence.DefaultRef,
            { Length: 0 } => null,
            var chosen => chosen
        };
    }

    /// <summary>
    /// The evidence on disk, after making sure its ref is being looked after.
    /// <para>
    /// Never waits on the network, for the reason <see cref="ResolveBranch"/> gives:
    /// the first ask of a ref nobody has fetched starts its index download and
    /// answers none, so the chapter's own runs are read; when the download lands
    /// with a commit, <see cref="Changed"/> is raised and the readers ask again. The
    /// fetch is told a snapshot exists whatever the disk holds, so a ref that is not
    /// there — the repository never published — announces nothing: its panels are not
    /// reloaded once per interval to read what they already read.
    /// </para>
    /// </summary>
    public Task<DevbookEvidence?> PrepareEvidenceAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
    {
        if (_snapshots is null || _evidenceFetch is null) return Task.FromResult<DevbookEvidence?>(null);

        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;
        if (alias is null || _settings.Current.Find(alias) is not { } repository) return Task.FromResult<DevbookEvidence?>(null);

        // A repository that turned its evidence source off reads as it did before
        // there was one: no evidence, and GitHub is never asked for it.
        if (EvidenceRefOf(repository) is not { } evidenceRef) return Task.FromResult<DevbookEvidence?>(null);

        // An archived repository is not read from GitHub (local ADR 0029 §4): the
        // evidence it fetched before is served as it is, and none is none.
        if (!repository.Archived) _evidenceFetch.Ensure(repository, evidenceRef, hasSnapshot: true);

        return Task.FromResult(EvidenceOnDisk(repository, evidenceRef, repository.EvidencePrefix ?? string.Empty));
    }

    public async Task<DevbookEvidence?> PrepareBranchEvidenceAsync(string? repositoryAlias, string evidenceRef, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceRef);

        if (_snapshots is null || _branchEvidenceFetch is null) return null;

        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;
        if (alias is null || _settings.Current.Find(alias) is not { } repository) return null;

        // One spelling of the ref for the comparison, the fetch and the cache alike.
        var branchRef = evidenceRef.Trim();

        // The source turned off is off for every branch; the configured ref is the
        // default branch's evidence, never a feature branch's.
        if (EvidenceRefOf(repository) is not { } configured
            || string.Equals(configured, branchRef, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!repository.Archived)
        {
            // With nothing on disk the caller — a list asking off its render — waits
            // on the one index download instead of answering none until somebody
            // refreshes; a miss is remembered by the fetch for its interval, so the
            // next ask waits on nothing.
            var hasSnapshot = _snapshots.TryRead(repository, branchRef) is not null;
            _branchEvidenceFetch.Ensure(repository, branchRef, hasSnapshot: true);
            if (!hasSnapshot && _branchEvidenceFetch.InFlight(repository, branchRef) is { } pending)
            {
                await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        // Read whole: the configured evidence folder is the default branch's.
        return EvidenceOnDisk(repository, branchRef, string.Empty);
    }

    private DevbookEvidence? EvidenceOnDisk(GitHubRepositoryRef repository, string evidenceRef, string prefix)
    {
        if (_snapshots!.TryRead(repository, evidenceRef) is not { } snapshot) return null;

        var root = _snapshots.SnapshotPath(repository, evidenceRef);
        var key = $"{repository.Alias}\n{evidenceRef}\n{root}";
        if (_lastEvidence.TryGetValue(key, out var cached)
            && string.Equals(cached.Prefix, prefix, StringComparison.Ordinal)
            && string.Equals(cached.Commit, snapshot.Sha, StringComparison.OrdinalIgnoreCase))
        {
            return cached;
        }

        if (_snapshots.TryReadIndex(repository, evidenceRef) is not { } index) return null;

        var evidence = new DevbookEvidence(
            repository.Alias,
            evidenceRef,
            index.Snapshot.Sha,
            root,
            [.. index.Entries.Where(entry => !entry.IsDirectory && Under(entry.Path, prefix)).Select(entry => entry.Path)],
            prefix);
        _lastEvidence[key] = evidence;
        return evidence;
    }

    public async Task PrepareEvidenceFilesAsync(
        DevbookEvidence evidence,
        IReadOnlyCollection<string> fullPaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(fullPaths);

        if (_snapshots is null || _settings.Current.Find(evidence.RepositoryAlias) is not { } repository || repository.Archived) return;

        var selection = fullPaths
            .Where(path => !File.Exists(path))
            .Select(evidence.Relative)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (selection.Length == 0) return;

        await _snapshots.EnsureAsync(repository, evidence.Ref, selection, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a ref-relative path is inside the evidence prefix; every path
    /// is inside an empty one.</summary>
    private static bool Under(string path, string prefix) =>
        prefix.Length == 0
        || path.Replace('\\', '/').TrimStart('/').StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The last evidence index read per ref — the configured one and each
    /// branch's — so every journey of a load, every reference of a resolve and every
    /// render of a pull request list parse it once per commit.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DevbookEvidence> _lastEvidence = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The background fetch running for this repository's branch, or
    /// null. Exposed for tests, which otherwise have nothing to await.</summary>
    public Task? PendingFetch(GitHubRepositoryRef repository) =>
        _autoFetch?.InFlight(repository, repository.DevbookBranch);

    /// <summary>
    /// Three sources of the same news, so the accessor forwards to two stores and
    /// keeps a delegate of its own. The own delegate is what
    /// <see cref="NotifyContentChanged"/> raises: content being replaced under a
    /// folder is nothing either settings store can know about, because nothing was
    /// configured differently.
    /// </summary>
    private Action? _contentChanged;

    public event Action? Changed
    {
        add
        {
            _settings.Changed += value;
            _store.RootChanged += value;
            _contentChanged += value;
        }
        remove
        {
            _settings.Changed -= value;
            _store.RootChanged -= value;
            _contentChanged -= value;
        }
    }

    public void NotifyContentChanged() => _contentChanged?.Invoke();

    /// <summary>What an unscoped question is told, and by every location an
    /// unscoped resolve answers with.</summary>
    public const string NoRepositoryScoped = "Select a repository to read its devbook.";

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias)
    {
        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;
        if (alias is null) return [];

        return _settings.Current.Find(alias)?.DevbookFolders ?? [];
    }

    /// <summary>The registry's review folders for the repository, read as
    /// <see cref="Folders"/> reads its sections.</summary>
    public IReadOnlyList<string> ReviewFolders(string? repositoryAlias)
    {
        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;
        if (alias is null) return [];

        return _settings.Current.Find(alias)?.ReviewFolders ?? [];
    }

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;

        return alias is null
            ? DevbookFolderLocation.Unavailable(key, NoRepositoryScoped)
            : ResolveRepository(key, alias);
    }

    /// <summary>
    /// The location, stamped with whether its repository is archived and with the
    /// branch a remark on it is keyed by.
    /// <para>
    /// Stamped once here rather than at each of the answers below, so no answer
    /// about an archived repository can leave the flag off: the flag is what turns
    /// <see cref="DevbookFolderLocation.CanEdit"/> false for its clone and what the
    /// panels refuse a new remark on (local ADR 0029 §4).
    /// </para>
    /// <para>
    /// The branch is the repository's configured devbook branch when it reads
    /// from a snapshot of a named branch, and null otherwise — a clone, or the
    /// default branch's snapshot — whether or not this folder resolved. A
    /// configured name is taken as given: whether it happens to be the default
    /// branch is GitHub's to say, and this resolution never asks it.
    /// </para>
    /// </summary>
    private static DevbookFolderLocation Stamped(DevbookFolderLocation location, GitHubRepositoryRef repository) =>
        location with
        {
            RepositoryArchived = location.RepositoryArchived || repository.Archived,
            Branch = RemarkBranchOf(repository)
        };

    /// <summary>The same key <see cref="Stamped"/> puts on a location, read from the
    /// registry alone: no folder is resolved, so no snapshot fetch is started. An
    /// unscoped question is answered for the repository <see cref="Resolve"/> would
    /// fall back to, and one the registry does not know for the default branch.</summary>
    public string? RemarkBranch(string? repositoryAlias)
    {
        var alias = string.IsNullOrWhiteSpace(repositoryAlias) ? FallbackAlias() : repositoryAlias;

        return alias is not null && _settings.Current.Find(alias) is { } repository
            ? RemarkBranchOf(repository)
            : null;
    }

    /// <summary>The one rule both answers above keep: the configured devbook branch
    /// when the repository reads a named branch's snapshot, and null — the default
    /// branch — for a clone or the default branch's snapshot.</summary>
    private static string? RemarkBranchOf(GitHubRepositoryRef repository) =>
        repository.DevbookSource is DevbookSourceKind.Branch && !string.IsNullOrWhiteSpace(repository.DevbookBranch)
            ? repository.DevbookBranch.Trim()
            : null;

    /// <summary>The repository an unscoped question is answered for, or null
    /// when it is answered for none: the default repository — the first active
    /// one (local ADR 0029) — in the devbook-only composition, nothing everywhere
    /// else.</summary>
    private string? FallbackAlias() =>
        _useRepositoryFallbackWhenNoAlias ? _settings.Current.DefaultRepository?.Alias : null;

    private DevbookFolderLocation ResolveRepository(string key, string repositoryAlias)
    {
        var repository = _settings.Current.Find(repositoryAlias);
        if (repository is null)
        {
            return DevbookFolderLocation.Unavailable(
                key,
                "Select a configured repository before opening the devbook.");
        }

        return Stamped(ResolveConfigured(key, repository), repository);
    }

    private DevbookFolderLocation ResolveConfigured(string key, GitHubRepositoryRef repository)
    {
        if (DevbookReviewFolders.TryParseKey(key, out var reviewPath)) return ResolveReviewFolder(key, reviewPath, repository);

        var folder = repository.DevbookFolders.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));
        if (folder is null)
        {
            return DevbookFolderLocation.Unavailable(
                key,
                $"{repository.FullName} has no {key} devbook-folder setting.",
                repository.FullName,
                repositoryAlias: repository.Alias);
        }

        if (!folder.Enabled)
        {
            return DevbookFolderLocation.Unavailable(
                key,
                $"{folder.DisplayName} devbook folder is turned off for {repository.FullName}.",
                repository.FullName,
                folder,
                rootPath: repository.CloneDirectory,
                repositoryAlias: repository.Alias);
        }

        if (repository.DevbookSource is DevbookSourceKind.Branch) return ResolveBranch(key, folder, repository);

        return ResolvePath(key, folder, repository.CloneDirectory!, repository, repository.FullName, repository.CloneDirectory);
    }

    /// <summary>
    /// A review folder (local ADR 0077 §2), resolved as a section is: the clone or
    /// the snapshot of the repository's devbook branch, by the same choice (ADR
    /// 0008). Only a folder the registry lists resolves, so a key kept in navigation
    /// state after the folder was removed reads as gone rather than as whatever is
    /// at that path.
    /// </summary>
    private DevbookFolderLocation ResolveReviewFolder(string key, string path, GitHubRepositoryRef repository)
    {
        var listed = repository.ReviewFolders.FirstOrDefault(folder => ReviewFolderPath.Same(folder, path));
        if (listed is null)
        {
            return DevbookFolderLocation.Unavailable(
                key,
                $"{repository.FullName} lists no review folder {path}.",
                repository.FullName,
                rootPath: repository.CloneDirectory,
                repositoryAlias: repository.Alias);
        }

        var folder = DevbookReviewFolders.Setting(listed);
        var location = repository.DevbookSource is DevbookSourceKind.Branch
            ? ResolveBranch(key, folder, repository)
            : ResolvePath(key, folder, repository.CloneDirectory!, repository, repository.FullName, repository.CloneDirectory);

        return location with { ReadOnly = true };
    }

    /// <summary>
    /// Resolves against the cached copy of the repository's branch.
    /// <para>
    /// Never waits on the network. This runs during every panel load, and a
    /// resolution that blocked on GitHub would put it in front of opening a tab.
    /// What it does do is make sure the network has been <em>asked</em>: a branch
    /// nobody has indexed starts its index download here, in the background,
    /// and resolves to "fetching" until it lands; a branch with an index is
    /// served from it and re-checked against its head on a cadence
    /// <see cref="DevbookSnapshotAutoFetch"/> owns. A caller that would rather
    /// wait than be told "fetching" — the menu — goes through
    /// <see cref="PrepareListingAsync"/>, which joins that same download. Refresh
    /// is still never a precondition, which is the rule ADR 0004 states for the
    /// devbook database — it is just no longer something a person has to press
    /// for.
    /// </para>
    /// <para>
    /// Whether the folder exists is asked of the index, not the disk: a branch
    /// whose <c>.arc42</c> has not been fetched yet still <em>has</em> one, and
    /// the menu lists it from the index before a chapter is here.
    /// </para>
    /// </summary>
    private DevbookFolderLocation ResolveBranch(string key, DevbookFolderSetting folder, GitHubRepositoryRef repository)
    {
        var branch = repository.DevbookBranch;

        if (_snapshots is null || _autoFetch is null)
        {
            return DevbookFolderLocation.Unavailable(
                key,
                $"Add a local clone directory for {repository.FullName} in Settings to read the {folder.DisplayName} devbook folder.",
                repository.FullName,
                folder,
                repositoryAlias: repository.Alias);
        }

        var root = _snapshots.SnapshotPath(repository, branch);
        var label = string.IsNullOrWhiteSpace(branch) ? "its default branch" : branch.Trim();
        var subject = string.IsNullOrWhiteSpace(branch)
            ? $"the default branch of {repository.FullName}"
            : $"{repository.FullName} ({label})";
        var snapshot = _snapshots.TryRead(repository, branch);

        // An archived repository is not read from GitHub (local ADR 0029 §4): the
        // snapshot on disk is served as it is, and with none there is nothing on
        // its way to wait for, so the answer says why instead of "fetching".
        if (repository.Archived)
        {
            if (snapshot is not null && SnapshotTree(repository) is { } kept)
            {
                return ResolvePath(key, folder, root, repository, $"{repository.FullName} ({label})", root, DevbookSourceKind.Branch, kept);
            }

            return DevbookFolderLocation.Unavailable(
                key,
                $"{repository.FullName} is archived, and no copy of {subject} was fetched before it was. Unarchive it in Settings to read its devbook.",
                repository.FullName,
                folder,
                rootPath: root,
                repositoryAlias: repository.Alias,
                source: DevbookSourceKind.Branch);
        }

        var fetch = _autoFetch.Ensure(repository, branch, hasSnapshot: snapshot is not null);

        if (snapshot is null || SnapshotTree(repository) is not { } tree)
        {
            // Pending rather than failed while the first download runs: the row
            // and the panel both show it, and both hear the announcement when it
            // lands. Only a fetch that came back with nothing is an error, and
            // then the words are GitHub's rather than a paraphrase.
            return fetch.Failure is null
                ? DevbookFolderLocation.Unavailable(
                    key,
                    $"Fetching {subject} from GitHub…",
                    repository.FullName,
                    folder,
                    rootPath: root,
                    repositoryAlias: repository.Alias,
                    source: DevbookSourceKind.Branch,
                    pending: true)
                : DevbookFolderLocation.Unavailable(
                    key,
                    $"Could not fetch {subject}: {fetch.Failure}",
                    repository.FullName,
                    folder,
                    rootPath: root,
                    repositoryAlias: repository.Alias,
                    source: DevbookSourceKind.Branch);
        }

        // The scope label names the branch rather than just the repository,
        // because "which of these am I reading?" is a real question the moment
        // the same repository can be read two ways.
        return ResolvePath(
            key,
            folder,
            root,
            repository,
            $"{repository.FullName} ({label})",
            root,
            DevbookSourceKind.Branch,
            tree);
    }

    public async Task<DevbookFolderLocation> PrepareListingAsync(
        string key,
        string? repositoryAlias = null,
        CancellationToken cancellationToken = default)
    {
        var location = Resolve(key, repositoryAlias);

        // Served as it is: the files an archived repository's snapshot has are the
        // ones it reads, and nothing is asked of GitHub for it (local ADR 0029 §4).
        if (location.RepositoryArchived || BranchRepository(location) is not { } repository) return location;

        if (_snapshots!.TryRead(repository, repository.DevbookBranch) is null)
        {
            // Resolve has just asked the auto-fetch to take the index, so the
            // download to wait for is the one already in flight — starting a
            // second would list the commit twice for one menu. When there is
            // none, the auto-fetch is sitting on a remembered failure, and that
            // failure is the answer until the settings change or the interval
            // passes; asking GitHub again from here would spend the very
            // requests it exists to ration.
            if (PendingFetch(repository) is { } inFlight)
            {
                await inFlight.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            location = Resolve(key, repositoryAlias);
            if (!location.Available || _snapshots.TryRead(repository, repository.DevbookBranch) is null) return location;
        }

        // The generated titles are part of the listing rather than of any one
        // area: the menu labels its rows from them, and a menu drawn without
        // them keeps its filename labels. A failure here is exactly that
        // fallback, so it is not reported as the folder being unavailable.
        await _snapshots.EnsureAsync(repository, repository.DevbookBranch, ListingFiles, cancellationToken).ConfigureAwait(false);

        return Resolve(key, repositoryAlias);
    }

    public async Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default)
    {
        var location = await PrepareListingAsync(key, repositoryAlias, cancellationToken).ConfigureAwait(false);
        if (!location.Available || location.RepositoryArchived || BranchRepository(location) is not { } repository) return location;

        var folder = FolderRelativePath(location.Folder);
        if (folder is null) return location;

        var selection = relativePaths is null
            ? new[] { DevbookSnapshotSelection.Subtree(folder), DevbookSnapshotSelection.Exclude(RenderedArtifactsFolder) }
            : relativePaths.Select(path => WithinFolder(folder, path)).ToArray();

        var result = await _snapshots!.EnsureAsync(repository, repository.DevbookBranch, selection, cancellationToken).ConfigureAwait(false);
        if (result.Message is null || result.Updated) return location;

        // Nothing landed. What was already here is still readable, so the
        // folder stays available when it holds anything at all; only a folder
        // with nothing in it reports the reason, because a reader of an empty
        // folder would otherwise be told the branch has no chapters.
        var index = _snapshots.TryReadIndex(repository, repository.DevbookBranch);
        var holdsSomething = index is not null && index.Fetched.Any(path =>
            folder.Length == 0 || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));

        return holdsSomething
            ? location
            : DevbookFolderLocation.Unavailable(
                key,
                result.Message,
                repository.FullName,
                location.Folder,
                location.FullPath,
                location.RootPath,
                location.ScopeLabel,
                repository.Alias,
                DevbookSourceKind.Branch);
    }

    public IDevbookFileTree FileTree(DevbookFolderLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return BranchRepository(location) is { } repository && SnapshotTree(repository) is { } tree
            ? tree
            : DevbookDiskFileTree.Instance;
    }

    /// <summary>The files every listing needs, wherever they sit: the generated
    /// titles where a repository commits them. The reading order needs nothing
    /// fetched — it is derived from the names the index already lists (local ADR
    /// 0016), and a <c>_reading-order.json</c> on a branch is ignored.</summary>
    private static readonly string[] ListingFiles =
    [
        DevbookSnapshotSelection.AnyDepth("_meta/index.json")
    ];

    /// <summary>The rendered diagram artifacts beside a chapter. Hundreds of
    /// kilobytes each and read only when a rendered diagram is shown, so an area
    /// is fetched without them — they are the bulk of what the archive used to
    /// carry, and the reason it was slow.</summary>
    private const string RenderedArtifactsFolder = DevbookSnapshotSelection.RenderedArtifactsFolder;

    /// <summary>The repository behind a branch location, or null when the
    /// location is a local folder or this composition has no snapshots.</summary>
    private GitHubRepositoryRef? BranchRepository(DevbookFolderLocation location) =>
        _snapshots is not null
        && location.Source is DevbookSourceKind.Branch
        && !string.IsNullOrWhiteSpace(location.RepositoryAlias)
            ? _settings.Current.Find(location.RepositoryAlias)
            : null;

    /// <summary>The last index read, as a tree, so five areas resolving against
    /// one branch on one load parse its index once rather than five times.</summary>
    private (string Root, string Sha, DevbookSnapshotFileTree Tree)? _lastTree;

    private DevbookSnapshotFileTree? SnapshotTree(GitHubRepositoryRef repository)
    {
        if (_snapshots is null) return null;

        var root = _snapshots.SnapshotPath(repository, repository.DevbookBranch);

        if (_snapshots.TryRead(repository, repository.DevbookBranch) is not { } snapshot) return null;

        var last = _lastTree;
        if (last is { } cached
            && string.Equals(cached.Root, root, StringComparison.OrdinalIgnoreCase)
            && string.Equals(cached.Sha, snapshot.Sha, StringComparison.OrdinalIgnoreCase))
        {
            return cached.Tree;
        }

        if (_snapshots.TryReadIndex(repository, repository.DevbookBranch) is not { } index) return null;

        var tree = new DevbookSnapshotFileTree(root, index.Entries);
        _lastTree = (root, snapshot.Sha, tree);
        return tree;
    }

    /// <summary>Where the folder sits in the repository, <c>/</c>-separated and
    /// empty at the root — or null for a folder pointed outside the repository
    /// by an absolute path, which no branch can carry.</summary>
    private static string? FolderRelativePath(DevbookFolderSetting? folder)
    {
        var path = folder?.EffectivePath ?? string.Empty;
        if (Path.IsPathRooted(path)) return null;

        return DevbookSnapshotSelection.Normalize(path).Trim('/');
    }

    /// <summary>A caller's folder-relative path as a repository-relative one;
    /// the any-depth and exclusion forms are already repository-wide and pass
    /// through.</summary>
    private static string WithinFolder(string folder, string path)
    {
        var trimmed = path.Trim();

        if (trimmed.StartsWith(DevbookSnapshotSelection.AnyDepthPrefix, StringComparison.Ordinal)
            || trimmed.StartsWith(DevbookSnapshotSelection.ExcludePrefix))
        {
            return trimmed;
        }

        var subtree = trimmed.EndsWith('/');
        var relative = DevbookSnapshotSelection.Normalize(trimmed).Trim('/');
        var combined = folder.Length == 0 ? relative : relative.Length == 0 ? folder : $"{folder}/{relative}";

        return subtree ? DevbookSnapshotSelection.Subtree(combined) : combined;
    }

    private static DevbookFolderLocation ResolvePath(
        string key,
        DevbookFolderSetting folder,
        string rootDirectory,
        GitHubRepositoryRef? repository,
        string scopeLabel,
        string? rootPath,
        DevbookSourceKind source = DevbookSourceKind.LocalFolder,
        IDevbookFileTree? tree = null)
    {
        tree ??= DevbookDiskFileTree.Instance;

        // An unconfigured folder is looked for under .devbook/ first and at its
        // legacy root spot second, so a repository still on the root layout
        // reads as it always did. The copy of the setting the location carries
        // names the folder actually found, which is what the fetch selection,
        // the chapter prefixes and the settings row all go on to read.
        var missing = new List<string>();
        foreach (var candidate in folder.CandidatePaths)
        {
            var fullPath = Path.IsPathRooted(candidate)
                ? candidate
                : Path.Combine(rootDirectory, candidate);

            try
            {
                fullPath = Path.GetFullPath(fullPath);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return DevbookFolderLocation.Unavailable(
                    key,
                    $"{folder.DisplayName} devbook folder path is not valid: {ex.Message}",
                    repository?.FullName,
                    folder,
                    fullPath,
                    rootPath,
                    repositoryAlias: repository?.Alias,
                    source: source);
            }

            if (tree.DirectoryExists(fullPath))
            {
                var found = string.Equals(candidate, folder.EffectivePath, StringComparison.Ordinal)
                    ? folder
                    : folder with { ResolvedPath = candidate };

                return new DevbookFolderLocation(
                    key,
                    true,
                    null,
                    repository?.FullName,
                    found,
                    fullPath,
                    rootPath,
                    scopeLabel,
                    repository?.Alias,
                    source);
            }

            missing.Add(fullPath);
        }

        // Worth different words when the tree came from a branch: the folder
        // is not missing from somebody's disk, it is missing from the commit,
        // and telling them to check their clone would send them looking in a
        // folder that has nothing to do with it.
        return DevbookFolderLocation.Unavailable(
            key,
            source is DevbookSourceKind.Branch
                ? $"{scopeLabel} has no {folder.DisplayName} devbook folder at {string.Join(" or ", folder.CandidatePaths)}."
                : $"{folder.DisplayName} devbook folder was not found at {string.Join(" or ", missing)}.",
            repository?.FullName,
            folder,
            missing[0],
            rootPath,
            repositoryAlias: repository?.Alias,
            source: source);
    }
}
