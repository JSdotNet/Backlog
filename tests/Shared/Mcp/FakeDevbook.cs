using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Tests;

/// <summary>
/// Devbook folders for one repository, pointed at a real directory on disk so
/// a chapter can actually be read.
/// <para>
/// Real files rather than an in-memory tree because the port hands back a path
/// and the tool opens it: a double that answered with text would test everything
/// except the step where a client-supplied path becomes a file, which is the step
/// with the containment check in it.
/// </para>
/// </summary>
// Differs from StubFolderSource: resolves the folders it was given in the current layout, on a branch when set.
internal sealed class FakeDevbookFolderSource(string rootPath, params DevbookFolderSetting[] folders) : IDevbookFolderSource
{
    /// <summary>The keys and paths <c>PrepareContentAsync</c> was asked for, one entry
    /// a path. What says a chapter read named its files rather than fetching the area.</summary>
    public List<(string Key, string? Path)> Prepared { get; } = [];

    /// <summary>The named branch the repository is read from, or null for the
    /// default branch — what <see cref="RemarkBranch"/> answers.</summary>
    public string? Branch { get; init; }

    public string? RemarkBranch(string? repositoryAlias) => repositoryAlias is null ? null : Branch;

    /// <summary>What the folders are read from: a clone, or a branch snapshot whose
    /// disk holds only what was fetched.</summary>
    public DevbookSourceKind Source { get; init; } = DevbookSourceKind.LocalFolder;

    /// <summary>The branch's listing <see cref="FileTree"/> answers, or null for the
    /// disk — what a snapshot with no index on this machine falls back to.</summary>
    public IDevbookFileTree? Listing { get; init; }

    public IDevbookFileTree FileTree(DevbookFolderLocation location) => Listing ?? DevbookDiskFileTree.Instance;

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public void NotifyContentChanged()
    {
    }

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) =>
        repositoryAlias is null ? [] : folders;

    /// <summary>The repository's review folders (local ADR 0089 §4), each read from
    /// <c>rootPath</c> by its key as the real source reads it from the clone.</summary>
    public IReadOnlyList<string> ReviewFolderPaths { get; init; } = [];

    public IReadOnlyList<string> ReviewFolders(string? repositoryAlias) =>
        repositoryAlias is null ? [] : ReviewFolderPaths;

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
    {
        if (DevbookReviewFolders.TryParseKey(key, out var reviewPath)) return ResolveReviewFolder(key, reviewPath, repositoryAlias);

        var folder = folders.FirstOrDefault(candidate =>
            string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase));

        if (folder is null || !folder.Enabled)
        {
            return DevbookFolderLocation.Unavailable(key, $"No '{key}' folder is configured.", repositoryAlias: repositoryAlias);
        }

        var fullPath = Path.Combine(rootPath, folder.EffectivePath);

        return Directory.Exists(fullPath)
            ? new DevbookFolderLocation(
                key,
                Available: true,
                Message: null,
                RepositoryFullName: null,
                folder,
                fullPath,
                RootPath: rootPath,
                ScopeLabel: repositoryAlias,
                RepositoryAlias: repositoryAlias,
                Source: Source)
            : DevbookFolderLocation.Unavailable(
                key,
                $"The '{folder.DisplayName}' folder is not on this machine.",
                folder: folder,
                repositoryAlias: repositoryAlias);
    }

    private DevbookFolderLocation ResolveReviewFolder(string key, string path, string? repositoryAlias)
    {
        var listed = ReviewFolderPaths.FirstOrDefault(folder => ReviewFolderPath.Same(folder, path));
        if (repositoryAlias is null || listed is null)
        {
            return DevbookFolderLocation.Unavailable(key, $"No review folder '{path}' is listed.", repositoryAlias: repositoryAlias);
        }

        var folder = DevbookReviewFolders.Setting(listed);
        var fullPath = Path.Combine(rootPath, listed);

        return Directory.Exists(fullPath)
            ? new DevbookFolderLocation(
                key,
                Available: true,
                Message: null,
                RepositoryFullName: null,
                folder,
                fullPath,
                RootPath: rootPath,
                ScopeLabel: repositoryAlias,
                RepositoryAlias: repositoryAlias,
                ReadOnly: true)
            : DevbookFolderLocation.Unavailable(key, $"The review folder '{listed}' is not on this machine.", folder: folder, repositoryAlias: repositoryAlias);
    }

    public Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (relativePaths is null) Prepared.Add((key, null));
        else Prepared.AddRange(relativePaths.Select(path => (key, (string?)path)));

        return Task.FromResult(Resolve(key, repositoryAlias));
    }
}

/// <summary>
/// The private reading notes, in a list.
/// <para>
/// Keyed the way the real stores key them: both the stored path and the one
/// asked for go through <see cref="DevbookChapterKey.Canonical"/> against
/// <see cref="Folders"/>, so a test about which spelling a tool asks with is
/// answered by the store's contract rather than by how this double compares
/// strings.
/// </para>
/// <para>
/// <c>SetResolved</c> works, because <c>resolve_annotation</c> is a real write and
/// the tests about it need to see what it did — <see cref="Resolved"/> records
/// every call. <c>Add</c> and <c>Edit</c> work only when <see cref="WritesAt"/>
/// is set, for the <c>devbook.decision@1</c> note tools; every other write is
/// refused: no tool here may delete, apply or import a note.
/// </para>
/// </summary>
internal sealed class FakeDevbookAnnotationStore(params DevbookAnnotation[] annotations) : IDevbookAnnotationStore
{
    private readonly List<DevbookAnnotation> _annotations = [.. annotations];

