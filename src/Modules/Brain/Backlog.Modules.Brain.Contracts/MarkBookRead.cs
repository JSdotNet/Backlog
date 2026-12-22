using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>MarkBookRead</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>MarkBookReadHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainBookWrite"/> the Brain's writes share.</summary>
public static class MarkBookRead
{
    /// <summary>Marks the book at <paramref name="Path"/> read, today.</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string Path);
}
