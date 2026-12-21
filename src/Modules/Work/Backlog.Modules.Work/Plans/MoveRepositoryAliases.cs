using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// Moves the plan's data under each relabelled repository's old alias to its new one (local ADR
/// 0102 §4), the whole mapping at once: the repository alias follower's move, sent by
/// <see cref="RoadmapAliasKeyedStore"/> in a scope per move.
/// </summary>
public static class MoveRepositoryAliases
{
    /// <param name="OldToNew">The mapping, applied at once.</param>
    /// <param name="KeepStamp">Save at the stamp the stored plan already carries rather than
    /// as a new version: a backstop move, which every device makes to its own copy.</param>
    public sealed record Command(IReadOnlyDictionary<string, string> OldToNew, bool KeepStamp = false);

    /// <summary>Whether anything moved.</summary>
    public sealed record Response(bool Moved);

    /// <summary>Loads, moves and saves the plan. A plan that holds none of the aliases moved is not
    /// saved, so its stamp stays, nothing travels and nothing is announced.</summary>
    public sealed class Handler(PlanWrites writes) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Held from load to save, so a pulled plan (which enters too) cannot land between
            // them, and a kept stamp is the stamp of the plan this move was made on.
            using var held = await writes.EnterAsync(cancellationToken).ConfigureAwait(false);
            var plan = await writes.LoadAsync(cancellationToken).ConfigureAwait(false);

            if (!plan.MoveRepositoryAliases(command.OldToNew)) return new Response(Moved: false);

            if (command.KeepStamp) await writes.SaveKeepingStampAsync(plan, cancellationToken).ConfigureAwait(false);
            else await writes.SaveAsync(plan, cancellationToken).ConfigureAwait(false);

            return new Response(Moved: true);
        }
    }
}
