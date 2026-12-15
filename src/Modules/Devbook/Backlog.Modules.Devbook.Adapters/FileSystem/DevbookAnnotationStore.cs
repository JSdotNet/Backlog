using System.Runtime.CompilerServices;
using System.Text.Json;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Abstractions.Rules;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// Keeps a person's remarks on Devbook chapters as one JSON file per
/// repository, in <c>devbook-annotations</c> under the storage folder.
/// <para>
/// Under the storage folder rather than beside the per-user settings because a
/// remark is the person's data on the same terms as their backlog: it belongs
/// to the workspace, moves with it (the folder is one of
/// <see cref="WorkspaceSettingsStore.OwnedRootFolders"/>), and is what a second
/// device wants a copy of. It is deliberately not a table in <c>backlog.db</c>:
/// that file has three owners already and a remark on a repository's chapter is
/// Devbook's, not Work's. And it is deliberately not the devbook database, which
/// local ADRs 0004 and 0015 make a generated build output rebuilt whole from the
/// Markdown — a remark kept there would be lost on the next build and could
/// never leave the machine.
/// </para>
/// <para>
/// One file per repository rather than one for everything, so that the file a
/// person opens to see what they wrote about one repository is that
/// repository's and nobody else's; the name is the alias made safe for a path
/// with a digest beside it, the same folding the caches use. The file is meant
/// to be read: camelCase, indented, tombstones kept until replication has
/// carried them and then kept anyway, because the store has no way to know
/// when every device has seen one and the file is small.
/// </para>
/// <para>
/// Everything is held in memory once read, under one lock, and every write
/// rewrites the one repository file it touched. A file that cannot be read is
/// treated as empty rather than fatal: a corrupt remark file must never stop a
/// chapter from opening, and the fallback matches what every other settings
/// store here does.
/// </para>
/// <para>
/// A relabelled repository takes its remarks along (local ADR 0060 §3;
/// <see cref="IRepositoryAliasKeyedStore"/>): each keeps its id, takes the new alias
/// and a fresh stamp, so the push carries it and the merge by id and stamp (ADR 0011)
/// replaces the old copy everywhere else. A remark is held under one alias only, so a
/// copy that arrives under another moves between the files rather than doubling.
/// </para>
/// </summary>
// Not on JsonFileStore<T>: one file per repository under a root that can move, not one document at one path.
public sealed class DevbookAnnotationStore : IDevbookAnnotationStore, IRepositoryAliasKeyedStore, IJournalledDocumentStore
{
    /// <summary>What <c>revisions.document_kind</c> calls a remark (local ADR 0071 §2).</summary>
    public const string DocumentKind = "remark";

    /// <summary>The folder under the storage root the files go in.</summary>
    public const string FolderName = "devbook-annotations";

    /// <summary>The alias an unscoped chapter is filed under. A storybook page or
    /// a harness with no repository registry still asks for remarks, and the
    /// answer has to be the same key on every call.</summary>
    private const string UnscopedAlias = "";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly Func<string> _rootDirectory;
    private readonly TimeProvider _time;
    private readonly IDevbookFolderSource? _folders;
    private readonly IDocumentRevisionJournal? _journal;
    private readonly Lock _gate = new();

    /// <summary>The root the files below were read from. A different answer
    /// from <see cref="_rootDirectory"/> means the backlog moved, and everything
    /// is read again from the new place.</summary>
    private string? _loadedRoot;

