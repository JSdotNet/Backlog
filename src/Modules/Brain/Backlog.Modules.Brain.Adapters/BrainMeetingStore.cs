using System.Text;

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
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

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

    public Task<IReadOnlyList<BrainMeeting>> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private IReadOnlyList<BrainMeeting> Read(CancellationToken cancellationToken)
    {
        if (_brain.BrainRoot is not { } root || !Directory.Exists(root)) return [];

        IReadOnlyList<string> ignoredTop;
        BrainLayout layout;
        string inbox;
        try
        {
            ignoredTop = BrainConventions.ReadIgnored(root);
            layout = BrainConventions.ReadLayout(root);
            inbox = BrainNoteText.InboxArea(_brain.Areas(), ignoredTop).Folder;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var lens = BrainConventions.ReadLens(root);
        var hiddenFolders = layout.IgnoredPaths;
        var candidates = BrainTypedNotes.Candidates(root, layout, BrainMeetings.NoteType, _indexed(root), [inbox], cancellationToken);

        var meetings = new List<BrainMeeting>();
        foreach (var path in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var segments = path.Split('/');
            if (ignoredTop.Contains(segments[0], StringComparer.OrdinalIgnoreCase)) continue;

            var state = segments.Length > 1 && string.Equals(segments[0], inbox, StringComparison.OrdinalIgnoreCase)
                ? BrainMeetingState.ToProcess
                : BrainMeetingState.Processed;
            var hidden = hiddenFolders.Any(folder => BrainTypedNotes.Under(path, folder));

            var full = Path.Combine([root, .. segments]);
            try
            {
                if (!File.Exists(full)) continue;
                if (BrainMeetings.Parse(path, File.ReadAllText(full), state, hidden, lens) is { } meeting) meetings.Add(meeting);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A note being written or synced right now is read on the next change.
            }
        }

        return meetings;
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

            if (BrainNoteText.TitleOf(draft.Title) is null) return BrainNoteWrite.Refused("A meeting needs a title.");

            string? template = null;
            var templatePath = Path.Combine(root, BrainConventionTemplate.NoteTemplatesFolder, "meeting-note.md");
            try
            {
                if (File.Exists(templatePath)) template = await File.ReadAllTextAsync(templatePath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The shipped template stands in for one that cannot be read.
            }

            var composed = BrainMeetings.Compose(draft, template, ShippedTemplate);
            if (composed.Text is not { } text) return BrainNoteWrite.Refused(composed.Error!);

            var folder = "the inbox";
            try
            {
                var inbox = BrainNoteText.InboxArea(_brain.Areas(), BrainConventions.ReadIgnored(root));
                folder = BrainMeetings.CustomerFolder(draft.Customer) is { } customer ? inbox.Folder + "/" + customer : inbox.Folder;
                var fullRoot = Path.GetFullPath(root);

                Directory.CreateDirectory(Path.Combine([fullRoot, .. folder.Split('/')]));
                for (var attempt = 0; ; attempt++)
                {
                    var relative = BrainInbox.FreeName(fullRoot, folder + "/" + BrainMeetings.FileName(draft.Date));
                    var full = Path.Combine([fullRoot, .. relative.Split('/')]);
                    try
                    {
                        var stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        await using (stream.ConfigureAwait(false))
                        {
                            await stream.WriteAsync(Utf8.GetBytes(text), cancellationToken).ConfigureAwait(false);
                        }

                        _brain.NotifyContentChanged();
                        return BrainNoteWrite.To(relative, inbox.Name);
                    }
                    catch (IOException) when (File.Exists(full) && attempt < 100)
                    {
                        // Taken between the look and the write: the next free name.
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return BrainNoteWrite.Refused($"Could not write the meeting into {folder}: {exception.Message}");
            }
        }
        finally
        {
            Gate.Release();
        }
    }
}
