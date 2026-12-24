using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>ReleaseItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ReleaseItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReleaseItem
{
    /// <summary>Unlinks an item an impediment held back. Unlinking one it does not hold back
    /// changes nothing and is answered as <c>work.impediment.release-of-nothing-changes-nothing</c>,
    /// with nothing written. Refused, as linking is, for an item that does not name its whole
    /// identity.</summary>
    [ValidatableType]
    public sealed record Command(Guid ImpedimentId, [Required] HeldBackItemDto Item);

    /// <summary>The impediment as it stands once the item is unlinked.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}
