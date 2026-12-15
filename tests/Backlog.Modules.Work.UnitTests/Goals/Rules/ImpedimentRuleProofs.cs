using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Goals.DomainModels;
using Backlog.Modules.Work.Goals.DomainModels.Rules;
using JSdotNet.Domain.Testing;

using static Backlog.Modules.Work.UnitTests.Goals.MakeImpediment;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// One proving test per rule an impediment holds — <see cref="ImpedimentRules"/> and the rule
/// <see cref="HeldBackItem"/> declares (local ADR 0079 §4). Each <c>[ProofFact]</c> runs twice:
/// as written, and with its rule knocked out, where it has to fail on an assertion for the rule
/// to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/work/domain.impediment.invariants.md</c>.
/// </summary>
public sealed class ImpedimentRuleProofs
{
    private static HeldBackItem HeldTask(Guid id) => Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(id).Value).Value;

    [ProofFact("work.impediment.has-a-title")]
    public void A_blank_title_is_refused_and_the_impediment_keeps_its_own()
    {
        var impediment = Raised();

        var renamed = impediment.Rename("   ");

        Assert.Equal("work.impediment.has-a-title", Assert.IsType<Error>(renamed.Value).Code);
        Assert.Equal("Bank sample files missing", impediment.Title);
        Assert.Equal("work.impediment.has-a-title", Assert.IsType<Error>(Impediment.Raise(Guid.NewGuid(), "   ", Wed14).Value).Code);
    }

    [ProofFact("work.impediment.starts-new")]
    public void A_raised_impediment_opens_its_history_with_New_on_the_day_it_was_raised()
    {
        var impediment = Assert.IsType<Ok<Impediment>>(Impediment.Raise(Guid.NewGuid(), "Bank sample files missing", Wed14).Value).Value;

        var first = Assert.Single(impediment.History);
        Assert.Equal(new ImpedimentStateChange(ImpedimentState.New, Wed14, null), first);
    }

    [ProofFact("work.impediment.moves-forward")]
    public void A_new_impediment_cannot_skip_straight_to_Being_handled()
    {
        var impediment = Raised();

        var moved = impediment.MoveTo(ImpedimentState.BeingHandled, Thu15, "Finance");

        Assert.True(moved is Error { Code: "work.impediment.moves-forward" } or Failure { Error.Code: "work.impediment.moves-forward" });
        Assert.Equal(ImpedimentState.New, impediment.State);
        Assert.Single(impediment.History);
    }

    [ProofFact("work.impediment.any-open-may-be-resolved")]
    public void A_new_impediment_may_be_resolved_straight_away()
    {
        var impediment = Raised();

        var moved = impediment.MoveTo(ImpedimentState.Resolved, Thu15);

        Assert.True(moved is Ok);
        Assert.Equal(ImpedimentState.Resolved, impediment.State);
        Assert.Equal(Thu15, impediment.ResolvedOn);
    }

    [ProofFact("work.impediment.resolved-stays-resolved")]
    public void A_resolved_impediment_is_refused_any_further_move()
    {
        var impediment = Raised();
        impediment.MoveTo(ImpedimentState.Resolved, Thu15);

        var moved = impediment.MoveTo(ImpedimentState.Reported, Fri16, "Finance");

        Assert.True(moved is Error { Code: "work.impediment.resolved-stays-resolved" } or Failure { Error.Code: "work.impediment.resolved-stays-resolved" });
        Assert.Equal(ImpedimentState.Resolved, impediment.State);
    }

    [ProofFact("work.impediment.every-move-is-recorded")]
    public void A_move_dated_before_the_last_step_is_refused_and_a_later_one_is_recorded()
    {
        var impediment = Raised(on: Thu15);

        var backwards = impediment.MoveTo(ImpedimentState.Reported, Wed14, "Finance");

        Assert.True(backwards is Error { Code: "work.impediment.every-move-is-recorded" } or Failure { Error.Code: "work.impediment.every-move-is-recorded" });
        Assert.Single(impediment.History);

        impediment.MoveTo(ImpedimentState.Reported, Fri16, "Finance");

        Assert.Equal(new ImpedimentStateChange(ImpedimentState.Reported, Fri16, "Finance"), impediment.History[^1]);
    }

    [ProofFact("work.impediment.holds-back-an-item-once")]
    public void Holding_back_the_same_task_again_keeps_one_item()
    {
        var impediment = Raised();
        var task = Guid.NewGuid();

        impediment.HoldBack(HeldTask(task));
        impediment.HoldBack(HeldTask(task));

        Assert.Equal(task, Assert.Single(impediment.HoldsBack).TaskId);
    }

    [ProofFact("work.impediment.release-of-nothing-changes-nothing")]
    public void Releasing_an_item_it_does_not_hold_back_answers_that_nothing_changed()
    {
        var impediment = Raised();
        var held = HeldTask(Guid.NewGuid());
        impediment.HoldBack(held);

        var released = impediment.Release(HeldTask(Guid.NewGuid()));

        Assert.Equal("work.impediment.release-of-nothing-changes-nothing", Assert.IsType<Error>(released.Value).Code);
        Assert.Equal([held], impediment.HoldsBack);
    }

    [ProofFact("work.impediment.held-back-item-names-its-identity")]
    public void A_held_back_item_that_does_not_name_its_whole_identity_is_refused()
    {
        Assert.Equal("work.impediment.held-back-item-names-its-identity", Assert.IsType<Error>(HeldBackItem.ForTask(Guid.Empty).Value).Code);
        Assert.Equal("work.impediment.held-back-item-names-its-identity", Assert.IsType<Error>(HeldBackItem.ForPullRequest("acme/payments", 0).Value).Code);
        Assert.Equal("work.impediment.held-back-item-names-its-identity", Assert.IsType<Error>(HeldBackItem.ForPlan("+").Value).Code);
    }
}
