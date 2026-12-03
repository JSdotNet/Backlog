using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.Plans.UnitTests;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The stand-up's pace is the plan's global pace, read in process from Work's own
/// <c>IPlanningVelocity</c> (local ADR 0075 §3).
/// </summary>
public sealed class StandUpPaceTests
{
    [Fact]
    public async Task The_pace_is_the_global_pace_of_the_roadmap()
    {
        var velocity = new FixedVelocity(18m);
        velocity.ByRepository["backlog"] = 30m;
        var pace = new StandUpPace(() => velocity);

        Assert.Equal(18m, await pace.PointsPerWeekAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Without_the_roadmap_there_is_no_pace()
    {
        var pace = new StandUpPace(() => null);

        Assert.Null(await pace.PointsPerWeekAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_cancelled_read_resolves_no_roadmap()
    {
        var resolved = false;
        var pace = new StandUpPace(() =>
        {
            resolved = true;
            return null;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pace.PointsPerWeekAsync(new CancellationToken(canceled: true)));
        Assert.False(resolved);
    }
}
