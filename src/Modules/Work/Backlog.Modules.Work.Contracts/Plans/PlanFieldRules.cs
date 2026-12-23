using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>
/// The plan rules that judge what a command carries and need no plan (local ADR 0079): the
/// aggregate enforces them, and the commands ask them before the plan is loaded (local ADR 0085
/// §12). Published here because a command's rule adapter sees this assembly and never the aggregate.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md</remarks>
public static class PlanFieldRules
{
    /// <summary>A node never waits for itself.</summary>
    public static readonly Guard<(Guid Waiting, Guid DependsOn)> NothingWaitsForItself = Rule.Guard<(Guid Waiting, Guid DependsOn)>(
        "work.plan.nothing-waits-for-itself",
        edge => edge.Waiting != edge.DependsOn,
        "Something cannot wait for itself.");

    /// <summary>A window ends on or after the day it starts (local ADR 0079).</summary>
    public static readonly Guard<(DateOnly Start, DateOnly End)> AWindowDoesNotEndBeforeItStarts =
        Rule.Guard<(DateOnly Start, DateOnly End)>(
            "work.plan.a-window-does-not-end-before-it-starts",
            dates => dates.End >= dates.Start,
            dates => $"Planned work cannot end before it starts — {dates.End:d MMM yyyy} is before {dates.Start:d MMM yyyy}.");
}
