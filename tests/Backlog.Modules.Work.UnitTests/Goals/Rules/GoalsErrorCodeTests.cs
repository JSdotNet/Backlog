using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Goals.DomainModels;
using Backlog.Modules.Work.Goals.DomainModels.Rules;
using Backlog.Modules.Work.Goals.Services;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// Each <see cref="GoalsErrors"/> factory that stands for a named rule answers with that rule's
/// id as its code. The codes are written out in the Abstractions assembly, which cannot see the
/// rules, so a rule renamed without its factory would split the wire code from the rule.
/// </summary>
public sealed class GoalsErrorCodeTests
{
    [Fact]
    public void Each_rule_refusal_answers_with_its_rules_id()
    {
        Assert.Equal(GoalRules.HasATitle.Id, GoalsErrors.GoalWithoutTitle().Code);
        Assert.Equal(GoalRules.OutcomeIsOneLine.Id, GoalsErrors.OutcomeNotOneLine().Code);
        Assert.Equal(GoalAttachment.PullRequestNamesItsRepository.Id, GoalsErrors.PullRequestWithoutRepository().Code);
        Assert.Equal(GoalAssignment.ItemBelongsToOneGoal.Id, GoalsErrors.ItemInOtherGoal("Customers get paid faster").Code);

        Assert.Equal(ImpedimentRules.HasATitle.Id, GoalsErrors.ImpedimentWithoutTitle().Code);
        Assert.Equal(HeldBackItem.NamesItsWholeIdentity.Id, GoalsErrors.HeldBackItemWithoutIdentity().Code);
        Assert.Equal(
            ImpedimentRules.MovesForward.Id,
            GoalsErrors.ImpedimentMoveNotAllowed(ImpedimentState.Reported, ImpedimentState.New).Code);
        Assert.Equal(ImpedimentRules.ResolvedStaysResolved.Id, GoalsErrors.ImpedimentResolved().Code);
        Assert.Equal(
            ImpedimentRules.EveryMoveIsRecorded.Id,
            GoalsErrors.ImpedimentMoveBeforeLastStep(new DateOnly(2026, 12, 1)).Code);
    }
}
