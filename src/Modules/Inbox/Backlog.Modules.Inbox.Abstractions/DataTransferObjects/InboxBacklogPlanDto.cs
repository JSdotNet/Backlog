namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>
/// A plan already in the backlog, as "Add to an existing plan…" offers it.
/// </summary>
/// <param name="Tag">The plan's tag with its sigil, <c>+sync-polish</c>: the
/// value every entry added to the plan carries.</param>
/// <param name="Title">What the plan is called.</param>
public sealed record InboxBacklogPlanDto(string Tag, string Title);
