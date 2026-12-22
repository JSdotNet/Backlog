using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>Every resolved remark among those given removed at once, each a tombstone
/// (<see cref="DevbookResolvedRemarks.Remove"/>). Answers the removed remarks' ids.</summary>
public static class RemoveResolvedRemarks
{
    /// <summary>The remarks to sift: an open one, a draft and a deleted one stay.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(IReadOnlyList<DevbookAnnotation> Remarks);
}
