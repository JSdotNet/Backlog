namespace Backlog.Modules.Work.Abstractions.Goals;

/// <summary>
/// The feature keys Work owns for its goals and impediments. Goals and impediments are always on
/// (<c>.devbook/domain/work/features.goals.md</c>); what is switched is what is not
/// finished yet.
/// </summary>
public static class GoalsFeatures
{
    /// <summary>The Weekly review takeover beside the Inbox in the Home shell's header
    /// (<c>.devbook/domain/work/features.goals.md#the-weekly-review</c>).</summary>
    public const string WeeklyReview = "weekly-review";
}
