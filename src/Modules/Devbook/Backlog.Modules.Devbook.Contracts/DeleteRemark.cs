using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A remark taken away outright (<see cref="IDevbookAnnotationStore.Delete"/>); the store
/// decides whether that leaves a tombstone for the other devices.</summary>
public static class DeleteRemark
{
    /// <summary>The remark.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(Guid Id);
}
