namespace Backlog.Infrastructure.Web.SchemaOrg;

/// <summary>A schema.org date as a page wrote it: the day always, the time and
/// its offset only when the page gave them — a date-only start is a whole day,
/// not midnight UTC.</summary>
/// <param name="Date">The calendar day.</param>
/// <param name="Time">The local time of day, or null for a date-only value.</param>
/// <param name="Offset">The offset the time was written in, or null when the page named none.</param>
public sealed record SchemaDate(DateOnly Date, TimeOnly? Time = null, TimeSpan? Offset = null);
