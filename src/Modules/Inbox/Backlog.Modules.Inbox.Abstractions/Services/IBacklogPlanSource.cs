using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// The plans already in the backlog, offered by the plan card's "Add to an
/// existing plan…" (<c>.devbook/domain/inbox/features.md#ai-triage-cards</c>).
/// <para>
/// A port on the Inbox's own surface for the reason <see cref="IBacklogTagSource"/>
/// is one: the Inbox is upstream of Tasks on the context map and may not see it,
/// so an adapter under <c>src/Infrastructure</c> that may see both answers this
/// from the plan.
/// </para>
/// <para>
/// A plan is offered by its <c>+tag</c>, the value a backlog entry carries to
/// belong to it, never by an inbox tag: inbox tags are bare words, and routing
/// writes no word that opens with a sigil.
/// </para>
/// </summary>
public interface IBacklogPlanSource
{
    /// <summary>The open plans, each once, by its <c>+tag</c> and title, sorted
    /// by title. A plan whose work is over is left out. Empty when there is no
    /// plan to add to.</summary>
    Task<IReadOnlyList<InboxBacklogPlanDto>> ListPlansAsync(CancellationToken cancellationToken = default);
}
