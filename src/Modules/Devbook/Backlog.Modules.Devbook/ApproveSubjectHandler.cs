using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="ApproveSubject.Command"/> over the subject-state store, refused while an open question stands.</summary>
public sealed class ApproveSubjectHandler(IDevbookSubjectStateStore subjects, IDevbookAnnotationStore annotations) : ICommandHandler<ApproveSubject.Command, DevbookSubjectOutcome>
{
    public Task<DevbookSubjectOutcome> Handle(ApproveSubject.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(DevbookProposalDecision.Approve(
            subjects, annotations, command.RepositoryAlias, command.Subject, command.Fingerprint, command.By));
    }
}
