using System.Runtime.CompilerServices;
using System.Text.Json;
using Backlog.Modules.Devbook.Chapters;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Abstractions.Rules;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Devbook;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// Keeps the workflow state of devbook subjects — proposals, decision records,
/// debt records — as one JSON file per repository, in <c>devbook-subjects</c>
/// under the storage folder.
/// <para>
/// The same home and the same reasons as <see cref="DevbookAnnotationStore"/>:
/// the state is the person's workspace data, so it lives under the storage folder,
/// moves with it (the folder is one of
/// <see cref="WorkspaceSettingsStore.OwnedRootFolders"/>) and replicates to their
/// other devices. It is not a table in <c>backlog.db</c>, which is Work's, and it
/// is never the devbook database, which local ADRs 0004 and 0015 make a build
/// output rebuilt whole from the Markdown — state kept there would be lost on the
/// next build, and state is exactly what devbook's branch-true decision took out
/// of the Markdown.
/// </para>
/// <para>
/// One file per repository, named by the alias made safe for a path with a digest
/// beside it, camelCase and indented so a person can read it. Everything is held
/// in memory once read, under one lock, and every write rewrites the one file it
/// touched. A file that cannot be read counts as empty rather than fatal, as every
/// store here does: a corrupt state file must never stop a chapter from opening.
/// </para>
/// <para>
/// The rules are <see cref="DevbookSubjectRules"/>'; this class only keeps their
/// answer. A refusal comes back with no state, so nothing is written, nothing is
/// raised, and the file is byte-for-byte what it was.
/// </para>
/// <para>
/// The same file keeps the repository's direction map
/// (<see cref="IDevbookSyncDirectionStore"/>) — <c>directions</c> and
/// <c>directionsImportedAt</c> beside <c>subjects</c> — because a direction left
/// the chapter for the same reason a state did, and one file per repository is
/// one place to look. A write of either kind rewrites the file with both; each
/// port has its own <c>Changed</c>, raised only by its own writes. The map is not
/// replicated:
/// <see cref="ListChangedSince"/> and <see cref="Apply"/> are about subjects only,
/// and the sweeps that read the map run on this machine.
/// </para>
/// <para>
/// With a folder source composed, the first read of a repository's map copies in
/// what its <c>domain/</c>, <c>arc42/</c> and <c>design/</c> Markdown still states
/// (<see cref="DevbookSyncMarkdownImport"/>), once, from a clone's working copy
/// only — a repository none of whose folders resolves, or that this machine reads
/// from a branch snapshot, is left unmarked, so it imports when a clone does.
/// </para>
/// <para>
/// A relabelled repository takes its states along (local ADR 0060 §3;
/// <see cref="IRepositoryAliasKeyedStore"/>, replicated). A state's id is derived from
/// its alias, so a moved state is a new document under the id the new alias gives it,
/// stamped now on the editing device so the next push carries it. The old document is
/// dropped from this device and never pushed: the subject wire has no tombstone, and
/// every other device's backstop maps its own copy onto the same new id. The direction
/// map travels nowhere, so it moves separately, on every device, through
/// <see cref="DevbookSyncDirectionAliases"/>.
/// </para>
/// </summary>
// Not on JsonFileStore<T>: one file per repository under a root that can move, not one document at one path.
public sealed class DevbookSubjectStateStore : IDevbookSubjectStateStore, IDevbookSyncDirectionStore, IRepositoryAliasKeyedStore, IJournalledDocumentStore
{
    /// <summary>What <c>revisions.document_kind</c> calls a subject's state (local
    /// ADR 0071 §2).</summary>
    public const string DocumentKind = "devbook-subject";

    /// <summary>The folders whose Markdown the import reads, by the key the
    /// panels resolve them with.</summary>
    private static readonly (string Key, DevbookFolder Folder)[] ImportedFolders =
    [
        (".domain", DevbookFolder.Domain),
        (".arc42", DevbookFolder.Arc42),
        (".design", DevbookFolder.Design),
    ];

    /// <summary>The folder under the storage root the files go in.</summary>
    public const string FolderName = "devbook-subjects";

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

    /// <summary>The root the files below were read from. A different answer from
    /// <see cref="_rootDirectory"/> means the backlog moved, and everything is read
    /// again from the new place.</summary>
    private string? _loadedRoot;

