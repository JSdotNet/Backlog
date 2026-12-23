using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;

namespace Backlog.Modules.Events.Services;

/// <summary>
/// One edit of one event, as every pane write that answers the event is: one load, one aggregate call and one
/// save, then the event read back. The aggregate holds every rule; a refusal saves nothing. Shared by the
/// pane's handlers.
/// </summary>
public sealed class KnowledgeEventEdits(IKnowledgeEventRepository events, KnowledgeEventViews views)
{
    /// <summary>Loads the event, applies <paramref name="change"/>, and saves and reads it back unless the
    /// change was refused; <c>knowledge_event.not_found</c> for an event that is not there.
    /// <paramref name="afterSave"/> runs between the save and the read.</summary>
    public async Task<Result<KnowledgeEventDto>> ChangeAsync(
        Guid id,
        Func<KnowledgeEvent, Result> change,
        CancellationToken cancellationToken,
        Func<KnowledgeEvent, Task>? afterSave = null)
    {
        if (await events.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } found)
            return EventsErrors.KnowledgeEventNotFound(id);

        if (change(found) is Failure refused) return refused;

        await events.SaveAsync(found, cancellationToken).ConfigureAwait(false);
        if (afterSave is not null) await afterSave(found).ConfigureAwait(false);
        return await views.ReadAsync(found, cancellationToken).ConfigureAwait(false);
    }
}
