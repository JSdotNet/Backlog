using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>A change proposal approved at its fingerprint now, refused while an open question
/// stands on it (<see cref="DevbookProposalDecision.Approve"/>).</summary>
public static class ApproveSubject
{
    /// <summary>The subject, the fingerprint the decision is taken at, and who took it.</summary>
    [OutsideUnitOfWork(DevbookUseCases.AStoreOfItsOwn)]
    public sealed record Command(string? RepositoryAlias, DevbookSubject Subject, string Fingerprint, string By);
}