    private Dictionary<string, RepositoryFile> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="rootDirectory">Where the storage folder is right now — asked
    /// on every call rather than fixed, so a backlog moved from Settings takes
    /// its remarks along the way the inbox repository follows the same
    /// pointer.</param>
    /// <param name="time">Stamps the writes a panel makes. Replication's writes
    /// carry their own stamps and never touch it.</param>
    /// <param name="folders">Where this machine has each devbook folder
    /// pointed, so a chapter path can be canonicalized — see
    /// <see cref="Canonical"/>. Optional, and absent it degrades to the
    /// conventional folders rather than failing: a harness or a test with no
    /// repository registry still files its remarks under a stable name.</param>
    /// <param name="journal">Where each remark's prior document is recorded before its
    /// file is written (local ADR 0071 §2). None composed, nothing is journalled.</param>
    public DevbookAnnotationStore(
        Func<string> rootDirectory,
        TimeProvider? time = null,
        IDevbookFolderSource? folders = null,
        IDocumentRevisionJournal? journal = null)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);

        _rootDirectory = rootDirectory;
        _time = time ?? TimeProvider.System;
        _folders = folders;
        _journal = journal;
    }

    /// <summary>A store over one fixed folder — what a test or a harness that
    /// scopes its state to a content root composes.</summary>
    public DevbookAnnotationStore(
        string rootDirectory,
        TimeProvider? time = null,
        IDevbookFolderSource? folders = null,
        IDocumentRevisionJournal? journal = null)
        : this(() => rootDirectory, time, folders, journal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
    }

    public event Action? Changed;

    /// <summary>The folder the files are in right now, for a settings screen to
    /// show.</summary>
    public string Directory => Path.Combine(_rootDirectory(), FolderName);

    public IReadOnlyList<DevbookAnnotation> List(string? repositoryAlias, string chapterPath, string? branch = null)
    {
        ArgumentNullException.ThrowIfNull(chapterPath);

        lock (_gate)
        {
            Load();

            var alias = Key(repositoryAlias);
            if (!_files.TryGetValue(alias, out var file)) return [];

            // The question is canonicalized too, not just the stored key. That is
            // what lets a caller ask in whatever spelling it happens to hold —
            // a document path from a relocated folder, a selection from the menu —
            // and still be asking about the one chapter.
            var chapter = Canonical(alias, chapterPath);
            var asked = DevbookAnnotation.BranchKey(branch);

            return
            [
                .. file.Annotations.Values
                    .Where(annotation => annotation.IsLive)
                    .Where(annotation => string.Equals(annotation.Branch, asked, StringComparison.Ordinal))
                    .Where(annotation => string.Equals(annotation.ChapterPath, chapter, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(annotation => annotation.CreatedAt)
                    .ThenBy(annotation => annotation.Id),
            ];
        }
    }

    public DevbookAnnotation? Find(Guid id)
    {
        lock (_gate)
        {
            Load();

            return FindLoaded(id);
        }
    }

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
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterPath);
        ArgumentOutOfRangeException.ThrowIfNegative(blockIndex);
        ArgumentNullException.ThrowIfNull(author);

        var now = _time.GetUtcNow();

        // Spelled as the caller handed it over. Put settles both addressing
        // fields, and it is the only place that does: canonicalizing here as well
        // would apply it twice, which is not the same as applying it once for
        // every configuration a repository can have, and the value returned would
        // then be the one-pass answer while the store held the two-pass one.
        var annotation = new DevbookAnnotation(
            Guid.NewGuid(),
            Key(repositoryAlias),
            chapterPath,
            blockIndex,
            string.Empty,
            author,
            now,
            now,
            BlockHash: NullIfBlank(blockHash),
            Kind: kind,
            Branch: branch,
            Quote: DevbookAnnotation.QuoteOf(quote));

        // What the store now holds, never what was constructed: a caller that
        // goes on to ask for this remark by its chapter path has to be given the
        // path the next List will answer to.
        return Write(annotation);
    }

    public void Edit(Guid id, string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Mutate(id, annotation => annotation with { Body = body, UpdatedAt = Stamp(annotation) });
    }

    public void SetResolved(Guid id, bool resolved) =>
        Mutate(id, annotation => annotation with { Resolved = resolved, UpdatedAt = Stamp(annotation) });

    /// <summary>
    /// The stamp a local change lands with: now, unless the copy being changed
    /// already carries a later one — then one tick past it.
    /// <para>
    /// The replica keeps whichever copy is stamped later, and stamps come from
    /// each device's own clock. A copy that arrived from a machine whose clock
    /// runs ahead is stamped in this machine's future; an edit of it stamped
    /// "now" here would compare older than the copy it edits, be refused as
    /// stale, and be lost with nothing said. A change made here is by
    /// definition later than the copy it was made to, so its stamp says so
    /// whatever the clocks think.
    /// </para>
    /// </summary>
    private DateTimeOffset Stamp(DevbookAnnotation annotation)
    {
        var stamp = new StrongBox<DateTimeOffset>(_time.GetUtcNow());
        DevbookAnnotationRules.ChangeStampsLater.Apply(stamp, annotation.UpdatedAt, static (now, held) =>
        {
            if (now.Value <= held) now.Value = held.AddTicks(1);
        });
        return stamp.Value;
    }

    public void Delete(Guid id)
    {
        lock (_gate)
        {
            Load();

            if (FindLoaded(id) is not { IsLive: true } annotation) return;

            if (DevbookAnnotationRules.DeletionLeavesTombstone.Check(annotation))
            {
                // Nothing to replicate, so nothing to leave behind: a draft
                // never made it past ListChangedSince.
                RemoveDraft(annotation);
            }
            else
            {
                var at = Stamp(annotation);
                Put(annotation with { DeletedAt = at, UpdatedAt = at });
            }
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Writes a document as replication hands it over — with its chapter path put
    /// into canonical form on the way in.
    /// <para>
    /// This is what makes the key self-healing, and why nothing has to be pushed
    /// to fix a device that once wrote the old spelling. A remark filed under a
    /// relocated folder's path on some other machine arrives here, is filed under
    /// the name every device knows the chapter by, and is found by the panel that
    /// asks for it — without a stamp being touched anywhere, so the merge rules
    /// see exactly what they would have seen.
    /// </para>
    /// </summary>
    public void Apply(DevbookAnnotation replicated)
    {
        ArgumentNullException.ThrowIfNull(replicated);

        Write(replicated);
    }

    /// <summary>
    /// Writes each imported remark whose id no document here holds, tombstones
    /// included, and saves every repository file it touched once.
    /// <para>
    /// The check and the write are under the one lock, so a remark a panel or
    /// replication writes in between can never be overwritten by the import. The
    /// stamps are the import's own — the authored time — and the store's clock is
    /// not asked.
    /// </para>
    /// </summary>
    public int ImportIfAbsent(IReadOnlyList<DevbookAnnotation> imported)
    {
        ArgumentNullException.ThrowIfNull(imported);

        var touched = new HashSet<RepositoryFile>();
        var written = 0;
        var importedAt = _time.GetUtcNow();

        // One change set for the whole import (local ADR 0071 §2), rather than an
        // unknown writer's per document, unless the caller already named one.
        using var change = ChangeContext.BeginIfNone(ChangeActor.System, "Devbook import");

        lock (_gate)
        {
            Load();

            var recorded = new List<(RepositoryFile File, JournalRevision Revision)>();

            foreach (var annotation in imported)
            {
                if (annotation is null || !DevbookAnnotationRules.ImportNeverOverwrites.Check(FindLoaded(annotation.Id))) continue;

                // Every other write lands on this store's clock; an import keeps the stamps
                // the remark was authored with, so it is not pushed as a new change.
                var stamped = new StrongBox<DevbookAnnotation>(annotation with { CreatedAt = importedAt, UpdatedAt = importedAt });
                DevbookAnnotationRules.ImportKeepsAuthoredTime.Apply(stamped, annotation, static (write, authored) => write.Value = authored);

                var revision = Record(annotation.Id, null, stamped.Value);
                var file = Place(stamped.Value!).File;
                touched.Add(file);
                if (revision is not null) recorded.Add((file, revision));
                written++;
            }

            var failed = new HashSet<RepositoryFile>();
            foreach (var file in touched)
            {
                if (!Save(file)) failed.Add(file);
            }

            foreach (var (file, revision) in recorded)
            {
                if (failed.Contains(file)) _journal!.Withdraw(revision);
            }
        }

        if (written > 0) Changed?.Invoke();

        return written;
    }

    public IReadOnlyList<DevbookAnnotation> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate)
        {
            Load();

            return
            [
                .. _files.Values
                    .SelectMany(file => file.Annotations.Values)
                    .Where(DevbookAnnotationRules.DraftStaysOnDevice.Check)
                    .Where(annotation => annotation.UpdatedAt > watermark)
                    .OrderBy(annotation => annotation.UpdatedAt)
                    .ThenBy(annotation => annotation.Id),
            ];
        }
    }

    AliasKeyedStoreKind IRepositoryAliasKeyedStore.Kind => AliasKeyedStoreKind.Replicated;

    IReadOnlyCollection<string> IRepositoryAliasKeyedStore.HeldAliases()
    {
        lock (_gate)
        {
            Load();

            return [.. _files.Values.Where(file => file.Alias.Length > 0 && file.Annotations.Count > 0).Select(file => file.Alias)];
        }
    }

    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        CancellationToken cancellationToken) =>
        ((IRepositoryAliasKeyedStore)this).MoveAliasesAsync(oldToNew, AliasMoveOrigin.Edit, cancellationToken);

    /// <summary>
    /// Moves each named repository's remarks to its new alias, the whole mapping at
    /// once: every source's remarks are taken out before any is placed, so a swap never
    /// runs one move into the other. Tombstones move too, so no device keeps a live
    /// copy under the old alias.
    /// <para>
    /// Ids are unique across repositories, so another file holds the same remark only
    /// when a copy already arrived under another alias. An
    /// <see cref="AliasMoveOrigin.Edit"/> stamps the moved remark now and leaves such a
    /// copy in place; a <see cref="AliasMoveOrigin.Backstop"/> keeps the moved remark's
    /// stamp and keeps whichever copy is later, as the replica merge would.
    /// </para>
    /// </summary>
    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        AliasMoveOrigin origin,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            Load();

            var moving = new List<(RepositoryFile Source, string Target, List<DevbookAnnotation> Annotations)>();

            foreach (var (from, to) in oldToNew)
            {
                var old = Key(from);
                var target = Key(to);

                if (old.Length == 0 || target.Length == 0 || string.Equals(old, target, StringComparison.OrdinalIgnoreCase)) continue;
                if (!_files.TryGetValue(old, out var source) || source.Annotations.Count == 0) continue;

                moving.Add((source, target, [.. source.Annotations.Values]));
            }

            if (moving.Count == 0) return Task.FromResult(false);

            // Every source is written even when another file already held all it had:
            // paired with itself, it is no target, so only its own write decides it.
            var writes = new List<(RepositoryFile Source, RepositoryFile Target)>();

            foreach (var (source, _, _) in moving)
            {
                source.Annotations.Clear();
                writes.Add((source, source));
            }

            foreach (var (source, target, annotations) in moving)
            {
                foreach (var annotation in annotations)
                {
                    var moved = annotation with
                    {
                        RepositoryAlias = target,
                        UpdatedAt = origin == AliasMoveOrigin.Edit ? Stamp(annotation) : annotation.UpdatedAt,
                    };

                    if (HolderOf(annotation.Id) is { } holder)
                    {
                        if (origin == AliasMoveOrigin.Edit || moved.UpdatedAt <= holder.Annotations[annotation.Id].UpdatedAt) continue;

                        holder.Annotations.Remove(annotation.Id);
                        writes.Add((source, holder));
                    }

                    writes.Add((source, Place(moved).File));
                }
            }

            RepositoryFileMove.Commit(
                writes,
                Save,
                file => file.Annotations.Count > 0,
                file =>
                {
                    if (Delete(file)) _files.Remove(file.Alias);
                });
        }

        Changed?.Invoke();

        return Task.FromResult(true);
    }

    /// <summary>The file holding a remark, if any. Must be called under the lock,
    /// after <see cref="Load"/>.</summary>
    private RepositoryFile? HolderOf(Guid id) =>
        _files.Values.FirstOrDefault(file => file.Annotations.ContainsKey(id));

    /// <summary>Deletes a repository file left holding no remark. One that will not go
    /// is read again at the next start, where <see cref="Load"/> keeps the later copy
    /// of each remark it shares with another file and the backstop moves the rest.
    /// </summary>
    private static bool Delete(RepositoryFile file)
    {
        try
        {
            File.Delete(file.Path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Mutate(Guid id, Func<DevbookAnnotation, DevbookAnnotation> change)
    {
        lock (_gate)
        {
            Load();

            if (FindLoaded(id) is not { IsLive: true } annotation) return;

            Put(change(annotation));
        }

        Changed?.Invoke();
    }

    /// <summary>Puts one document in its repository's file, says so, and hands
    /// back the document as stored — which is not always the one passed in, since
    /// <see cref="Put"/> settles the alias and the chapter path on the way.</summary>
    private DevbookAnnotation Write(DevbookAnnotation annotation)
    {
        DevbookAnnotation stored;

        lock (_gate)
        {
            Load();
            stored = Put(annotation);
        }

        Changed?.Invoke();

        return stored;
    }

    /// <summary>One document into its repository's file, on disk and in memory.
    /// The alias on the document decides which file — an applied document names
    /// its own. Must be called under the lock, after <see cref="Load"/>.
    /// <para>
    /// The two addressing fields are settled here rather than at each of the
    /// verbs above, so that every write goes in named the same way whoever made
    /// it: the panel's four, replication's <see cref="Apply"/>, and the tombstone
    /// a delete leaves. The alias has been rewritten on every write since this
    /// store was written; the chapter path joins it for the same reason.
    /// </para></summary>
    private DevbookAnnotation Put(DevbookAnnotation annotation) => Put(annotation, out _);

    /// <inheritdoc cref="Put(DevbookAnnotation)"/>
    /// <param name="annotation">The document to write.</param>
    /// <param name="saved">Whether the file write held.</param>
    private DevbookAnnotation Put(DevbookAnnotation annotation, out bool saved)
    {
        // The prior document goes into the journal before the file is written, and comes
        // back out when the write fails (local ADR 0071 §2).
        var revision = Record(annotation.Id, FindLoaded(annotation.Id), annotation);

        var (file, stored) = Place(annotation);
        saved = Save(file);
        if (!saved && revision is not null) _journal!.Withdraw(revision);

        // A remark is held under one alias. A copy that arrives under another —
        // relabelled on a device that moved it first (local ADR 0060 §3) — leaves
        // the file it was in rather than answering under both.
        foreach (var other in _files.Values)
        {
            if (!ReferenceEquals(other, file) && other.Annotations.Remove(annotation.Id)) Save(other);
        }

        return stored;
    }

    /// <summary>Takes a draft out of its file — a draft never replicated, so it leaves
    /// no tombstone — journalled as a removal. Must be called under the lock.</summary>
    private bool RemoveDraft(DevbookAnnotation annotation)
    {
        var file = _files[annotation.RepositoryAlias];
        var revision = Record(annotation.Id, annotation, null);
        file.Annotations.Remove(annotation.Id);

        if (Save(file)) return true;

        // Kept in memory as the file still has it, so what the panes show stays true.
        file.Annotations[annotation.Id] = annotation;
        if (revision is not null) _journal!.Withdraw(revision);
        return false;
    }

    /// <summary>Records <paramref name="before"/> as the prior document of a write that
    /// leaves <paramref name="after"/> — null when it removes the remark — or nothing when
    /// no journal is composed.</summary>
    private JournalRevision? Record(Guid id, DevbookAnnotation? before, DevbookAnnotation? after) =>
        _journal?.Record(DocumentKind, id.ToString("D"), before is null ? null : Image(before), after?.UpdatedAt);

    // --- Restoring (local ADR 0071 §4) ----------------------------------------

    IReadOnlyCollection<string> IJournalledDocumentStore.DocumentKinds { get; } = [DocumentKind];

    string? IJournalledDocumentStore.HeldStamp(DocumentKey key)
    {
        if (!Guid.TryParse(key.Id, out var id)) return null;

        lock (_gate)
        {
            Load();
            return JournalStamp.Format(FindLoaded(id)?.UpdatedAt);
        }
    }

    string? IJournalledDocumentStore.TitleOf(DocumentKey key, string? before)
    {
        var annotation = Guid.TryParse(key.Id, out var id) ? Find(id) : null;
        annotation ??= before is null ? null : FromImage(before);
        if (annotation is null) return null;

        var body = annotation.Body.ReplaceLineEndings(" ").Trim();
        var chapter = Path.GetFileName(annotation.ChapterPath);
        return body.Length == 0 ? $"Remark on {chapter}" : $"Remark on {chapter}: {(body.Length > 60 ? body[..60] + "…" : body)}";
    }

    RestoreAction IJournalledDocumentStore.ActionFor(DocumentKey key, string? before) =>
        !Guid.TryParse(key.Id, out _) ? RestoreAction.Unsupported
        : before is null ? RestoreAction.Tombstone
        : FromImage(before) is not null ? RestoreAction.Revert
        : RestoreAction.Unsupported;

    /// <summary>
    /// Puts a remark back as <paramref name="before"/> held it, stamped past the copy held
    /// now, or — the change set having posted it — deletes it, leaving the tombstone a
    /// delete leaves so the other devices drop it too; a draft goes without one.
    /// </summary>
    bool IJournalledDocumentStore.Restore(DocumentKey key, string? before, string? held)
    {
        if (!Guid.TryParse(key.Id, out var id)) return false;

        var prior = before is null ? null : FromImage(before);
        if (before is not null && prior is null) return false;

        lock (_gate)
        {
            Load();

            var current = FindLoaded(id);
            if (!string.Equals(JournalStamp.Format(current?.UpdatedAt), held, StringComparison.Ordinal)) return false;

            if (prior is null)
            {
                if (current is not { IsLive: true }) return false;

                if (current.IsDraft)
                {
                    if (!RemoveDraft(current)) return false;
                }
                else
                {
                    var at = Stamp(current);
                    Put(current with { DeletedAt = at, UpdatedAt = at }, out var saved);
                    if (!saved) return false;
                }
            }
            else
            {
                var at = current is null ? _time.GetUtcNow() : Stamp(current);
                Put(prior with { UpdatedAt = at }, out var saved);
                if (!saved) return false;
            }
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>A remark as the journal keeps it: the file's own entry, with the
    /// repository it is filed under.</summary>
    private static string Image(DevbookAnnotation annotation) =>
        JsonSerializer.Serialize(new AnnotationImageDto { RepositoryAlias = annotation.RepositoryAlias, Annotation = ToDto(annotation) }, JsonOptions);

    /// <summary>The remark an image holds, or null when it does not read as one.</summary>
    private static DevbookAnnotation? FromImage(string image)
    {
        try
        {
            if (JsonSerializer.Deserialize<AnnotationImageDto>(image, JsonOptions) is not { Annotation: { } entry } dto
                || entry.Id == Guid.Empty
                || string.IsNullOrWhiteSpace(entry.ChapterPath))
            {
                return null;
            }

            return FromDto(entry, Key(dto.RepositoryAlias), entry.ChapterPath);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DevbookAnnotation FromDto(AnnotationDto entry, string alias, string chapterPath) => new(
        entry.Id,
        alias,
        chapterPath,
        Math.Max(0, entry.BlockIndex),
        entry.Body ?? string.Empty,
        entry.Author ?? string.Empty,
        entry.CreatedAt,
        entry.UpdatedAt,
        entry.Resolved,
        entry.DeletedAt,
        NullIfBlank(entry.BlockHash),
        DevbookAnnotationKinds.Parse(entry.Kind),
        DevbookAnnotation.BranchKey(entry.Branch),
        NullIfBlank(entry.Quote));

    private static AnnotationDto ToDto(DevbookAnnotation annotation) => new()
    {
        Id = annotation.Id,
        ChapterPath = annotation.ChapterPath,
        BlockIndex = annotation.BlockIndex,
        Body = annotation.Body,
        Author = annotation.Author,
        CreatedAt = annotation.CreatedAt,
        UpdatedAt = annotation.UpdatedAt,
        Resolved = annotation.Resolved,
        DeletedAt = annotation.DeletedAt,
        BlockHash = annotation.BlockHash,
        Kind = DevbookAnnotationKinds.Name(annotation.Kind),
        Branch = annotation.Branch,
        Quote = annotation.Quote,
    };

    /// <summary><see cref="Put"/> without the save: the document settled and held
    /// in memory, and the file it went into, for a caller that writes several and
    /// saves each file once. The branch is settled with the other addressing
    /// fields, so a blank one arriving from any writer is the default branch.
    /// Must be called under the lock, after <see cref="Load"/>.</summary>
    private (RepositoryFile File, DevbookAnnotation Stored) Place(DevbookAnnotation annotation)
    {
        var key = Key(annotation.RepositoryAlias);

        if (!_files.TryGetValue(key, out var file))
        {
            file = new RepositoryFile(key, PathFor(key));
            _files[key] = file;
        }

        var stored = annotation with
        {
            RepositoryAlias = key,
            ChapterPath = Canonical(key, annotation.ChapterPath),
            Branch = DevbookAnnotation.BranchKey(annotation.Branch)
        };

        file.Annotations[annotation.Id] = stored;

        return (file, stored);
    }

    /// <summary>
    /// The one name a chapter has on every device, for the repository this remark
    /// belongs to.
    /// <para>
    /// <see cref="DevbookChapterKey.Canonical"/> itself is total — a chapter path
    /// it cannot place still comes back a chapter path rather than an exception,
    /// because refusing to file the remark would be the worse answer, and with no
    /// folder source composed it degrades to the conventional folders. What is
    /// <em>not</em> promised here is the folder source: asking it for the
    /// repository's folders is a call through a port, and an adapter that throws
    /// throws through this. The composed adapter reads settings already in memory
    /// and does not, so this is a note about the boundary rather than a swallowed
    /// failure — catching here would hide a broken adapter behind silently
    /// mis-keyed remarks.
    /// </para>
    /// </summary>
    private string Canonical(string alias, string? chapterPath)
    {
        // The review folders too (local ADR 0077 §3): a remark on review folder
        // design's brief.md is not one on the section's .design/brief.md.
        var canonical = DevbookChapterKey.Canonical(chapterPath, _folders?.Folders(alias), _folders?.ReviewFolders(alias));

        // Only an empty path canonicalizes to nothing, and a remark that somehow
        // carries one keeps whatever it had: losing the address is worse than
        // keeping one nobody can resolve.
        return canonical.Length == 0 ? chapterPath ?? string.Empty : canonical;
    }

    /// <summary>Must be called under the lock, after <see cref="Load"/>.</summary>
    private DevbookAnnotation? FindLoaded(Guid id) =>
        _files.Values
            .Select(file => file.Annotations.GetValueOrDefault(id))
            .FirstOrDefault(annotation => annotation is not null);

    /// <summary>The alias as a key: the empty alias for an unscoped chapter,
    /// and otherwise the alias as given. Case is folded on lookup rather than
    /// here, so the file keeps the spelling the registry has.</summary>
    private static string Key(string? repositoryAlias) =>
        string.IsNullOrWhiteSpace(repositoryAlias) ? UnscopedAlias : repositoryAlias.Trim();

    /// <summary>One spelling for "this remark has no anchor digest".
    /// <para>
    /// A caller with no hash passes null, an older file has the key absent, and
    /// a file hand-edited to <c>""</c> is saying the same thing. Folding all
    /// three to null here means <c>IsAnchored</c> answers the same question
    /// however the remark arrived.
    /// </para>
    /// </summary>
    private static string? NullIfBlank(string? blockHash) =>
        string.IsNullOrWhiteSpace(blockHash) ? null : blockHash.Trim();

    private string PathFor(string key)
    {
        var name = new StrongBox<string>(key);
        DevbookAnnotationRules.NeverWrittenIntoARepository.Apply(name, key, static (file, alias) => file.Value = CachePaths.Safe(alias));
        return Path.Combine(Directory, name.Value + ".json");
    }

    /// <summary>Reads every repository file under the current root, once, and
    /// again whenever the root has moved since. Must be called under the lock.
    /// <para>
    /// This is also where remarks written before the chapter key was pinned get
    /// their canonical name, and reading is all that happens: nothing is written
    /// back from here. Rewriting every repository file at startup would be the
    /// destructive automatic migration
    /// <c>.devbook/arc42/adr/guidelines/0014-persistence-and-repository-boundaries.md</c>
    /// rules out, and it would buy nothing, because the in-memory form is the one
    /// every reader sees from the moment this returns.
    /// </para>
    /// <para>
    /// The canonical names do reach the disk, and it is worth being plain about
    /// when: <see cref="Save"/> serializes a repository's whole file, so the first
    /// ordinary write to that repository — any remark added, edited, resolved or
    /// deleted — persists every canonicalized path in it, not just the row that
    /// was written. That is intended. It is the same rewrite this store has always
    /// done on every write, carrying names that were already settled in memory,
    /// rather than a migration pass dressed up as a save. No stamp is touched
    /// either way, so nothing crosses the push watermark and no device is handed a
    /// migration to merge.
    /// </para></summary>
    private void Load()
    {
        var root = _rootDirectory();

        if (string.Equals(_loadedRoot, root, StringComparison.OrdinalIgnoreCase)) return;

        var files = new Dictionary<string, RepositoryFile>(StringComparer.OrdinalIgnoreCase);
        var directory = Path.Combine(root, FolderName);

        if (System.IO.Directory.Exists(directory))
        {
            foreach (var path in System.IO.Directory.EnumerateFiles(directory, "*.json"))
            {
                if (Read(path) is { } file)
                {
                    files[file.Alias] = file;
                }
            }
        }

        KeepOneCopyOfEach(files.Values);

        _files = files;
        _loadedRoot = root;
    }

    /// <summary>
    /// A remark is held under one alias. Two files can still both hold it after a
    /// relabel whose old file would not be deleted (local ADR 0060 §3): the later copy
    /// is kept and the other forgotten, in memory only, so an edit never lands on the
    /// stale one. The next write to that file drops it from disk.
    /// </summary>
    private static void KeepOneCopyOfEach(IEnumerable<RepositoryFile> files)
    {
        var holders = new Dictionary<Guid, RepositoryFile>();

        foreach (var file in files)
        {
            foreach (var annotation in file.Annotations.Values.ToList())
            {
                if (!holders.TryGetValue(annotation.Id, out var other))
                {
                    holders[annotation.Id] = file;
                }
                else if (annotation.UpdatedAt > other.Annotations[annotation.Id].UpdatedAt)
                {
                    other.Annotations.Remove(annotation.Id);
                    holders[annotation.Id] = file;
                }
                else
                {
                    file.Annotations.Remove(annotation.Id);
                }
            }
        }
    }

    /// <summary>One repository's file, with every remark in it named the way this
    /// machine names that chapter. Two remarks that were filed under two spellings
    /// of the same chapter both survive it and both answer to the one canonical
    /// name — they are separate remarks with separate ids, and the dictionary is
    /// keyed by id, so nothing here can merge or drop one.</summary>
    private RepositoryFile? Read(string path)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<RepositoryFileDto>(File.ReadAllText(path), JsonOptions);
            if (dto is null) return null;

            var file = new RepositoryFile(Key(dto.RepositoryAlias), path);

            foreach (var entry in dto.Annotations)
            {
                if (entry.Id == Guid.Empty || string.IsNullOrWhiteSpace(entry.ChapterPath)) continue;

                file.Annotations[entry.Id] = FromDto(entry, file.Alias, Canonical(file.Alias, entry.ChapterPath));
            }

            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A file nobody can read is a file with nothing in it. The next
            // write to that repository rewrites it whole.
            return null;
        }
    }

    /// <summary>Writes the file whole, answering whether the write held.</summary>
    private static bool Save(RepositoryFile file)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);

            File.WriteAllText(file.Path, JsonSerializer.Serialize(new RepositoryFileDto
            {
                RepositoryAlias = file.Alias,
                Annotations =
                [
                    .. file.Annotations.Values
                        .OrderBy(annotation => annotation.CreatedAt)
                        .ThenBy(annotation => annotation.Id)
                        .Select(ToDto),
                ],
            }, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The remark is on screen and in memory; only the copy for next
            // time is missing. The next write to the file tries again.
            return false;
        }

        return true;
    }

    private sealed class RepositoryFile(string alias, string path)
    {
        public string Alias { get; } = alias;

        public string Path { get; } = path;

        public Dictionary<Guid, DevbookAnnotation> Annotations { get; } = [];
    }

    private sealed class RepositoryFileDto
    {
        public string? RepositoryAlias { get; init; }

        public List<AnnotationDto> Annotations { get; init; } = [];
    }

    /// <summary>A remark as the change journal keeps it.</summary>
    private sealed class AnnotationImageDto
    {
        public string? RepositoryAlias { get; init; }

        public AnnotationDto? Annotation { get; init; }
    }

    private sealed class AnnotationDto
    {
        public Guid Id { get; init; }

        public string? ChapterPath { get; init; }

        public int BlockIndex { get; init; }

        public string? Body { get; init; }

        public string? Author { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public bool Resolved { get; init; }

        public DateTimeOffset? DeletedAt { get; init; }

        /// <summary>Absent from every file written before anchoring carried a
        /// digest. It deserializes to null, which means "trust the index".</summary>
        public string? BlockHash { get; init; }

        /// <summary>One of the four kind names. Absent from every file written
        /// before kinds existed, and read then — or when unknown — as a comment.</summary>
        public string? Kind { get; init; }

        /// <summary>The branch the remark was left on. Absent, or null, for the
        /// default branch, which is every remark written before the field existed.</summary>
        public string? Branch { get; init; }

        /// <summary>The passage the reader had selected when they left the remark.
        /// Absent, or null, when nothing was selected, which is every remark written
        /// before the field existed.</summary>
        public string? Quote { get; init; }
    }
}