    /// <summary>Keyed by <see cref="DevbookSubject.AliasKey"/>, which already
    /// folds case, so the map compares ordinally.</summary>
    private Dictionary<string, RepositoryFile> _files = new(StringComparer.Ordinal);

    /// <param name="rootDirectory">Where the storage folder is right now — asked
    /// on every call, so a backlog moved from Settings takes its states along.</param>
    /// <param name="time">Stamps the operations. Replication's writes carry their
    /// own stamps and never touch it.</param>
    /// <param name="folders">Where this machine has each devbook folder, for the
    /// one-time import of the directions the Markdown states. None composed, none
    /// imported: the map holds what is set.</param>
    /// <param name="journal">Where each state's prior document is recorded before its
    /// file is written (local ADR 0071 §2). None composed, nothing is journalled.</param>
    public DevbookSubjectStateStore(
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
    public DevbookSubjectStateStore(
        string rootDirectory,
        TimeProvider? time = null,
        IDevbookFolderSource? folders = null,
        IDocumentRevisionJournal? journal = null)
        : this(() => rootDirectory, time, folders, journal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
    }

    /// <summary>Raised after a subject write — an operation or a replicated
    /// <see cref="Apply"/> — never for a direction.</summary>
    public event Action? Changed;

    /// <summary>The direction port's own event, raised by a direction write and
    /// by the import, never by a subject write — so a pane rebuilding its sync
    /// scope is not woken by every replicated subject.</summary>
    event Action? IDevbookSyncDirectionStore.Changed
    {
        add => DirectionsChanged += value;
        remove => DirectionsChanged -= value;
    }

    private event Action? DirectionsChanged;

    public DevbookSubjectState? Get(string? repositoryAlias, DevbookSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        lock (_gate)
        {
            Load();

            return _files.TryGetValue(DevbookSubject.AliasKey(repositoryAlias), out var file)
                ? file.States.GetValueOrDefault(DevbookSubject.IdFor(repositoryAlias, subject))
                : null;
        }
    }

    public IReadOnlyList<DevbookSubjectState> List(string? repositoryAlias)
    {
        lock (_gate)
        {
            Load();

            return _files.TryGetValue(DevbookSubject.AliasKey(repositoryAlias), out var file)
                ? [.. file.States.Values.OrderBy(state => state.Subject.CanonicalKey, StringComparer.Ordinal)]
                : [];
        }
    }

    public DevbookSubjectState? Find(Guid id)
    {
        lock (_gate)
        {
            Load();

            return FindLoaded(id);
        }
    }

    public DevbookSubjectOutcome SetState(string? repositoryAlias, DevbookSubject subject, string state, string by) =>
        Operate(repositoryAlias, subject, (current, at) => DevbookSubjectRules.SetState(current, repositoryAlias, subject, state, by, at));

    public DevbookSubjectOutcome Approve(string? repositoryAlias, DevbookSubject subject, string fingerprint, string by) =>
        Operate(repositoryAlias, subject, (current, at) => DevbookSubjectRules.Approve(current, repositoryAlias, subject, fingerprint, by, at));

    public DevbookSubjectOutcome Accept(string? repositoryAlias, DevbookSubject subject, string fingerprint, string by) =>
        Operate(repositoryAlias, subject, (current, at) => DevbookSubjectRules.Accept(current, repositoryAlias, subject, fingerprint, by, at));

    public bool Apply(DevbookSubjectState replicated)
    {
        ArgumentNullException.ThrowIfNull(replicated);

        lock (_gate)
        {
            Load();

            if (!DevbookSubjectRules.Supersedes(replicated, FindLoaded(replicated.Id))) return false;

            Put(replicated);
        }

        Changed?.Invoke();

        return true;
    }

    public int ImportIfAbsent(IReadOnlyList<DevbookSubjectState> imported)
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

            foreach (var state in imported)
            {
                if (state is null || !DevbookSubjectStateRules.ImportNeverOverwrites.Check(FindLoaded(state.Id))) continue;

                // Every other write lands on this store's clock; an import keeps the stamps
                // the repository authored, so it is not pushed as a new change.
                var stamped = new StrongBox<DevbookSubjectState>(state with { At = importedAt, UpdatedAt = importedAt });
                DevbookSubjectStateRules.ImportKeepsAuthoredTime.Apply(stamped, state, static (write, authored) => write.Value = authored);

                var revision = Record(null, stamped.Value);
                var file = Place(stamped.Value!);
                touched.Add(file);
                if (revision is not null) recorded.Add((file, revision));
                written++;
            }

            // One rewrite per file touched rather than one per state: a repository's
            // import is a batch, and its file is whole either way.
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

    public IReadOnlyList<DevbookSubjectState> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate)
        {
            Load();

            return
            [
                .. _files.Values
                    .SelectMany(file => file.States.Values)
                    .Where(state => state.UpdatedAt > watermark)
                    .OrderBy(state => state.UpdatedAt)
                    .ThenBy(state => state.Id),
            ];
        }
    }

    /// <summary>Every direction stated for the repository, by address, after the
    /// one-time import. Explicit because <see cref="IDevbookSubjectStateStore.List"/>
    /// takes the same argument.</summary>
    IReadOnlyList<DevbookSyncStatement> IDevbookSyncDirectionStore.List(string? repositoryAlias)
    {
        ImportOnce(repositoryAlias);

        lock (_gate)
        {
            Load();

            return _files.TryGetValue(DevbookSubject.AliasKey(repositoryAlias), out var file)
                ? [.. file.Directions.Values.OrderBy(statement => statement.Address, StringComparer.Ordinal)]
                : [];
        }
    }

    public string? Get(string? repositoryAlias, string address)
    {
        if (!DevbookSync.TryAddress(address, out _, out var normalised)) return null;

        ImportOnce(repositoryAlias);

        lock (_gate)
        {
            Load();

            return _files.TryGetValue(DevbookSubject.AliasKey(repositoryAlias), out var file)
                ? file.Directions.GetValueOrDefault(normalised)?.Direction
                : null;
        }
    }

    public DevbookSyncStatement? Set(string? repositoryAlias, string address, string? direction, string by)
    {
        if (!DevbookSync.TryAddress(address, out _, out var normalised))
        {
            throw new ArgumentException($"'{address}' names no devbook folder.", nameof(address));
        }

        if (!string.IsNullOrWhiteSpace(direction) && !DevbookSync.IsDirection(direction))
        {
            throw new ArgumentException(
                $"'{direction}' is not a sync direction: {string.Join(", ", DevbookSync.Directions)}.", nameof(direction));
        }

        // Before the write, as a read does: a direction cleared before the first
        // read would otherwise be put back by the import that read then runs.
        ImportOnce(repositoryAlias);

        DevbookSyncStatement? statement = null;

        lock (_gate)
        {
            Load();

            var file = FileFor(DevbookSubject.AliasKey(repositoryAlias));

            if (string.IsNullOrWhiteSpace(direction))
            {
                if (!file.Directions.Remove(normalised)) return null;
            }
            else
            {
                statement = new DevbookSyncStatement(normalised, direction.Trim().ToLowerInvariant(), by ?? string.Empty, _time.GetUtcNow());
                file.Directions[normalised] = statement;
            }

            Save(file);
        }

        DirectionsChanged?.Invoke();

        return statement;
    }

    public bool IsImported(string? repositoryAlias)
    {
        lock (_gate)
        {
            Load();

            return _files.TryGetValue(DevbookSubject.AliasKey(repositoryAlias), out var file) && file.DirectionsImportedAt is not null;
        }
    }

    public void Import(string? repositoryAlias, IEnumerable<(string Address, string Direction)> stated)
    {
        ArgumentNullException.ThrowIfNull(stated);

        lock (_gate)
        {
            Load();

            var file = FileFor(DevbookSubject.AliasKey(repositoryAlias));
            if (file.DirectionsImportedAt is not null) return;

            var at = _time.GetUtcNow();
            foreach (var (address, direction) in stated)
            {
                if (!DevbookSync.IsDirection(direction) || !DevbookSync.TryAddress(address, out _, out var normalised)) continue;

                file.Directions.TryAdd(normalised, new DevbookSyncStatement(normalised, direction.Trim().ToLowerInvariant(), DevbookSyncStatement.ImportedBy, at));
            }

            file.DirectionsImportedAt = at;
            Save(file);
        }

        DirectionsChanged?.Invoke();
    }

    AliasKeyedStoreKind IRepositoryAliasKeyedStore.Kind => AliasKeyedStoreKind.Replicated;

    /// <summary>The aliases with a subject state — the replicated half. The direction
    /// map is <see cref="DevbookSyncDirectionAliases"/>'.</summary>
    IReadOnlyCollection<string> IRepositoryAliasKeyedStore.HeldAliases() =>
        HeldAliases(file => file.States.Count > 0);

    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        CancellationToken cancellationToken) =>
        ((IRepositoryAliasKeyedStore)this).MoveAliasesAsync(oldToNew, AliasMoveOrigin.Edit, cancellationToken);

    /// <summary>
    /// Moves each named repository's states to its new alias, the whole mapping at
    /// once: every source's states are taken out before any is placed, so a swap never
    /// runs one move into the other. A moved state is filed under
    /// <see cref="DevbookSubject.IdFor"/> of its new alias.
    /// <para>
    /// An <see cref="AliasMoveOrigin.Edit"/> stamps it now and leaves a state the
    /// target already holds for the subject in place (the kept repository's, ADR 0060
    /// §1). A <see cref="AliasMoveOrigin.Backstop"/> keeps its stamp and keeps the
    /// later of the two — a write here the editing device never saw is not lost to
    /// its re-keyed copy.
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

            var moving = Sources(oldToNew, file => file.States.Count > 0);
            if (moving.Count == 0) return Task.FromResult(false);

            var taken = moving.Select(move => (move.Source, move.Target, States: move.Source.States.Values.ToList())).ToList();
            foreach (var (source, _, _) in taken) source.States.Clear();

            var writes = new List<(RepositoryFile Source, RepositoryFile Target)>();

            foreach (var (source, target, states) in taken)
            {
                var file = FileFor(target);
                writes.Add((source, file));

                foreach (var state in states)
                {
                    var id = DevbookSubject.IdFor(target, state.Subject);
                    var moved = state with
                    {
                        Id = id,
                        RepositoryAlias = target,
                        UpdatedAt = origin == AliasMoveOrigin.Edit ? Stamp(state) : state.UpdatedAt,
                    };

                    if (file.States.TryGetValue(id, out var held)
                        && !(origin == AliasMoveOrigin.Backstop && DevbookSubjectRules.Supersedes(moved, held)))
                    {
                        continue;
                    }

                    file.States[id] = moved;
                }
            }

            Commit(writes);
        }

        Changed?.Invoke();

        return Task.FromResult(true);
    }

    /// <summary>The aliases with a direction or the imported mark, for
    /// <see cref="DevbookSyncDirectionAliases"/>.</summary>
    internal IReadOnlyCollection<string> HeldDirectionAliases() =>
        HeldAliases(file => file.Directions.Count > 0 || file.DirectionsImportedAt is not null);

    /// <summary>
    /// Moves each named repository's direction map and imported mark to its new alias,
    /// the whole mapping at once; the target's directions and mark win. Device-local
    /// (the subject wire carries neither), so every device runs it from the registry's
    /// move groups through <see cref="DevbookSyncDirectionAliases"/>.
    /// </summary>
    internal bool MoveDirectionAliases(IReadOnlyDictionary<string, string> oldToNew)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);

        lock (_gate)
        {
            Load();

            var moving = Sources(oldToNew, file => file.Directions.Count > 0 || file.DirectionsImportedAt is not null);
            if (moving.Count == 0) return false;

            var taken = moving
                .Select(move => (move.Source, move.Target, Directions: move.Source.Directions.Values.ToList(), ImportedAt: move.Source.DirectionsImportedAt))
                .ToList();

            foreach (var (source, _, _, _) in taken)
            {
                source.Directions.Clear();
                source.DirectionsImportedAt = null;
            }

            var writes = new List<(RepositoryFile Source, RepositoryFile Target)>();

            foreach (var (source, target, directions, importedAt) in taken)
            {
                var file = FileFor(target);
                writes.Add((source, file));

                foreach (var statement in directions)
                {
                    file.Directions.TryAdd(statement.Address, statement);
                }

                file.DirectionsImportedAt ??= importedAt;
            }

            Commit(writes);
        }

        DirectionsChanged?.Invoke();

        return true;
    }

    /// <summary>The aliases whose file keeps what <paramref name="holds"/> asks for;
    /// the unscoped alias is no repository and is never moved.</summary>
    private List<string> HeldAliases(Func<RepositoryFile, bool> holds)
    {
        lock (_gate)
        {
            Load();

            return [.. _files.Values.Where(file => file.Alias.Length > 0 && holds(file)).Select(file => file.Alias)];
        }
    }

    /// <summary>The files a mapping moves something out of, each with its target alias
    /// as the store keys it. Must be called under the lock, after <see cref="Load"/>.</summary>
    private List<(RepositoryFile Source, string Target)> Sources(
        IReadOnlyDictionary<string, string> oldToNew,
        Func<RepositoryFile, bool> holds)
    {
        var moving = new List<(RepositoryFile Source, string Target)>();

        foreach (var (from, to) in oldToNew)
        {
            var old = DevbookSubject.AliasKey(from);
            var target = DevbookSubject.AliasKey(to);

            if (old.Length == 0 || target.Length == 0 || old == target) continue;
            if (!_files.TryGetValue(old, out var source) || !holds(source)) continue;

            moving.Add((source, target));
        }

        return moving;
    }

    /// <summary>Writes a move, targets before sources (<see cref="RepositoryFileMove"/>).
    /// A source left holding nothing is deleted and forgotten. Must be called under the
    /// lock.</summary>
    private void Commit(List<(RepositoryFile Source, RepositoryFile Target)> writes) =>
        RepositoryFileMove.Commit(
            writes,
            Save,
            file => file.HoldsAnything,
            file =>
            {
                if (Delete(file)) _files.Remove(file.Alias);
            });

    /// <summary>Deletes a repository file left holding nothing. One that will not go
    /// is read again at the next start, empty of what was moved only in this run's
    /// memory, so the backstop moves it once more.</summary>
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

    /// <summary>
    /// The import the first read of a repository's map runs, when a folder source
    /// is composed and the repository is not marked yet. The Markdown is scanned
    /// outside the lock — a whole <c>domain/</c> folder is not something every
    /// other caller should wait behind — and <see cref="Import"/> checks the mark
    /// again under it, so two first reads at once import once.
    /// </summary>
    private void ImportOnce(string? repositoryAlias)
    {
        if (_folders is null || IsImported(repositoryAlias)) return;

        if (ReadMarkdown(repositoryAlias) is { } stated) Import(repositoryAlias, stated);
    }

    /// <summary>
    /// What the repository's folders state, or null — the repository then stays
    /// unmarked and is asked again on the next read — when none of them resolves
    /// to a folder on disk, one could not be read, or the answer would be partial.
    /// <para>
    /// Only a clone's working copy is imported. A branch snapshot holds the files
    /// somebody has opened, not the folder, so a scan of it would mark the
    /// repository done with values missing — and one still being fetched holds
    /// less. All three folders are resolved before any is scanned: if one is
    /// pending or is a snapshot, nothing is read. A repository this machine reads
    /// only from a branch is therefore not imported; its map holds what is set.
    /// </para>
    /// </summary>
    private List<(string Address, string Direction)>? ReadMarkdown(string? repositoryAlias)
    {
        var locations = ImportedFolders
            .Select(entry => (Location: _folders!.Resolve(entry.Key, repositoryAlias), entry.Folder))
            .ToList();

        if (locations.Any(entry => entry.Location.Pending
            || (entry.Location.Available && entry.Location.Source is not DevbookSourceKind.LocalFolder)))
        {
            return null;
        }

        var readable = locations
            .Where(entry => entry.Location.Available && !string.IsNullOrWhiteSpace(entry.Location.FullPath))
            .ToList();
        if (readable.Count == 0) return null;

        var stated = new List<(string, string)>();

        try
        {
            foreach (var (location, folder) in readable)
            {
                stated.AddRange(DevbookSyncMarkdownImport.Read(location.FullPath!, folder));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return stated;
    }

    /// <summary>One operation under the lock: the current state read, the rules
    /// asked, and only an answer that is not a refusal written and raised.</summary>
    private DevbookSubjectOutcome Operate(
        string? repositoryAlias,
        DevbookSubject subject,
        Func<DevbookSubjectState?, DateTimeOffset, DevbookSubjectOutcome> operation)
    {
        ArgumentNullException.ThrowIfNull(subject);

        DevbookSubjectOutcome outcome;

        lock (_gate)
        {
            Load();

            var current = FindLoaded(DevbookSubject.IdFor(repositoryAlias, subject));
            outcome = operation(current, Stamp(current));

            if (!DevbookSubjectStateRules.RefusalWritesNothing.Check(outcome)) return outcome;

            if (outcome.State is { } state) Put(state);
        }

        Changed?.Invoke();

        return outcome;
    }

    /// <summary>
    /// The stamp a local operation lands with: now, unless the state being changed
    /// already carries a later one — then one tick past it. The replica keeps the
    /// later copy, and a copy that arrived from a machine whose clock runs ahead is
    /// stamped in this machine's future; an operation here is by definition later
    /// than the state it was made to, so its stamp says so whatever the clocks
    /// think. The same rule <see cref="DevbookAnnotationStore"/> keeps.
    /// </summary>
    private DateTimeOffset Stamp(DevbookSubjectState? current)
    {
        var stamp = new StrongBox<DateTimeOffset>(_time.GetUtcNow());
        if (current is null) return stamp.Value;

        DevbookSubjectStateRules.ChangeStampsLater.Apply(stamp, current.UpdatedAt, static (now, held) =>
        {
            if (now.Value <= held) now.Value = held.AddTicks(1);
        });
        return stamp.Value;
    }

    /// <summary>One document into its repository's file, on disk and in memory, its
    /// prior document recorded in the journal first and taken back out when the file
    /// write fails. Must be called under the lock, after <see cref="Load"/>.</summary>
    private bool Put(DevbookSubjectState state)
    {
        var revision = Record(FindLoaded(state.Id), state);

        if (Save(Place(state))) return true;

        if (revision is not null) _journal!.Withdraw(revision);
        return false;
    }

    /// <summary>Records <paramref name="before"/> as the prior document of the write
    /// that leaves <paramref name="after"/> — null when it removes the state — or
    /// nothing when no journal is composed.</summary>
    private JournalRevision? Record(DevbookSubjectState? before, DevbookSubjectState? after)
    {
        var id = (after ?? before)!.Id;
        return _journal?.Record(DocumentKind, id.ToString("D"), before is null ? null : Image(before), after?.UpdatedAt);
    }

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
        var state = Guid.TryParse(key.Id, out var id) ? Find(id) : null;
        state ??= before is null ? null : FromImage(before);

        return state is null ? null : $"{state.Subject.Key}: {state.State}";
    }

    RestoreAction IJournalledDocumentStore.ActionFor(DocumentKey key, string? before) =>
        !Guid.TryParse(key.Id, out _) ? RestoreAction.Unsupported
        : before is null ? RestoreAction.Tombstone
        : FromImage(before) is not null ? RestoreAction.Revert
        : RestoreAction.Unsupported;

    /// <summary>
    /// Puts a subject back to the state <paramref name="before"/> held, stamped past the
    /// one held now, or — the change set having set its first state — takes its state
    /// away, so the subject reads as it did before. The subject wire has no tombstone, so
    /// the removal is this device's; another device keeps the state it holds.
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
                if (current is null) return false;

                var file = _files[DevbookSubject.AliasKey(current.RepositoryAlias)];
                var revision = Record(current, null);
                file.States.Remove(id);

                if (!Save(file))
                {
                    file.States[id] = current;
                    if (revision is not null) _journal!.Withdraw(revision);
                    return false;
                }
            }
            else
            {
                if (!Put(prior with { UpdatedAt = Stamp(current) })) return false;
            }
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>A state as the journal keeps it: the file's own entry, with the
    /// repository it is filed under.</summary>
    private static string Image(DevbookSubjectState state) =>
        JsonSerializer.Serialize(new SubjectImageDto { RepositoryAlias = state.RepositoryAlias, Subject = ToDto(state) }, JsonOptions);

    /// <summary>The state an image holds, or null when it does not read as one.</summary>
    private static DevbookSubjectState? FromImage(string image)
    {
        try
        {
            return JsonSerializer.Deserialize<SubjectImageDto>(image, JsonOptions) is { Subject: { } entry } dto
                ? FromDto(entry, DevbookSubject.AliasKey(dto.RepositoryAlias))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One document into its repository's file in memory, under the
    /// alias as every lookup folds it; the file it went into comes back for the
    /// caller to save. Must be called under the lock, after
    /// <see cref="Load"/>.</summary>
    private RepositoryFile Place(DevbookSubjectState state)
    {
        var key = DevbookSubject.AliasKey(state.RepositoryAlias);
        var file = FileFor(key);

        file.States[state.Id] = state with { RepositoryAlias = key };

        return file;
    }

    /// <summary>The repository's file, created in memory when it has none yet.
    /// Must be called under the lock, after <see cref="Load"/>.</summary>
    private RepositoryFile FileFor(string key)
    {
        if (!_files.TryGetValue(key, out var file))
        {
            file = new RepositoryFile(key, PathFor(key));
            _files[key] = file;
        }

        return file;
    }

    /// <summary>Must be called under the lock, after <see cref="Load"/>.</summary>
    private DevbookSubjectState? FindLoaded(Guid id) =>
        _files.Values
            .Select(file => file.States.GetValueOrDefault(id))
            .FirstOrDefault(state => state is not null);

    private string PathFor(string key)
    {
        var name = new StrongBox<string>(key);
        DevbookSubjectStateRules.NeverWrittenIntoARepository.Apply(name, key, static (file, alias) => file.Value = CachePaths.Safe(alias));
        return Path.Combine(_rootDirectory(), FolderName, name.Value + ".json");
    }

    /// <summary>Reads every repository file under the current root, once, and
    /// again whenever the root has moved since. Must be called under the
    /// lock.</summary>
    private void Load()
    {
        var root = _rootDirectory();

        if (string.Equals(_loadedRoot, root, StringComparison.OrdinalIgnoreCase)) return;

        var files = new Dictionary<string, RepositoryFile>(StringComparer.Ordinal);
        var directory = Path.Combine(root, FolderName);

        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (Read(path) is { } file)
                {
                    files[file.Alias] = file;
                }
            }
        }

        _files = files;
        _loadedRoot = root;
    }

    /// <summary>One repository's file. An entry this version cannot name — an
    /// unknown kind, a blank key, a decision record with no pull request — is
    /// skipped rather than failing the file: it is state nobody here could ask
    /// for, and the rest of the file is still good. So is JSON that parses with no
    /// list (<c>"subjects": null</c>) or a hole in it: the type says neither can
    /// happen, the file on disk says what it likes, and a throw here would escape
    /// the catch below and stop every chapter from opening.</summary>
    private static RepositoryFile? Read(string path)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<RepositoryFileDto>(File.ReadAllText(path), JsonOptions);
            if (dto is null) return null;

            var file = new RepositoryFile(DevbookSubject.AliasKey(dto.RepositoryAlias), path);

            foreach (var entry in dto.Subjects ?? [])
            {
                if (entry is not null && FromDto(entry, file.Alias) is { } state) file.States[entry.Id] = state;
            }

            // A direction is skipped the same way: no address this version can
            // place, or a value outside the five, is nothing a reading could use.
            foreach (var entry in dto.Directions ?? [])
            {
                if (entry is null || !DevbookSync.IsDirection(entry.Direction) || !DevbookSync.TryAddress(entry.Address, out _, out var address)) continue;

                file.Directions[address] = new DevbookSyncStatement(address, entry.Direction!.Trim().ToLowerInvariant(), entry.By ?? string.Empty, entry.At);
            }

            file.DirectionsImportedAt = dto.DirectionsImportedAt;

            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A file nobody can read is a file with nothing in it. The next write
            // to that repository rewrites it whole.
            return null;
        }
    }

    /// <summary>One file entry as a state, or null for one this version cannot name.</summary>
    private static DevbookSubjectState? FromDto(SubjectStateDto entry, string alias) =>
        entry.Id == Guid.Empty || ToSubject(entry) is not { } subject || string.IsNullOrWhiteSpace(entry.State)
            ? null
            : new DevbookSubjectState(
                entry.Id,
                alias,
                subject,
                entry.State,
                entry.By ?? string.Empty,
                entry.At,
                ToDecision(entry.Approval),
                ToDecision(entry.Acceptance),
                entry.UpdatedAt);

    private static SubjectStateDto ToDto(DevbookSubjectState state) => new()
    {
        Id = state.Id,
        Kind = DevbookSubjects.KindName(state.Subject.Kind),
        Key = state.Subject.Key,
        PullRequest = state.Subject.PullRequest,
        State = state.State,
        By = state.By,
        At = state.At,
        Approval = FromDecision(state.Approval),
        Acceptance = FromDecision(state.Acceptance),
        UpdatedAt = state.UpdatedAt,
    };

    private static DevbookSubject? ToSubject(SubjectStateDto entry)
    {
        if (!DevbookSubjects.TryParseKind(entry.Kind, out var kind)) return null;

        try
        {
            return new DevbookSubject(kind, entry.Key ?? string.Empty, entry.PullRequest);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static DevbookSubjectDecision? ToDecision(DecisionDto? dto) =>
        dto is null ? null : new DevbookSubjectDecision(dto.By ?? string.Empty, dto.At, dto.Fingerprint ?? string.Empty);

    private static DecisionDto? FromDecision(DevbookSubjectDecision? decision) =>
        decision is null ? null : new DecisionDto { By = decision.By, At = decision.At, Fingerprint = decision.Fingerprint };

    /// <summary>Writes the file whole, answering whether the write held.</summary>
    private static bool Save(RepositoryFile file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);

            File.WriteAllText(file.Path, JsonSerializer.Serialize(new RepositoryFileDto
            {
                RepositoryAlias = file.Alias,
                Subjects =
                [
                    .. file.States.Values
                        .OrderBy(state => state.Subject.CanonicalKey, StringComparer.Ordinal)
                        .Select(ToDto),
                ],
                Directions =
                [
                    .. file.Directions.Values
                        .OrderBy(statement => statement.Address, StringComparer.Ordinal)
                        .Select(statement => new DirectionDto
                        {
                            Address = statement.Address,
                            Direction = statement.Direction,
                            By = statement.By,
                            At = statement.At,
                        }),
                ],
                DirectionsImportedAt = file.DirectionsImportedAt,
            }, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The state is in memory and on screen; only the copy for next time is
            // missing. The next write to the file tries again.
            return false;
        }

        return true;
    }

    private sealed class RepositoryFile(string alias, string path)
    {
        public string Alias { get; } = alias;

        public string Path { get; } = path;

        public Dictionary<Guid, DevbookSubjectState> States { get; } = [];

        /// <summary>By normalised address, compared ordinally.</summary>
        public Dictionary<string, DevbookSyncStatement> Directions { get; } = new(StringComparer.Ordinal);

        /// <summary>When the Markdown's directions were copied in; null until
        /// then.</summary>
        public DateTimeOffset? DirectionsImportedAt { get; set; }

        /// <summary>Whether the file keeps anything under its alias — a state, a
        /// direction or the imported mark.</summary>
        public bool HoldsAnything => States.Count > 0 || Directions.Count > 0 || DirectionsImportedAt is not null;
    }

    private sealed class RepositoryFileDto
    {
        public string? RepositoryAlias { get; init; }

        /// <summary>Nullable, entries too, because that is what a file on disk can
        /// hold; <see cref="Read"/> takes either as nothing.</summary>
        public List<SubjectStateDto?>? Subjects { get; init; } = [];

        /// <summary>Nullable for the same reason, and absent from every file
        /// written before the map existed.</summary>
        public List<DirectionDto?>? Directions { get; init; } = [];

        public DateTimeOffset? DirectionsImportedAt { get; init; }
    }

    private sealed class DirectionDto
    {
        /// <summary>The block's folder-qualified address.</summary>
        public string? Address { get; init; }

        public string? Direction { get; init; }

        public string? By { get; init; }

        public DateTimeOffset At { get; init; }
    }

    private sealed class SubjectStateDto
    {
        public Guid Id { get; init; }

        /// <summary>The contract's name for the kind: <c>proposal</c>,
        /// <c>decision</c> or <c>debt</c>.</summary>
        public string? Kind { get; init; }

        /// <summary>The change's folder name, or the record's repository
        /// path.</summary>
        public string? Key { get; init; }

        public int? PullRequest { get; init; }

        public string? State { get; init; }

        public string? By { get; init; }

        public DateTimeOffset At { get; init; }

        public DecisionDto? Approval { get; init; }

        public DecisionDto? Acceptance { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }
    }

    /// <summary>A state as the change journal keeps it.</summary>
    private sealed class SubjectImageDto
    {
        public string? RepositoryAlias { get; init; }

        public SubjectStateDto? Subject { get; init; }
    }

    private sealed class DecisionDto
    {
        public string? By { get; init; }

        public DateTimeOffset At { get; init; }

        public string? Fingerprint { get; init; }
    }
}
