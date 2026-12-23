using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="DeleteRemark.Command"/> over the remark store.</summary>
public sealed class DeleteRemarkHandler(IDevbookAnnotationStore annotations) : ICommandHandler<DeleteRemark.Command>
{
    public Task Handle(DeleteRemark.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        annotations.Delete(command.Id);
        return Task.CompletedTask;
    }
}
