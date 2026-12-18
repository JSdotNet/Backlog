namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// The plan filter's queue icon port (local ADR 0038 §2): queue a session that runs a
/// whole plan, named by its tag, read which plans have one waiting, cancel one, and learn
/// which repositories the plan is filed under. Requests come back as
/// <see cref="EntrySessionRequest"/>; a host that composed no queue answers that the
/// action is not offered.
/// </summary>
/// <remarks>A port on the task side, as <see cref="IRoadmapTagSource"/> is: a screen asks its
/// own port, and an adapter that sees both sides answers it.</remarks>
public interface IPlanTagSessionRequests
{
    /// <summary>Raised after the roadmap's plan changed, so the repositories a plan is
    /// filed under may have too. It may arrive on any thread.</summary>
    event Action? PlanChanged;

    /// <summary>Whether the action is offered at all: a queue is composed and the
    /// <c>session-requests</c> switch is on, read live.</summary>
    bool IsOffered { get; }

    /// <summary>The repository aliases each tagged roadmap item is filed under, in the
    /// order the item names them, keyed by its tag without the plan sigil and compared
    /// without regard to case. Where two items carry one tag, the first in the plan's
    /// order answers. A plan no roadmap item carries is not in the answer.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RepositoriesAsync(CancellationToken cancellationToken = default);

    /// <summary>The open request of each plan that has one, keyed by tag without its
    /// sigil and compared without regard to case. Never throws for an unreadable
    /// queue.</summary>
    Task<IReadOnlyDictionary<string, EntrySessionRequest>> OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>Queues a request for the plan tagged <paramref name="planTag"/> (no
    /// sigil) in <paramref name="repository"/>, whose clone folder is
    /// <paramref name="cloneFolder"/>; or answers the one already open for that plan.</summary>
    Task<EntrySessionRequest> RequestAsync(
        string planTag,
        string repository,
        string cloneFolder,
        CancellationToken cancellationToken = default);

    /// <summary>Cancels the request with <paramref name="requestId"/>; answers whether
    /// it was cancelled — false once a dispatcher has started its session.</summary>
    Task<bool> CancelAsync(Guid requestId, CancellationToken cancellationToken = default);
}
