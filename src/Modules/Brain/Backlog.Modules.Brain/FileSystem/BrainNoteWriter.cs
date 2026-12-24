using System.Text;

using Backlog.Modules.Brain.Contracts;

namespace Backlog.Modules.Brain.FileSystem;

/// <summary>Answers <see cref="IBrainNoteWriter"/> over the Brain folder the person picked (local ADR 0092 §11): a new Markdown file with the text
/// <see cref="BrainNoteText.Compose"/> makes, in the inbox area or the destination the draft names (<see cref="BrainNoteDestinations.Resolve"/>).
/// An unset or missing Brain is refused in <see cref="BrainFolderSource"/>'s words.</summary>
/// <remarks>The Brain folder is never created here, being a setting to fix; the destination folder is. A taken name gets the next free one, except where a routed
/// Inbox item finds its own earlier note untouched, which it answers (.devbook/domain/inbox/features.md#route-to-brain). The source is told after a write.</remarks>
public sealed class BrainNoteWriter : IBrainNoteWriter, IBrainNotePlanner
{
    /// <summary>What a write without a title answers.</summary>
    public const string NoTitle = "A note needs a title.";

    /// <summary>How many numbered names are tried before giving up.</summary>
    private const int MaxAttempts = 1000;

    /// <summary>How many project notes the destinations list at most, so a
    /// projects area holding a whole archive still opens a picker at once.</summary>
    internal const int MaxProjects = 200;

    /// <summary>What a write into a folder outside the Brain's areas answers.</summary>
    public static string NotAnArea(string folder) => $"\"{folder}\" is not an area of your Brain or a folder in one.";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly BrainFolderSource _brain;
    private readonly Func<string, FileStream> _create;

