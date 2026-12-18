using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>Answers <see cref="IBrainMeetings"/> over the Brain folder the person picked (<c>.devbook/domain/brain/features.md#meetings</c>). The meetings are
/// the database's <c>type: meeting-note</c> notes, the inbox area and the Meetings collection's folder, each kept only when its own block says so; one under
/// a deeper ignored folder is kept marked hidden, and an ignored top folder or dot-folder is left out.</summary>
/// <remarks>The inbox area, picked as <see cref="BrainNoteText.InboxArea"/> picks it, is read from disk so a meeting just added or synced in shows before the
/// rebuild. The one write is a new file, never over another, named as <see cref="BrainInbox.FreeName"/> names one.</remarks>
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
