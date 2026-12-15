using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Devbook.Contracts.Database;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers <see cref="IBrainPeople"/> over the Brain folder the person picked
/// (<c>.devbook/domain/brain/features.md#people</c>).
/// <para>
/// The people are every note the Brain's database knows as <c>type: person</c>,
/// every note in the People collection's own folder, in the folder <b>Add person</b>
/// writes into — so one just added shows before the database is rebuilt — and in
/// every deeper ignored folder, so <b>Show hidden</b> brings one filed there back
/// whatever the database holds (<see cref="BrainTypedNotes.Read{T}"/>). The
/// meetings are the Meetings collection's own reading (<see cref="IBrainMeetings"/>).
/// </para>
/// <para>
/// <b>Mentioned in</b> is read from the Brain's database as the atlas reads links:
/// every edge but <c>contains</c> whose target is a person note's file or one of
/// its headings, from another note. A note under a deeper ignored folder never
/// mentions anyone, whatever the database holds. No database yet, or one that will
/// not answer, mentions nobody.
/// </para>
/// <para>
/// The one write is a new file, created never over another, into the people area
/// (<see cref="BrainPeople.Area"/>), through <see cref="BrainTypedNotes.WriteNewAsync"/>.
/// </para>
/// </summary>
public sealed class BrainPeopleStore : IBrainPeople
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly BrainFolderSource _brain;
    private readonly IBrainMeetings _meetings;
    private readonly Func<string, string?> _databaseFor;

    public BrainPeopleStore(BrainFolderSource brain, IBrainMeetings meetings)
        : this(brain, meetings, BrainDatabaseLocation.ForBrainFolder)
    {
    }

    /// <param name="brain">The Brain folder.</param>
    /// <param name="meetings">The meeting notes Met is read from.</param>
    /// <param name="databaseFor">Where that folder's database is: the app's storage
    /// by default. A test points it at a database it built, or at none.</param>
    public BrainPeopleStore(BrainFolderSource brain, IBrainMeetings meetings, Func<string, string?> databaseFor)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(meetings);
        ArgumentNullException.ThrowIfNull(databaseFor);
        _brain = brain;
        _meetings = meetings;
        _databaseFor = databaseFor;
    }

    public async Task<BrainPeopleRead> ReadAsync(CancellationToken cancellationToken = default)
    {
        var read = await Task.Run(() => ReadPeople(cancellationToken), cancellationToken).ConfigureAwait(false);
        if (read is not { } found) return BrainPeopleRead.Empty;

        var (scan, people) = found;

        var meetings = await _meetings.ReadAsync(cancellationToken).ConfigureAwait(false);
        var mentions = await Task.Run(() => ReadMentions(scan, people, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new BrainPeopleRead(people, meetings, mentions);
    }

    private (BrainNoteScan Scan, IReadOnlyList<BrainPerson> People)? ReadPeople(CancellationToken cancellationToken)
    {
        if (BrainTypedNotes.Scan(_brain) is not { } scan) return null;

        var area = BrainPeople.Area(scan.Areas, scan.IgnoredTop).Folder;
        var indexed = BrainTypedNotes.IndexedAt(_databaseFor(scan.Root), BrainPeople.NoteType);
        var people = BrainTypedNotes.Read(scan, BrainPeople.NoteType, indexed, [area], (path, text, hidden) => BrainPeople.Parse(path, text, hidden, scan.Lens), cancellationToken);
        return (scan, people);
    }

    /// <summary>The links into the people from the Brain's database, each note's
    /// title and life read from the note itself.</summary>
    private IReadOnlyList<BrainPersonMention> ReadMentions(BrainNoteScan scan, IReadOnlyList<BrainPerson> people, CancellationToken cancellationToken)
    {
        if (people.Count == 0) return [];

        var personPaths = new HashSet<string>(people.Select(person => person.Path), StringComparer.OrdinalIgnoreCase);
        var hiddenFolders = scan.Layout.IgnoredPaths;
        var links = new List<(string Person, string Note)>();
        try
        {
            using var database = DevbookDatabase.TryOpen(_databaseFor(scan.Root));
            if (database is null) return [];

            foreach (var edge in database.Edges())
            {
                if (string.Equals(edge.Type, "contains", StringComparison.Ordinal) || edge.Target.StartsWith("repo:", StringComparison.Ordinal)) continue;
                if (!personPaths.TryGetValue(edge.Target.Split('#')[0], out var person)) continue;

                var note = edge.Source.Split('#')[0];
                if (string.Equals(note, person, StringComparison.OrdinalIgnoreCase)) continue;
                if (hiddenFolders.Any(folder => BrainTypedNotes.Under(note, folder))) continue;
                links.Add((person, note));
            }
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            // Busy, or replaced by a rebuild under the read: the next change reads again.
            return [];
        }

        var notes = new Dictionary<string, (string Title, string? Life)?>(StringComparer.OrdinalIgnoreCase);
        var mentions = new List<BrainPersonMention>();
        foreach (var (person, note) in links.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!notes.TryGetValue(note, out var read))
            {
                read = BrainTypedNotes.ReadText(scan.Root, note) is { } text ? Describe(note, text, scan.Lens) : null;
                notes[note] = read;
            }

            if (read is { } found) mentions.Add(new BrainPersonMention(person, note, found.Title, found.Life));
        }

        return mentions;
    }

    private static (string Title, string? Life) Describe(string path, string text, IReadOnlyList<BrainLensFolder> lens)
    {
        var note = BrainInboxNotes.Read(path, text, DateOnly.MinValue);
        var life = note.Properties.FirstOrDefault(p => string.Equals(p.Key, BrainLife.Field, StringComparison.OrdinalIgnoreCase))?.Values.FirstOrDefault();
        return (note.Title, BrainLife.Of(life, path, lens));
    }

    public async Task<BrainNoteWrite> AddAsync(BrainPersonDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var location = _brain.Resolve(BrainConventions.FolderKey);
            if (!location.Available || location.FullPath is not { } root)
            {
                return BrainNoteWrite.Refused(location.Message ?? BrainFolderSource.NoBrainFolder);
            }

            var template = await BrainTypedNotes.ReadTemplateAsync(root, BrainPeople.TemplateFileName, cancellationToken).ConfigureAwait(false);
            var composed = BrainPeople.Compose(draft, template);
            if (composed.Text is not { } text) return BrainNoteWrite.Refused(composed.Error!);

            return await BrainTypedNotes.WriteNewAsync(
                _brain,
                root,
                () =>
                {
                    var area = BrainPeople.Area(_brain.Areas(), BrainConventions.ReadIgnored(root));
                    return (area.Folder, area.Name);
                },
                BrainPeople.FileName(draft.Name),
                text,
                "person",
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }
}
