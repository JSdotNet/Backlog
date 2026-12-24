using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>SetCheckAgain</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>SetCheckAgainHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetCheckAgain
{
    /// <summary>Sets the day to look at an impediment again, or clears it with null.</summary>
    public sealed record Command(Guid ImpedimentId, DateOnly? CheckAgain);

    /// <summary>The impediment as it stands once set.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}
