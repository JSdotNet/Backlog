using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Inbox.Domain;

/// <summary>
/// The item changed: it was captured, decided, edited, deferred, restored, or its files moved on —
/// whatever a reader shows of it may be stale. One per item per save, however many of its behaviours
/// the command ran; it carries nothing, so a listener reads the Inbox as it stands.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed record InboxItemChanged : IDomainEvent;
