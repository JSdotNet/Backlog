namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>
/// How long the person worked on each local date — the actual hours a begun day or
/// week head shows (ADR 0096 §11).
/// <para>
/// A port on Work's own surface, answered by an infrastructure adapter over the Sessions
/// context's agent activity — the join a screen may not make for itself.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#actual-hours</remarks>
public interface IRoadmapActualHours
{
    /// <summary>
    /// The time the person's working stretches cover on each local date from
    /// <paramref name="from"/> through <paramref name="through"/>, both included; a date
    /// missing from the map is a date nobody worked, a date after today is never answered, and today counts up to now.
    /// <see langword="null"/> when this host cannot state the actual hours at all (no Sessions
    /// activity composed, or the area switched off). A read that fails throws.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.plan.md#requirement-a-begun-head-shows-no-hours-when-actual-hours-cannot-be-read</remarks>
    Task<IReadOnlyDictionary<DateOnly, TimeSpan>?> ReadAsync(
        DateOnly from,
        DateOnly through,
        CancellationToken cancellationToken = default);
}
