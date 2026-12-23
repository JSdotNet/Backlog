using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="AcceptSubject.Command"/> over the subject-state store, refused while an open question stands.</summary>
public sealed class AcceptSubjectHandler(IDevbookSubjectStateStore subjects, IDevbookAnnotationStore annotations) : ICommandHandler<AcceptSubject.Command, DevbookSubjectOutcome>
{
    public Task<DevbookSubjectOutcome> Handle(AcceptSubject.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(DevbookProposalDecision.Accept(
            subjects, annotations, command.RepositoryAlias, command.Subject, command.Fingerprint, command.By));
    }
}
