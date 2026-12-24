namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// When a remark raises an alert and when the alerts about it end, read as Devbook's own
/// rule (local ADR 0085 §10). The decorator that carries it to Notifications is
/// <c>RemarkNotificationStoreTests</c>' in the adapters' suite.
/// </summary>
public sealed class RemarkAlertRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private static DevbookAnnotation Remark(string body = "Is this still true?", TimeSpan? age = null) =>
        new(Guid.NewGuid(), "backlog", ".devbook/arc42/05.md", 0, body, "Ada", Now - (age ?? TimeSpan.FromMinutes(5)), Now);

    [Fact]
    public void A_recent_open_remark_unknown_here_arrives()
    {
        Assert.True(RemarkAlertRules.Arrived(before: null, after: Remark(), Now));
    }

    [Fact]
    public void An_empty_draft_filled_in_elsewhere_arrives()
    {
        var remark = Remark();

        Assert.True(RemarkAlertRules.Arrived(before: remark with { Body = " " }, after: remark, Now));
    }

    [Fact]
    public void A_remark_already_known_a_draft_a_resolved_one_or_an_old_one_does_not_arrive()
    {
        var remark = Remark();

        Assert.False(RemarkAlertRules.Arrived(before: remark, after: remark, Now));
        Assert.False(RemarkAlertRules.Arrived(before: null, after: remark with { Body = "" }, Now));
        Assert.False(RemarkAlertRules.Arrived(before: null, after: remark with { Resolved = true }, Now));
        Assert.False(RemarkAlertRules.Arrived(before: null, after: Remark(age: RemarkAlertRules.AlertWindow + TimeSpan.FromMinutes(1)), Now));
        Assert.False(RemarkAlertRules.Arrived(before: null, after: null, Now));
    }

    [Fact]
    public void Only_the_step_out_of_open_ends_a_remark()
    {
        var open = Remark();

        Assert.True(RemarkAlertRules.Ended(open, open with { Resolved = true }));
        Assert.True(RemarkAlertRules.Ended(open, open with { DeletedAt = Now }));
        Assert.True(RemarkAlertRules.Ended(open, null));
        Assert.False(RemarkAlertRules.Ended(open with { Resolved = true }, open with { Resolved = true }));
        Assert.False(RemarkAlertRules.Ended(open with { Resolved = true }, open));
        Assert.False(RemarkAlertRules.Ended(open, open));
    }

    [Fact]
    public void A_remark_lives_while_it_is_held_open()
    {
        var open = Remark();

        Assert.True(RemarkAlertRules.IsLive(open));
        Assert.False(RemarkAlertRules.IsLive(open with { Resolved = true }));
        Assert.False(RemarkAlertRules.IsLive(open with { DeletedAt = Now }));
        Assert.False(RemarkAlertRules.IsLive(null));
    }
}
