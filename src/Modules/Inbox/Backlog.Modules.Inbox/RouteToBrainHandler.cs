using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// The Brain is asked first and the item marked routed only once the note is written
/// (.devbook/domain/inbox/features.md#routing); the aggregate's refusals are checked before, so a second
/// routing writes no second note. The target is optional: without a Brain it answers
/// <see cref="InboxErrors.BrainUnavailableCode"/>.
/// </summary>
public sealed class RouteToBrainHandler(
    IInboxItemRepository items,
    TimeProvider clock,
    IInboxBrainTarget? target = null)
    : ICommandHandler<RouteToBrain.Command, Result<RouteToBrain.Response>>
{
    public async Task<Result<RouteToBrain.Response>> Handle(
        RouteToBrain.Command command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return InboxErrors.ItemNotFound;

        // The item and the home it goes to are one change set (local ADR 0086 §7).
        using var change = TriageChangeSet.Begin(item.Title);

        if (RouteToBacklogHandler.Refusal(item) is { } refused) return refused;
        if (target is null) return InboxErrors.BrainUnavailable(InboxErrors.NoBrainHere);

        var written = await target
            .WriteNoteAsync(new InboxBrainNoteRequestDto(item.Id, item.Title, item.BodyMd, item.SourceUrl, command.Folder), cancellationToken)
            .ConfigureAwait(false);
        return written switch
        {
            Ok<InboxBrainNoteWrittenDto>(var note) => await RoutedAsync(note).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<RouteToBrain.Response>> RoutedAsync(InboxBrainNoteWrittenDto note)
        {
            // Read again: a note's write can be tried for a while, and the save writes the item whole, so
            // the copy read before it would take back what changed since.
            var current = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
            if (current is null) return InboxErrors.ItemNotFound;
            if (RouteToBacklogHandler.Refusal(current) is { } decidedSince) return decidedSince;

            current.RouteToBrain(clock.GetUtcNow()).Expect("the route To Brain it was checked for");
            await items.SaveAsync(current, cancellationToken).ConfigureAwait(false);

            return new RouteToBrain.Response(current.Id, note.NotePath, note.Area);
        }
    }
}
