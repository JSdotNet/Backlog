using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Events.Domain;

/// <summary>
/// The series changed: it was started or renamed. One per series per save; it carries nothing. A series
/// rebuilt from storage or taken from another device raises none.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed record EventSeriesChanged : IDomainEvent;
