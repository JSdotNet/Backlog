using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>KeepUpWithWork</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>KeepUpWithWorkHandler</c> (local ADR 0085 §6, §7).</summary>
public static class KeepUpWithWork
{
    /// <summary>
    /// Lays every item the import sized by its effort out again from its unfinished work, part by
    /// part from <paramref name="Today"/>, and stores each window that moved; a due-date,
    /// hand-placed, pinned or finished item is never written. Asked when the roadmap opens and when
    /// a task changes, never on a pace change or a pulled plan, which only redraw (local ADR 0088
    /// §4, §5). Idempotent within a day: when nothing moved nothing is saved.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.plan.md#requirement-a-plan-sized-by-its-effort-keeps-up-with-its-work</remarks>
    /// <param name="Today">The day open work is placed from — the caller's, so what is stored and
    /// what the caller draws are counted from the same day.</param>
    public sealed record Command(DateOnly Today);

    /// <summary>Each window the run moved, carrying the window it replaced, as
    /// <c>RoadmapItemScheduled</c>; empty when nothing moved.</summary>
    public sealed record Response(IReadOnlyList<RoadmapItemScheduledDto> Moved);
}
