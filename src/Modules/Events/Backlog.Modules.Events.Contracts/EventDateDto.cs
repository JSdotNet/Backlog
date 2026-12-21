namespace Backlog.Modules.Events.Contracts;

/// <summary>A date as a source wrote it: the day, and a time with its UTC offset only when
/// known (<c>.devbook/domain/events/domain.md#event-date</c>).</summary>
public sealed record EventDateDto(DateOnly Date, TimeOnly? Time = null, TimeSpan? UtcOffset = null);
