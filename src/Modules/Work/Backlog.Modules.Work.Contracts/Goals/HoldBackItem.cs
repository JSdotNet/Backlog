using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>HoldBackItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>HoldBackItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class HoldBackItem
{
    /// <summary>Links a task, pull request or plan an impediment holds back. Linking one it holds
    /// back already changes nothing. Refused for an item that does not name its whole identity
    /// (<c>work.impediment.held-back-item-names-its-identity</c>).</summary>
    [ValidatableType]
    public sealed record Command(Guid ImpedimentId, [Required] HeldBackItemDto Item);

    /// <summary>The impediment as it stands once the item is linked.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}
