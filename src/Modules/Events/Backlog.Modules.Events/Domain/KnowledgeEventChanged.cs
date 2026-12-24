using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Events.Domain;

/// <summary>
/// The event changed: it was spotted, edited, moved, skipped, removed, linked or looked up — whatever a reader
/// shows of it may be stale. One per event per save, however many of its behaviours the command ran; it
/// carries nothing, so a listener reads the events as they stand. An event rebuilt from storage or taken from
/// another device raises none.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed record KnowledgeEventChanged : IDomainEvent;
