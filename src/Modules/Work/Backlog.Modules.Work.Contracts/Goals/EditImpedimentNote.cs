using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>EditImpedimentNote</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>EditImpedimentNoteHandler</c> (local ADR 0085 §6, §7).</summary>
public static class EditImpedimentNote
{
    /// <summary>Replaces an impediment's note, or clears it with null or blank text.</summary>
    public sealed record Command(Guid ImpedimentId, string? Note);

    /// <summary>The impediment as it stands once its note is written.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}
