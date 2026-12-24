namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>ReadStandUp</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>ReadStandUpHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReadStandUp
{
    /// <summary>
    /// The stand-up (<c>.devbook/domain/work/domain.impediment.md#stand-up-reading</c>,
    /// <c>.devbook/domain/work/features.goals.md#the-stand-up</c>): the goals, what was finished in
    /// the last window, what is planned for the next, and the open impediments, read afresh from
    /// the work they name. It stores nothing. Read for <paramref name="Today"/> by
    /// <paramref name="Length"/>, two-week windows counted from
    /// <see cref="Services.IIterationSettings.TwoWeekStart"/>.
    /// </summary>
    /// <param name="Today">The day to read for, or null for the host's today in local time.</param>
    /// <param name="Length">The length to read by, or null for the person's own
    /// <see cref="Services.IIterationSettings.Length"/>.</param>
    public sealed record Query(DateOnly? Today = null, IterationLength? Length = null);
}