    /// <summary>The folders the chapter keys are canonicalized against — the
    /// repository's configuration, as the real store reads it from its folder
    /// source. Null reads the conventional folders.</summary>
    public IReadOnlyList<DevbookFolderSetting>? Folders { get; init; }

    /// <summary>The (alias, chapter) pairs that were asked for, in order. What
    /// shows how many times, and with which spelling, a tool asked.</summary>
    public List<(string? Alias, string ChapterPath)> Listed { get; } = [];

    /// <summary>Every <c>SetResolved</c> call, in order — so a test can tell a
    /// write that happened once from one that happened twice or not at all.</summary>
    public List<(Guid Id, bool Value)> Resolved { get; } = [];

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public IReadOnlyList<DevbookAnnotation> List(string? repositoryAlias, string chapterPath, string? branch = null)
    {
        Listed.Add((repositoryAlias, chapterPath));

        var chapter = DevbookChapterKey.Canonical(chapterPath, Folders);

        // The real store's own contract: live remarks, drafts included, oldest
        // first. A double that dropped drafts here would make "the tool excludes
        // drafts" true of the double.
        return
        [
            .. _annotations
                .Where(annotation => annotation.IsLive)
                .Where(annotation => annotation.Branch == DevbookAnnotation.BranchKey(branch))
                .Where(annotation => string.Equals(annotation.RepositoryAlias, repositoryAlias ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                .Where(annotation => string.Equals(DevbookChapterKey.Canonical(annotation.ChapterPath, Folders), chapter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(annotation => annotation.CreatedAt)
        ];
    }

    public DevbookAnnotation? Find(Guid id) => _annotations.FirstOrDefault(annotation => annotation.Id == id);

    /// <summary>
    /// The clock <c>Add</c>, <c>Edit</c> and <c>Delete</c> stamp with, or null for a store no
    /// tool may write to — the read-only devbook tools'. Set for the
    /// <c>devbook.decision@1</c> note tools, which post a note, fold a reply
    /// into one and remove the resolved ones.
    /// </summary>
    public DateTimeOffset? WritesAt { get; init; }

    /// <summary>Every remark held, tombstones and drafts included — what a test
    /// reads the store's state back from.</summary>
    public IReadOnlyList<DevbookAnnotation> All => _annotations;

    public DevbookAnnotation Add(
        string? repositoryAlias,
        string chapterPath,
        int blockIndex,
        string author,
        string? blockHash = null,
        DevbookAnnotationKind kind = DevbookAnnotationKind.Comment,
        string? branch = null,
        string? quote = null)
    {
        if (WritesAt is not { } at) throw Written(nameof(Add));

        var added = new DevbookAnnotation(
            Guid.NewGuid(),
            DevbookSubject.AliasKey(repositoryAlias),
            chapterPath,
            blockIndex,
            string.Empty,
            author,
            at,
            at,
            BlockHash: blockHash,
            Kind: kind,
            Branch: DevbookAnnotation.BranchKey(branch),
            Quote: DevbookAnnotation.QuoteOf(quote));

        _annotations.Add(added);
        return added;
    }

    public void Edit(Guid id, string body)
    {
        if (WritesAt is not { } at) throw Written(nameof(Edit));

        var index = _annotations.FindIndex(annotation => annotation.Id == id);
        if (index >= 0) _annotations[index] = _annotations[index] with { Body = body, UpdatedAt = at };
    }

    public void SetResolved(Guid id, bool resolved)
    {
        Resolved.Add((id, resolved));

        var index = _annotations.FindIndex(annotation => annotation.Id == id);
        if (index >= 0) _annotations[index] = _annotations[index] with { Resolved = resolved };
    }

    /// <summary>The real store's own contract, for a store a tool may write to: a
    /// draft is removed outright and anything else becomes a tombstone.</summary>
    public void Delete(Guid id)
    {
        if (WritesAt is not { } at) throw Written(nameof(Delete));

        var index = _annotations.FindIndex(annotation => annotation.Id == id);
        if (index < 0) return;

        if (_annotations[index].IsDraft) _annotations.RemoveAt(index);
        else _annotations[index] = _annotations[index] with { DeletedAt = at, UpdatedAt = at };
    }

    public void Apply(DevbookAnnotation replicated) => throw Written(nameof(Apply));

    public int ImportIfAbsent(IReadOnlyList<DevbookAnnotation> imported) => throw Written(nameof(ImportIfAbsent));

    /// <summary>The store's own contract: everything changed after the watermark,
    /// tombstones included and drafts left out. The open-question check reads the
    /// whole store through it.</summary>
    public IReadOnlyList<DevbookAnnotation> ListChangedSince(DateTimeOffset watermark) =>
    [
        .. _annotations
            .Where(annotation => annotation.UpdatedAt > watermark)
            .Where(annotation => !annotation.IsDraft)
            .OrderBy(annotation => annotation.UpdatedAt)
    ];

    private static InvalidOperationException Written(string member) =>
        new($"A read-only MCP tool called IDevbookAnnotationStore.{member}.");
}

/// <summary>Notes with the fields these tests are about and defaults for the
/// rest.</summary>
internal static class Notes
{
    internal static DevbookAnnotation Note(
        string alias,
        string chapterPath,
        int blockIndex,
        string body = "Worth a second look.",
        bool resolved = false,
        DateTimeOffset? deletedAt = null,
        DateTimeOffset? createdAt = null,
        Guid? id = null)
    {
        var at = createdAt ?? new DateTimeOffset(2026, 9, 22, 9, 0, 0, TimeSpan.Zero);

        return new DevbookAnnotation(
            id ?? Guid.NewGuid(),
            alias,
            chapterPath,
            blockIndex,
            body,
            Author: "SOMEMACHINE",
            at,
            at,
            resolved,
            deletedAt);
    }
}
