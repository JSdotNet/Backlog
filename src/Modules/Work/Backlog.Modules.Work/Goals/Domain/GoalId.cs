using System.Globalization;

namespace Backlog.Modules.Work.Goals.Domain;

/// <summary>
/// A <see cref="Goal"/>'s identity, carried unchanged into every version of it. The domain never
/// makes one: the use case that sets a goal passes a new id (inherited ADR 0006a, rule 6).
/// </summary>
/// <param name="Value">The id as it is stored and travels, and as callers name the goal.</param>
/// <remarks>Term: .devbook/domain/work/domain.goal.md#goal</remarks>
public readonly record struct GoalId(Guid Value) : IComparable<GoalId>
{
    /// <summary>Orders ids as their <see cref="Guid"/> values order, so goals sort alike everywhere.</summary>
    public int CompareTo(GoalId other) => Value.CompareTo(other.Value);

    /// <summary>The id as stored: the <see cref="Guid"/> in its <c>D</c> form.</summary>
    public override string ToString() => Value.ToString("D", CultureInfo.InvariantCulture);
}
