using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The published <see cref="IDisconnectedLinkedTasks"/> port, wired to this
/// slice's query and command. Nothing but mapping, as <c>TaskItems</c> is.
/// </summary>
internal sealed class DisconnectedLinkedTasks(
    IQueryHandler<ListDisconnectedSources.Query, IReadOnlyList<DisconnectedSource>> list,
    ICommandHandler<DeleteDisconnectedLinkedTasks.Command, Result<int>> delete) : IDisconnectedLinkedTasks
{
    public Task<IReadOnlyList<DisconnectedSource>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListDisconnectedSources.Query(), cancellationToken);

    public Task<Result<int>> DeleteAsync(string connectorId, string target, CancellationToken cancellationToken = default) =>
        delete.Handle(new DeleteDisconnectedLinkedTasks.Command(connectorId, target), cancellationToken);
}
