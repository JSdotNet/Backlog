using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="EditRemark.Command"/> over the remark store.</summary>
public sealed class EditRemarkHandler(IDevbookAnnotationStore annotations) : ICommandHandler<EditRemark.Command>
{
    public Task Handle(EditRemark.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        annotations.Edit(command.Id, command.Body);
        return Task.CompletedTask;
    }
}
