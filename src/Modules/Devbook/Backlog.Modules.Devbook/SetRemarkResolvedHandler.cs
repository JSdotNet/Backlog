using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="SetRemarkResolved.Command"/> over the remark store.</summary>
public sealed class SetRemarkResolvedHandler(IDevbookAnnotationStore annotations) : ICommandHandler<SetRemarkResolved.Command>
{
    public Task Handle(SetRemarkResolved.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        annotations.SetResolved(command.Id, command.Resolved);
        return Task.CompletedTask;
    }
}
