using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Modules.Brain;

/// <summary>Answers the Inbox's <see cref="IInboxBrainTarget"/> over the Brain's <see cref="IBrainNoteWriter"/>:
/// an item routed To Brain becomes a note with the item's title, body and link, source <see cref="BrainNoteSource.Inbox"/>.</summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#capture-into-the-brain</remarks>
public sealed class InboxBrainTarget(IBrainNoteWriter writer, IDevbookPersonalSource? brain = null, IBrainFolderSource? folders = null) : IInboxBrainTarget
{
    /// <summary>The notes in the inbox area the writer files into, worked out the way
    /// the writer works it out (<see cref="BrainNoteText.InboxArea"/>). Null without a
    /// folder source to ask, or while the Brain folder is unset or missing. On the
    /// pool: the areas are a disk walk and the count another.</summary>
    public Task<InboxBrainUnfiledDto?> UnfiledNotesAsync(CancellationToken cancellationToken = default)
    {
        if (folders is null) return Task.FromResult<InboxBrainUnfiledDto?>(null);

        return Task.Run(() =>
        {
            if (folders.BrainRoot is not { } root || !folders.BrainFolderPresent()) return null;

            var area = BrainNoteText.InboxArea(folders.Areas(), BrainConventions.ReadIgnored(root));
            var count = BrainConventions.CountNotes(Path.Combine(root, area.Folder));
            return (InboxBrainUnfiledDto?)new InboxBrainUnfiledDto(area.Folder, count);
        }, cancellationToken);
    }

    /// <summary>The Brain folder's own refusal while it cannot be resolved — the
    /// words the writer would refuse in — else null. Without a folder source to ask,
    /// the writer is the only judge, and a route is offered.</summary>
    public string? UnavailableReason =>
        brain?.Resolve(BrainConventions.FolderKey) is { Available: false } location
            ? location.Message ?? BrainRefusals.NoBrainFolder
            : null;

    public async Task<Result<InboxBrainNoteWrittenDto>> WriteNoteAsync(InboxBrainNoteRequestDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var written = await writer
            .WriteAsync(new BrainNoteDraft(request.Title, BodyOf(request), BrainNoteSource.Inbox, request.Folder), cancellationToken)
            .ConfigureAwait(false);

        return written.Written
            ? Result.Success(new InboxBrainNoteWrittenDto(written.RelativePath!, written.Area ?? AreaOf(written.RelativePath!)))
            : Result.Failure<InboxBrainNoteWrittenDto>(InboxErrors.BrainUnavailable(written.Error!));
    }

    public async Task<IReadOnlyList<InboxBrainDestinationDto>> ListDestinationsAsync(CancellationToken cancellationToken = default)
    {
        if (UnavailableReason is not null) return [];

        var destinations = await writer.ListDestinationsAsync(cancellationToken).ConfigureAwait(false);
        return [.. destinations.Select(destination => new InboxBrainDestinationDto(destination.Folder, destination.Label, destination.IsInbox, destination.IsProject))];
    }

    /// <summary>A writer that did not name the area: the note's top folder, as a
    /// tab is named after a discovered one.</summary>
    private static string AreaOf(string relativePath) => BrainConventions.NameFor(relativePath.Split('/')[0]);

    /// <summary>The note's body: the item's, with its source link as the last line
    /// when it has one the body does not already carry.</summary>
    internal static string BodyOf(InboxBrainNoteRequestDto request)
    {
        var body = (request.BodyMd ?? string.Empty).TrimEnd();
        if (request.SourceUrl is not { Length: > 0 } link || body.Contains(link, StringComparison.Ordinal)) return body;

        // An autolink ends at a space or an angle bracket, so those are written
        // percent-encoded, as a browser would send them.
        var source = $"Source: <{link.Replace(" ", "%20", StringComparison.Ordinal).Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal)}>";
        return body.Length == 0 ? source : body + "\n\n" + source;
    }
}
