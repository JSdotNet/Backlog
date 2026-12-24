using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The published <see cref="IDisconnectedLinkedTasks"/> port, wired to this
/// slice's query and command. Nothing but mapping.
/// </summary>
internal sealed class DisconnectedLinkedTasks(
    IQueryHandler<ListDisconnectedSources.Query, IReadOnlyList<DisconnectedSource>> list,
    ICommandHandler<DeleteDisconnectedLinkedTasks.Command, Result<DeleteDisconnectedLinkedTasks.Response>> delete) : IDisconnectedLinkedTasks
{
    public Task<IReadOnlyList<DisconnectedSource>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListDisconnectedSources.Query(), cancellationToken);

    public async Task<Result<int>> DeleteAsync(string connectorId, string target, CancellationToken cancellationToken = default) =>
        await delete.Handle(new DeleteDisconnectedLinkedTasks.Command(connectorId, target), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<DeleteDisconnectedLinkedTasks.Response>(var deleted) => deleted.Deleted,
            Failure failure => failure.Error,
            _ => throw new InvalidOperationException("A result is either a value or a failure."),
        };
}
