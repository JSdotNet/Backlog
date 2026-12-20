namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// Devbook's rule for a remark another device changed, read on its own (local ADR 0085 §10).
/// The annotation exchange that hands copies to it is covered in the Sync adapters' suite.
/// </summary>
public sealed class DevbookAnnotationReplicationTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Id = Guid.NewGuid();

    private static DevbookAnnotation Remark(DateTimeOffset updatedAt, DateTimeOffset? deletedAt = null) =>
        new(Id, "backlog", ".devbook/arc42/05.md", 0, "Is this still true?", "Ada", Stamp.AddDays(-1), updatedAt, false, deletedAt);

    [Fact]
    public void A_remark_this_device_never_held_is_taken()
    {
        Assert.True(DevbookAnnotationReplication.ShouldApply(Remark(Stamp), local: null));
    }

    [Fact]
    public void A_later_copy_is_taken_and_an_older_one_refused()
    {
        Assert.True(DevbookAnnotationReplication.ShouldApply(Remark(Stamp.AddSeconds(1)), Remark(Stamp)));
        Assert.False(DevbookAnnotationReplication.ShouldApply(Remark(Stamp.AddSeconds(-1)), Remark(Stamp)));
    }

    [Fact]
    public void The_same_version_is_an_echo_and_a_tombstone_of_it_is_taken()
    {
        Assert.False(DevbookAnnotationReplication.ShouldApply(Remark(Stamp), Remark(Stamp)));
        Assert.True(DevbookAnnotationReplication.ShouldApply(Remark(Stamp, Stamp), Remark(Stamp)));
    }
}
