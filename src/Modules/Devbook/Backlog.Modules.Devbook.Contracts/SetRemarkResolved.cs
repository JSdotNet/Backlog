using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A remark marked resolved or reopened (<see cref="IDevbookAnnotationStore.SetResolved"/>).</summary>
public static class SetRemarkResolved
{
    /// <summary>The remark and the state it is set to.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(Guid Id, bool Resolved);
}
