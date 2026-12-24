using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>CreateConventions</c> use case's request and answer, published so the setup popover sends it
/// to the handler it injects; its handler is the module's <c>CreateConventionsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateConventions
{
    /// <summary>Writes the Brain's convention and its note templates into the Brain folder, where it has none
    /// (local ADR 0092 §1, §2).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command;

    /// <summary>What the write did: <paramref name="Error"/> is why nothing was written, or null.</summary>
    public sealed record Response(string? Error);
}