    public BrainNoteWriter(BrainFolderSource brain)
        : this(brain, static path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, useAsync: true))
    {
    }

    /// <summary>A writer that makes each note's file through <paramref name="create"/>, so a test can break a write half way.</summary>
    internal BrainNoteWriter(BrainFolderSource brain, Func<string, FileStream> create)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(create);
        _brain = brain;
        _create = create;
    }

    public async Task<BrainNoteWrite> WriteAsync(BrainNoteDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (BrainNoteText.TitleOf(draft.Title) is not { } title) return BrainNoteWrite.Refused(NoTitle);

        var location = _brain.Resolve(BrainConventions.FolderKey);
        if (!location.Available || location.FullPath is not { } root)
        {
            return BrainNoteWrite.Refused(location.Message ?? BrainFolderSource.NoBrainFolder);
        }

        var areas = _brain.Areas();
        var inbox = BrainNoteText.InboxArea(areas, BrainConventions.ReadIgnored(root));
        var target = string.IsNullOrWhiteSpace(draft.Folder) ? inbox.Folder : BrainNoteDestinations.Resolve(draft.Folder, areas, inbox);
        if (target is null) return BrainNoteWrite.Refused(NotAnArea(draft.Folder!.Trim()));

        var areaName = BrainNoteDestinations.AreaOf(target, areas, inbox)?.Name ?? inbox.Name;
        var text = BrainNoteText.Compose(title, draft.BodyMd, draft.Source);
        var stem = BrainNoteText.FileStemFor(title);

        try
        {
            var folder = Path.Combine([root, .. target.Split('/')]);
            Directory.CreateDirectory(folder);

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                var name = (attempt == 1 ? stem : $"{stem}-{attempt}") + ".md";
                var path = Path.Combine(folder, name);

                // An item routed To Brain, undone and routed again finds the note
                // its first route wrote. Still exactly that text, nobody has touched
                // it since, and it is that note again rather than a -2 beside it.
                if (draft.Source == BrainNoteSource.Inbox && IsUnchanged(path, text)) return BrainNoteWrite.To(target + "/" + name, areaName);
                if (File.Exists(path) || Directory.Exists(path)) continue;

                FileStream stream;
                try
                {
                    stream = _create(path);
                }
                catch (IOException) when (File.Exists(path) || Directory.Exists(path))
                {
                    // Taken between the look and the create — by the folder's sync,
                    // or a second capture. The next name, as if it had been seen.
                    continue;
                }

                // Created, so the name is this note's: a write that fails from here
                // on takes its own file away rather than moving to the next name and
                // leaving an empty one behind.
                try
                {
                    await using (stream.ConfigureAwait(false))
                    {
                        await stream.WriteAsync(Utf8NoBom.GetBytes(text), cancellationToken).ConfigureAwait(false);
                    }
                }
                catch
                {
                    TryDelete(path, text);
                    throw;
                }

                _brain.NotifyContentChanged();
                return BrainNoteWrite.To(target + "/" + name, areaName);
            }

            return BrainNoteWrite.Refused($"Every name for \"{title}\" in {target} is taken.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainNoteWrite.Refused($"Could not write the note into {target}: {exception.Message}");
        }
    }

    /// <summary>
    /// Where <see cref="WriteAsync"/> would write <paramref name="draft"/> now, without writing it: the
    /// same refusals, and the first name that is neither taken nor in <paramref name="reserved"/> — the
    /// names earlier plans of the same unit of work took — or the untouched note a routed Inbox item
    /// wrote before. Its write comes later, through <see cref="WritePlannedAsync"/>.
    /// </summary>
    BrainNotePlan IBrainNotePlanner.Plan(BrainNoteDraft draft, ISet<string> reserved)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(reserved);

        if (BrainNoteText.TitleOf(draft.Title) is not { } title) return BrainNotePlan.Refused(NoTitle);

        var location = _brain.Resolve(BrainConventions.FolderKey);
        if (!location.Available || location.FullPath is not { } root)
        {
            return BrainNotePlan.Refused(location.Message ?? BrainFolderSource.NoBrainFolder);
        }

        var areas = _brain.Areas();
        var inbox = BrainNoteText.InboxArea(areas, BrainConventions.ReadIgnored(root));
        var target = string.IsNullOrWhiteSpace(draft.Folder) ? inbox.Folder : BrainNoteDestinations.Resolve(draft.Folder, areas, inbox);
        if (target is null) return BrainNotePlan.Refused(NotAnArea(draft.Folder!.Trim()));

        var areaName = BrainNoteDestinations.AreaOf(target, areas, inbox)?.Name ?? inbox.Name;
        var text = BrainNoteText.Compose(title, draft.BodyMd, draft.Source);
        var stem = BrainNoteText.FileStemFor(title);
        var folder = Path.Combine([root, .. target.Split('/')]);

        // The folder now, as the write at once makes it: a folder that cannot be made is refused while
        // the command that asks for the note can still say so.
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainNotePlan.Refused($"Could not write the note into {target}: {exception.Message}") with { Unwritable = true };
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var name = (attempt == 1 ? stem : $"{stem}-{attempt}") + ".md";
            var path = Path.Combine(folder, name);
            if (reserved.Contains(path)) continue;

            if (draft.Source == BrainNoteSource.Inbox && IsUnchanged(path, text)) return new BrainNotePlan(target + "/" + name, areaName, path, text, null, target, stem);
            if (File.Exists(path) || Directory.Exists(path)) continue;

            return new BrainNotePlan(target + "/" + name, areaName, path, text, null, target, stem);
        }

        return BrainNotePlan.Refused($"Every name for \"{title}\" in {target} is taken.");
    }

    /// <summary>
    /// Writes the note <paramref name="plan"/> names, at the name it chose. Idempotent, as a write tried
    /// again must be: a note already there with exactly the planned text is the one an earlier try wrote, and
    /// a file an earlier try left half written is finished, never joined by a second one; one that cannot be
    /// opened yet throws.
    /// A name taken since by another note — a second route, a capture, the folder's sync — moves the
    /// note to the next free name, as the write at once does, so neither note is lost. A folder that
    /// cannot be written throws, so the try is made again and, failing every time, reported.
    /// </summary>
    async Task<BrainNoteWrite> IBrainNotePlanner.WritePlannedAsync(BrainNotePlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Error is { } error) return BrainNoteWrite.Refused(error);

        var text = plan.Text!;
        var folder = Path.GetDirectoryName(plan.FullPath!)!;
        Directory.CreateDirectory(folder);

        // What an earlier try left, then the planned name, then the stem's names in order, as WriteAsync looks.
        IEnumerable<(string Path, string Relative)> Candidates()
        {
            if (plan.Left is { } left) yield return left;
            yield return (plan.FullPath!, plan.RelativePath!);
            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                var name = (attempt == 1 ? plan.Stem : $"{plan.Stem}-{attempt}") + ".md";
                yield return (Path.Combine(folder, name), plan.Target + "/" + name);
            }
        }

        foreach (var (path, relative) in Candidates())
        {
            if (IsUnchanged(path, text)) return BrainNoteWrite.To(relative, plan.Area);
            if (plan.Left?.Path == path && await FinishAsync(path, text, cancellationToken).ConfigureAwait(false))
            {
                _brain.NotifyContentChanged();
                return BrainNoteWrite.To(relative, plan.Area);
            }

            if (File.Exists(path) || Directory.Exists(path)) continue;

            FileStream stream;
            try
            {
                stream = _create(path);
            }
            catch (IOException) when (File.Exists(path) || Directory.Exists(path))
            {
                continue;
            }

            plan.Left = (path, relative);
            try
            {
                await using (stream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(Utf8NoBom.GetBytes(text), cancellationToken).ConfigureAwait(false);
                }
            }
            catch
            {
                if (TryDelete(path, text)) plan.Left = null;
                throw;
            }

            _brain.NotifyContentChanged();
            return BrainNoteWrite.To(relative, plan.Area);
        }

        throw new IOException($"Every name for the note planned at {plan.RelativePath} is taken.");
    }

    public Task<IReadOnlyList<BrainNoteDestination>> ListDestinationsAsync(CancellationToken cancellationToken = default)
    {
        var location = _brain.Resolve(BrainConventions.FolderKey);
        if (!location.Available || location.FullPath is not { } root) return Task.FromResult<IReadOnlyList<BrainNoteDestination>>([]);

        var areas = _brain.Areas();
        var inbox = BrainNoteText.InboxArea(areas, BrainConventions.ReadIgnored(root));

        // The picker offers the area tabs the pane draws (.devbook/domain/brain/requirements.md#tabs-lens-folders-and-collections): a
        // lens folder gives a note its life and a collection gathers it by its type,
        // wherever it is filed, so neither is a place a note is filed into. A write
        // asked for one by name still lands there (Resolve takes every area).
        var tabs = new HashSet<string>(BrainConventions.ReadLayout(root).Areas.Select(tab => tab.Area.Folder), StringComparer.OrdinalIgnoreCase);
        var offered = areas.Where(area => tabs.Contains(area.Folder)).ToList();
        var projects = BrainNoteDestinations.ProjectsArea(offered);

        return Task.FromResult(BrainNoteDestinations.List(offered, inbox, projects is null ? [] : ProjectNotes(root, projects.Folder)));
    }

    /// <summary>The notes under the projects area, as paths relative to the
    /// Brain's root, leaving out dot-folders as the Brain's tabs do. A folder that
    /// cannot be listed lists nothing.</summary>
    private static List<string> ProjectNotes(string root, string projectsFolder)
    {
        var folder = Path.Combine(root, projectsFolder);
        var notes = new List<string>();

        try
        {
            if (!Directory.Exists(folder)) return notes;

            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseSensitive };
            foreach (var file in Directory.EnumerateFiles(folder, "*.md", options))
            {
                var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                if (relative.Split('/').Any(segment => segment.StartsWith('.'))) continue;

                notes.Add(relative);
                if (notes.Count >= MaxProjects) break;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Listed as far as it could be: the areas still stand.
        }

        return notes;
    }

    /// <summary>Whether a note is already at <paramref name="path"/> holding exactly
    /// <paramref name="text"/>, line endings aside — a sync client may have rewritten
    /// those and nothing else. A file that cannot be read is not that note.</summary>
    private static bool IsUnchanged(string path, string text)
    {
        try
        {
            if (!File.Exists(path)) return false;

            var existing = File.ReadAllText(path, Utf8NoBom).Replace("\r\n", "\n", StringComparison.Ordinal);
            return string.Equals(existing, text, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Adds the rest of <paramref name="text"/> to the file an earlier try left at <paramref name="path"/>
    /// when it holds only the start of it, and answers whether it did. A file that holds anything else is
    /// somebody's note and stays as it is; an empty one, or one with just that start, counts as the try's own
    /// whoever made it, and loses no words. Throws when the file cannot be opened.</summary>
    /// <remarks>Never deletes and makes again: nobody else can write from the check to the last byte, so
    /// nothing saved in between is lost.</remarks>
    private static async Task<bool> FinishAsync(string path, string text, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return false;

        var note = Utf8NoBom.GetBytes(text);
        var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, bufferSize: 4096, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            if (!HoldsOnlyTheStartOf(note, file)) return false;

            await file.WriteAsync(note.AsMemory((int)file.Position), cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>Reads <paramref name="file"/> to its end; false, having read nothing, when it is longer than <paramref name="note"/>.</summary>
    private static bool HoldsOnlyTheStartOf(byte[] note, FileStream file)
    {
        if (file.Length > note.Length) return false;

        var held = new byte[(int)file.Length];
        file.ReadExactly(held);
        return note.AsSpan().StartsWith(held);
    }

    /// <summary>Deletes the file a failed write of <paramref name="text"/> made, and answers whether it is gone.
    /// Nobody can write to it from the check to the delete; one that somebody has open for writing, or that
    /// holds other text by now, stays.</summary>
    private static bool TryDelete(string path, string text)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (!HoldsOnlyTheStartOf(Utf8NoBom.GetBytes(text), file)) return false;

            File.Delete(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left for the person to see: the refusal says the write failed.
            return false;
        }
    }
}
