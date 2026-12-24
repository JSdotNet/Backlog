using System.Data;
using System.Globalization;

namespace Backlog.Modules.Work.Tasks.Storage;

/// <summary>
/// How a value of the <c>tasks</c> table is read back: one reading for the repository, which
/// rehydrates the aggregate, and the read port, which projects into a query's response — so the
/// two cannot disagree about a date, a stamp or a missing value.
/// </summary>
internal static class TaskColumnValues
{
    public static string? Text(IDataRecord row, int ordinal) =>
        row.IsDBNull(ordinal) ? null : row.GetString(ordinal);

    /// <summary>Reads a nullable integer column. Null in the database is null here,
    /// which for the effort column is "not estimated" — a different value from a
    /// stored zero, so the read has to keep the two apart rather than fold a
    /// missing value into a default.</summary>
    public static int? Int(IDataRecord row, int ordinal) =>
        row.IsDBNull(ordinal) ? null : row.GetInt32(ordinal);

    /// <summary>Reads a stored calendar date. Invariant, because the database may
    /// have been written on another machine and a date is not the place to find
    /// out what culture that machine was set to.</summary>
    public static DateOnly? ParseDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Reads a stored wall-clock date and time. <c>RoundtripKind</c> keeps
    /// the value <see cref="DateTimeKind.Unspecified"/> rather than assuming the
    /// local zone, which is what makes a reminder mean the same clock reading on
    /// the next device to open the database.</summary>
    public static DateTime? ParseWallClock(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment)
                ? moment
                : null;

    /// <summary>Reads a stored instant — the sync stamps, written with the same
    /// round-trippable format as <c>created_at</c>. <c>RoundtripKind</c> keeps the
    /// offset that was written instead of reinterpreting it in the reader's zone,
    /// which is what lets two machines compare the same value and agree.
    /// <para>
    /// Null for an absent or unreadable value rather than throwing. Absent is
    /// ordinary here: <c>deleted_at</c> is null for every live task, and
    /// <c>updated_at</c> is null on any row written before the column existed.
    /// </para></summary>
    public static DateTimeOffset? ParseInstant(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var instant)
                ? instant
                : null;

    /// <summary>Reads <c>created_at</c>, which every row has.</summary>
    public static DateTimeOffset ParseCreatedAt(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
