namespace Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

/// <summary>Hours set aside for an entry on one day: the date and how many hours.</summary>
/// <remarks>Term: .devbook/domain/work/domain.md#planned-hours</remarks>
/// <param name="On">The day.</param>
/// <param name="Hours">How many hours: more than zero, at most a whole day, in quarters
/// of an hour.</param>
public sealed record PlannedHoursDto(DateOnly On, decimal Hours);
