using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A remark's body replaced (<see cref="IDevbookAnnotationStore.Edit"/>).</summary>
public static class EditRemark
{
    /// <summary>The remark and its whole new body, replies folded in.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(Guid Id, string Body);
}
