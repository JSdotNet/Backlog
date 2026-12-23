using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Deletes every cached version no row uses any more (<see cref="IDevToolService.RemoveStaleCacheAsync"/>).</summary>
public static class RemoveStaleDevToolCache
{
    /// <summary>The request the tools pane sends; it carries nothing.</summary>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command;
}
