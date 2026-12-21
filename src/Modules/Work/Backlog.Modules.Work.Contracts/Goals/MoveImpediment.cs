using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>MoveImpediment</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>MoveImpedimentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class MoveImpediment
{
    /// <summary>
    /// Moves an impediment to <paramref name="State"/> today, recording who it is with at that
    /// step. Forward only — New to Reported, Reported to Escalated or Being handled, Escalated to
    /// Being handled — and any open state to Resolved; every other move is refused
    /// (<c>work.impediment.moves-forward</c>, or <c>work.impediment.resolved-stays-resolved</c> for
    /// a resolved one).
    /// </summary>
    /// <param name="With">Who it is with at that step, in words, or null.</param>
    public sealed record Command(Guid ImpedimentId, ImpedimentState State, string? With = null) : IMoveImpedimentSpec;

    /// <summary>The impediment as it stands once moved.</summary>
    public sealed record Response(ImpedimentDto Impediment);
}
