using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventWhatToLearnHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventWhatToLearn.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventWhatToLearn.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.SetWhatToLearn(command.WhatToLearn), cancellationToken);
    }
}
