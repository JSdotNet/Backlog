using System.Text.RegularExpressions;

using Backlog.Modules.Work.Plans.DomainModels;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Plans.UnitTests.Rules;

/// <summary>
/// One proving test per rule a value object of the plan declares (local ADR 0079 §4):
/// <see cref="PlannedWindow"/>, <see cref="RepositoryScope"/>, <see cref="PlanningLane"/> and
/// <see cref="PlanningTag"/>. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/work/domain.plan.invariants.md</c>.
/// </summary>
public sealed partial class PlanValueRuleProofs
{
    private static DateOnly Day(int day) => new(2026, 3, day);

    [ProofFact("work.plan.a-window-does-not-end-before-it-starts")]
    public void A_window_that_ends_before_it_starts_is_refused()
    {
        var created = PlannedWindow.Create(Day(5), Day(3));

        Assert.True(created.Value is Error { Code: "work.plan.a-window-does-not-end-before-it-starts" } or Failure { Error.Code: "work.plan.a-window-does-not-end-before-it-starts" });
    }

    [ProofFact("work.plan.a-window-counts-both-its-days")]
    public void A_single_day_window_is_one_day_long()
    {
        Assert.Equal(1, PlannedWindow.Of(Day(5), Day(5)).Days);
    }

    [ProofFact("work.plan.scope-aliases-are-normalized-and-distinct")]
    public void A_scope_holds_each_alias_once_trimmed_and_lower_cased_in_one_order()
    {
        var scope = RepositoryScope.Of([" Backlog ", "backlog", "API"]);

        Assert.Equal(new[] { "api", "backlog" }, scope.Aliases);
        Assert.Equal(RepositoryScope.Of(["backlog", "api"]), scope);
    }

    [ProofFact("work.plan.an-empty-scope-is-unfiled")]
    public void A_scope_of_only_blank_aliases_is_unfiled()
    {
        Assert.True(RepositoryScope.Of(["", "   "]).IsUnfiled);
    }

    [ProofFact("work.plan.a-blank-lane-is-the-default-lane")]
    public void A_blank_lane_is_the_default_lane()
    {
        Assert.True(PlanningLane.Of("   ").IsDefault);
    }

    [ProofFact("work.plan.a-tag-is-lowercase-kebab-case")]
    public void A_tag_derived_from_a_title_is_lowercase_kebab_case()
    {
        Assert.Matches(TagShape(), PlanningTag.From("Ship the Thing!").Value);
    }

    [ProofFact("work.plan.a-title-that-slugifies-to-nothing-gets-the-tag-item")]
    public void A_title_of_only_punctuation_gets_the_tag_item()
    {
        Assert.Equal(PlanningTag.Fallback, PlanningTag.From("!!!").Value);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex TagShape();
}
