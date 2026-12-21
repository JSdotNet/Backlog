using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>DeleteItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>DeleteItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DeleteItem
{
    /// <summary>Deletes an item for good — the triage outcome that, unlike
    /// archiving, keeps nothing. The app confirms before it gets here.</summary>
    [OutsideUnitOfWork("The item's attachment folder is removed from disk after its row is deleted.")]
    public sealed record Command(Guid Id);
}
