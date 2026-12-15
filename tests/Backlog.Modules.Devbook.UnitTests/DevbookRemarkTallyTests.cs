namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// What a page's remarks add up to for the mark the Devbook menu draws beside it: how
/// many are open and how many resolved. A remark counts only once it is live and typed
/// (<c>.devbook/domain/devbook/domain.md#remark</c>): a draft nobody has written into and
/// a deleted remark's tombstone are neither.
/// </summary>
public sealed class DevbookRemarkTallyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Open_and_resolved_remarks_are_counted_apart()
    {
        var tally = DevbookRemarkTally.Of([Remark("Why here?"), Remark("And this?"), Remark("Settled.", resolved: true)]);

        Assert.Equal(new DevbookRemarkTally(2, 1), tally);
    }

    [Fact]
    public void A_draft_and_a_tombstone_count_as_neither()
    {
        var tally = DevbookRemarkTally.Of(
        [
            Remark("  "),
            Remark("Gone.", deleted: true),
            Remark("Gone too.", resolved: true, deleted: true)
        ]);

        Assert.True(tally.IsNone);
    }

    [Fact]
    public void No_remarks_is_none()
    {
        Assert.Equal(DevbookRemarkTally.None, DevbookRemarkTally.Of([]));
    }

    [Fact]
    public void Two_tallies_add_up()
    {
        Assert.Equal(new DevbookRemarkTally(3, 1), new DevbookRemarkTally(1, 1) + new DevbookRemarkTally(2, 0));
    }

    private static DevbookAnnotation Remark(string body, bool resolved = false, bool deleted = false) =>
        new(Guid.NewGuid(), "backlog", ".arc42/05-building-block-view.md", 0, body, "Job", At, At, resolved, deleted ? At : null);
}
