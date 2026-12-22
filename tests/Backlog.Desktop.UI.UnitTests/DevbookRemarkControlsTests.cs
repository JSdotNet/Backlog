namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The remark callbacks a chapter panel binds: all of them, Reply included, on an active
/// repository; none on an archived one (local ADR 0102 §2).
/// </summary>
public sealed class DevbookRemarkControlsTests
{
    private static DevbookRemarkCallbacks For(bool archived) => DevbookRemarkControls.For(
        new object(), archived,
        add: _ => Task.CompletedTask, resolve: _ => Task.CompletedTask, edit: _ => Task.CompletedTask, reply: _ => Task.CompletedTask, delete: _ => Task.CompletedTask, removeResolved: () => Task.CompletedTask);

    [Fact]
    public void An_active_repository_binds_reply_with_the_other_remark_controls()
    {
        var remarks = For(archived: false);

        Assert.True(remarks.Reply.HasDelegate);
        Assert.True(remarks.Edit.HasDelegate);
    }

    [Fact]
    public void An_archived_repository_binds_no_reply()
    {
        var remarks = For(archived: true);

        Assert.False(remarks.Reply.HasDelegate);
        Assert.False(remarks.Edit.HasDelegate);
    }
}
