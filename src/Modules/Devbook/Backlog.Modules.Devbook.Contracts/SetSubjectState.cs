using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A devbook subject's workflow state set by the person (<see cref="IDevbookSubjectStateStore.SetState"/>),
/// held to <see cref="DevbookSubjectRules"/>.</summary>
public static class SetSubjectState
{
    /// <summary>The subject, the state it moves to, and who set it.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string? RepositoryAlias, DevbookSubject Subject, string State, string By);
}
