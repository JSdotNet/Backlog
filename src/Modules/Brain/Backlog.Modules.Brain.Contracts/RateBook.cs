using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>RateBook</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>RateBookHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainBookWrite"/> the Brain's writes share.</summary>
public static class RateBook
{
    /// <summary>Writes <paramref name="Rating"/> stars into the book note at <paramref name="Path"/> (.devbook/domain/brain/features.md#books).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string Path, int Rating);
}
