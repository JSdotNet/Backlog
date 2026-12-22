using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>AddBook</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>AddBookHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainBookWrite"/> the Brain's writes share.</summary>
public static class AddBook
{
    /// <summary>Writes a new book note under the books area (Add book).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(BrainBookDraft Draft);
}
