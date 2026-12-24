using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="SetSubjectState.Command"/> over the subject-state store.</summary>
public sealed class SetSubjectStateHandler(IDevbookSubjectStateStore subjects) : ICommandHandler<SetSubjectState.Command, DevbookSubjectOutcome>
{
    public Task<DevbookSubjectOutcome> Handle(SetSubjectState.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(subjects.SetState(command.RepositoryAlias, command.Subject, command.State, command.By));
    }
}
