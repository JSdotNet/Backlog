using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>PutPlanOnMyDay</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>PutPlanOnMyDayHandler</c> (local ADR 0085 §6, §7).</summary>
public static class PutPlanOnMyDay
{
    /// <summary>
    /// Puts the plan a tag names on the My Day of a day, or takes it off with null (local ADR 0097
    /// §15): every item carrying the tag takes the date. A tag no item carries gets its item, titled
    /// by the tag and placed on that day; taking such a tag off creates nothing. The day is the
    /// caller's, so the command stays a plain record of what was said.
    /// </summary>
    /// <param name="Tag">The plan tag, <c>+</c> optional.</param>
    /// <param name="On">The day picked for, or null to take the plan off My Day.</param>
    public sealed record Command(string Tag, DateOnly? On) : IPutPlanOnMyDaySpec;

    /// <summary>The items now carrying the date; empty when a tag no item carries was taken off.</summary>
    public sealed record Response(IReadOnlyList<RoadmapItemDto> Items);
}
