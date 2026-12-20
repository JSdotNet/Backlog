using Backlog.Modules.Work.Plans.Features.MoveRepositoryAliases;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The plan as a store keyed by repository alias, for the follower that re-keys such
/// stores when the registry relabels a repository (local ADR 0102 §4). It is
/// <see cref="AliasKeyedStoreKind.Replicated"/>: an <see cref="AliasMoveOrigin.Edit"/> move stamps the
/// plan now, a <see cref="AliasMoveOrigin.Backstop"/> move keeps the copy's stamp. A move that changed
/// the plan raises its change notice, as every write through <see cref="RoadmapPlanning"/> does.
/// </summary>
/// <remarks>A singleton: the plan's repository and change notice live as long as the host.
/// The move is the scoped <see cref="MoveRepositoryAliasesCommandHandler"/>, asked for by its
/// interface in a scope per move (local ADR 0085 §6).</remarks>
internal sealed class RoadmapAliasKeyedStore(
    IRoadmapPlanRepository plans,
    IServiceScopeFactory scopes,
    RoadmapPlanChanges changes) : IRepositoryAliasKeyedStore
{
    public AliasKeyedStoreKind Kind => AliasKeyedStoreKind.Replicated;

    /// <summary>
    /// The aliases the stored plan colours or files under.
    /// <para>
    /// Blocks the calling thread on the plan's load, because the port asks synchronously
    /// and the plan is only read asynchronously. The load runs on the thread pool, so a
    /// caller on a UI thread cannot deadlock on its own context, but it does wait for the
    /// database while it blocks.
    /// </para>
    /// </summary>
    public IReadOnlyCollection<string> HeldAliases() =>
        Task.Run(() => plans.LoadAsync()).GetAwaiter().GetResult().RepositoryAliases();

    /// <summary>An <see cref="AliasMoveOrigin.Edit"/> move: the port's two-argument form
    /// is the relabelling device's.</summary>
    public Task<bool> MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        CancellationToken cancellationToken) =>
        MoveAliasesAsync(oldToNew, AliasMoveOrigin.Edit, cancellationToken);

    public async Task<bool> MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        AliasMoveOrigin origin,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);

        var command = new MoveRepositoryAliasesCommand(oldToNew, KeepStamp: origin is AliasMoveOrigin.Backstop);
        bool moved;
        await using (var scope = scopes.CreateAsyncScope())
        {
            moved = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<MoveRepositoryAliasesCommand, bool>>()
                .Handle(command, cancellationToken)
                .ConfigureAwait(false);
        }

        if (moved) changes.Raise();
        return moved;
    }
}
