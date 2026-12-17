namespace Backlog.Modules.Work.Abstractions.Goals;

/// <summary>
/// The order goals are listed in: one rule for the desktop's store, the module, and the phone,
/// which reads the <c>goal</c> documents without the module behind it.
/// <para>
/// A rank and a creation moment share one scale, UTC ticks, so placing a goal between two
/// never-moved ones writes only the goal that moved.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.goals.md#requirement-goals-are-listed-in-the-persons-order</remarks>
public static class GoalOrder
{
    /// <summary>How far beyond the first or the last goal a goal moved to an end is placed:
    /// an hour of ticks, so many moves to the same end stay far apart.</summary>
    public const long Gap = TimeSpan.TicksPerHour;

    /// <summary>The order key of a goal with <paramref name="rank"/>, set at
    /// <paramref name="createdAt"/>: the rank, else the moment in UTC ticks, else the last key of all.</summary>
    public static long Key(long? rank, DateTimeOffset? createdAt) =>
        rank ?? createdAt?.UtcTicks ?? long.MaxValue;

    /// <summary><paramref name="items"/> in the person's order: by <see cref="Key"/>, then by id, so two
    /// devices that gave two goals one rank still list them alike.</summary>
    public static IOrderedEnumerable<T> Sort<T>(
        IEnumerable<T> items,
        Func<T, long?> rank,
        Func<T, DateTimeOffset?> createdAt,
        Func<T, Guid> id)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(rank);
        ArgumentNullException.ThrowIfNull(createdAt);
        ArgumentNullException.ThrowIfNull(id);

        return items.OrderBy(item => Key(rank(item), createdAt(item))).ThenBy(id);
    }
}
