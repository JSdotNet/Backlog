using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.Rules;
using Backlog.SharedKernel;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// One proving test per rule <see cref="IterationRules"/> declares (local ADR 0079 §4). An
/// iteration is read, never stored, so the rules sit on <see cref="Iterations"/>, the function
/// that builds every window. The id is the <c>rule:</c> under
/// <c>.devbook/domain/work/domain.invariants.md#iteration</c>.
/// </summary>
public sealed class IterationRuleProofs
{
    private static readonly WorkingHours Week = WorkingHours.Default;

    private static DateOnly Oct(int day) => new(2026, 10, day);

    [ProofFact("work.iteration.one-of-four-lengths")]
    public void A_length_that_is_none_of_the_four_is_refused()
    {
        var unknown = (IterationLength)9;

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => Iterations.Current(Oct(14), unknown, null, Week));

        Assert.Contains("work.iteration.one-of-four-lengths", refused.Message, StringComparison.Ordinal);
    }

    [ProofFact("work.iteration.week-runs-monday-to-friday")]
    public void A_Saturday_reads_the_Monday_to_Friday_after_it_as_next()
    {
        var next = Iterations.Current(Oct(17), IterationLength.Week, null, Week);

        Assert.Equal((Oct(19), Oct(23)), (next.First, next.Last));
        Assert.Equal((DayOfWeek.Monday, DayOfWeek.Friday), (next.First.DayOfWeek, next.Last.DayOfWeek));
    }

    [ProofFact("work.iteration.two-weeks-keep-to-their-start")]
    public void Two_weeks_count_whole_fortnights_from_a_midweek_start()
    {
        // Wednesday 30 September: Friday 16 October is fourteen days in, so the window opens on the 14th.
        var start = new DateOnly(2026, 9, 30);

        var next = Iterations.Current(Oct(16), IterationLength.TwoWeeks, start, Week);

        Assert.Equal((Oct(14), Oct(27)), (next.First, next.Last));
    }

    [ProofFact("work.iteration.month-is-a-calendar-month")]
    public void A_day_mid_month_reads_its_calendar_month()
    {
        var next = Iterations.Current(Oct(14), IterationLength.Month, null, Week);

        Assert.Equal((Oct(1), Oct(31)), (next.First, next.Last));
    }

    [ProofFact("work.iteration.last-comes-just-before-next")]
    public void Last_is_the_week_directly_before_next()
    {
        var next = Iterations.Current(Oct(17), IterationLength.Week, null, Week);

        var last = Iterations.Previous(next, Week);

        Assert.Equal((Oct(12), Oct(16)), (last.First, last.Last));
        Assert.Equal(next.First, Iterations.Following(last, Week).First);
    }
}

/// <summary>
/// Every <c>work.iteration.*</c> rule of the Work Abstractions is proved; the
/// <see cref="Backlog.Modules.Work.Tasks.UnitTests.Rules.WorkAbstractionsRulesAreProved"/> gate
/// answers for the rest of that assembly.
/// </summary>
public sealed class IterationRulesAreProved() : RuleCoverageGate(typeof(IterationRules).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("work.iteration.", StringComparison.Ordinal);
}
