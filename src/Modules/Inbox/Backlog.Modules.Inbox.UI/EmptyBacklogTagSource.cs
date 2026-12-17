using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// The backlog tag source a host that has wired none stands in with: it offers nothing. A null object, so the
/// picker never branches on whether the backlog is reachable — the shape Work.UI's <c>EmptyRoadmapTagSource</c> takes.
/// </summary>
internal sealed class EmptyBacklogTagSource : IBacklogTagSource
{
    public static EmptyBacklogTagSource Instance { get; } = new();

    public Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}
