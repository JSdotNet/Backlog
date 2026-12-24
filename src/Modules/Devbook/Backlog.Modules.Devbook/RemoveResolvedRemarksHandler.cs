using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="RemoveResolvedRemarks.Command"/> over the remark store.</summary>
public sealed class RemoveResolvedRemarksHandler(IDevbookAnnotationStore annotations) : ICommandHandler<RemoveResolvedRemarks.Command, IReadOnlyList<Guid>>
{
    public Task<IReadOnlyList<Guid>> Handle(RemoveResolvedRemarks.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(DevbookResolvedRemarks.Remove(annotations, command.Remarks));
    }
}
