using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers <see cref="IBrainMeetings"/> over the Brain folder the person picked
/// (<c>.devbook/domain/brain/features.md#meetings</c>).
/// <para>
/// The meetings are every note the Brain's database knows as
/// <c>type: meeting-note</c>, every note in the inbox area — where <b>New meeting</b>
/// writes and where a meeting waits, so one just added or just synced in shows
/// before the database is rebuilt — and every note in the Meetings collection's own
/// top folder. Each is read from disk and kept only when its own block says
/// <c>type: meeting-note</c>. One under a deeper ignored folder such as
/// <c>archive/processed</c>, which the database lists as it lists one for a
/// collection tab, is kept marked hidden for <b>Show hidden</b>. A top folder the
/// Brain ignores, such as <c>_templates</c>, and every dot-folder are left out.
/// </para>
/// <para>
/// To process is the inbox area the clarify queue reads, picked the same way
/// (<see cref="BrainNoteText.InboxArea"/>). The one write is a new file, created
/// never over another, named by the rule filing names by
/// (<see cref="BrainInbox.FreeName"/>). After it the source is told its content changed.
/// </para>
/// </summary>
public sealed class BrainMeetingStore : IBrainMeetings
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly BrainFolderSource _brain;
    private readonly Func<string, IEnumerable<string>> _indexed;

    public BrainMeetingStore(BrainFolderSource brain)
        : this(brain, IndexedMeetings)
    {
    }

    /// <param name="brain">The Brain folder.</param>
    /// <param name="indexed">The meeting notes the Brain's database knows, by path
    /// from the root it is handed: the database's rows by default. A host without
    /// a database — a test's Brain — hands its own.</param>
    public BrainMeetingStore(BrainFolderSource brain, Func<string, IEnumerable<string>> indexed)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(indexed);
        _brain = brain;
        _indexed = indexed;
    }

    /// <summary>The shipped <c>_templates/meeting-note.md</c>.</summary>
    public static string ShippedTemplate { get; } =
        BrainConventionTemplate.NoteTemplates.First(template => template.FileName == "meeting-note.md").Content;

    private static IEnumerable<string> IndexedMeetings(string root) => BrainTypedNotes.Indexed(root, BrainMeetings.NoteType);

    /// <summary>The store over the Brain's database at the place
    /// <paramref name="databaseFor"/> names for a folder — a host or test that
    /// keeps its database elsewhere than the app's storage.</summary>
    public static BrainMeetingStore OverDatabase(BrainFolderSource brain, Func<string, string?> databaseFor)
    {
        ArgumentNullException.ThrowIfNull(databaseFor);
        return new BrainMeetingStore(brain, root => BrainTypedNotes.IndexedAt(databaseFor(root), BrainMeetings.NoteType));
    }

    public Task<IReadOnlyList<BrainMeeting>> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private IReadOnlyList<BrainMeeting> Read(CancellationToken cancellationToken)
    {
        if (BrainTypedNotes.Scan(_brain) is not { } scan) return [];

        var inbox = BrainNoteText.InboxArea(scan.Areas, scan.IgnoredTop).Folder;
        return BrainTypedNotes.Read(scan, BrainMeetings.NoteType, _indexed(scan.Root), [inbox], (path, text, hidden) =>
        {
            var segments = path.Split('/');
            var state = segments.Length > 1 && string.Equals(segments[0], inbox, StringComparison.OrdinalIgnoreCase)
                ? BrainMeetingState.ToProcess
                : BrainMeetingState.Processed;
            return BrainMeetings.Parse(path, text, state, hidden, scan.Lens);
        }, cancellationToken);
    }

    public async Task<BrainNoteWrite> AddAsync(BrainMeetingDraft draft, CancellationToken cancellationToken = default)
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

            var template = await BrainTypedNotes.ReadTemplateAsync(root, "meeting-note.md", cancellationToken).ConfigureAwait(false);
            var composed = BrainMeetings.Compose(draft, template, ShippedTemplate);
            if (composed.Text is not { } text) return BrainNoteWrite.Refused(composed.Error!);

            return await BrainTypedNotes.WriteNewAsync(
                _brain,
                root,
                () =>
                {
                    var inbox = BrainNoteText.InboxArea(_brain.Areas(), BrainConventions.ReadIgnored(root));
                    var folder = BrainMeetings.CustomerFolder(draft.Customer) is { } customer ? inbox.Folder + "/" + customer : inbox.Folder;
                    return (folder, inbox.Name);
                },
                BrainMeetings.FileName(draft.Date),
                text,
                "meeting",
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }
}
