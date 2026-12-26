namespace Backlog.ArchitectureTests;

/// <summary>
/// The first line of a session row, asserted against the stylesheet because bUnit brings
/// no layout engine: the plan tag chip is drawn over the end of that line, so the slot
/// kept for it may never wrap to another one.
/// </summary>
public class SessionRowStylesheetTests
{
    [Fact]
    public void The_plan_chips_slot_never_wraps_off_the_first_line()
    {
        var rules = CssRules.TopLevel(Css);
        var line = Assert.Single(rules, rule => rule.Selectors.Contains(".sessions-row__line"));
        var head = Assert.Single(rules, rule => rule.Selectors.Contains(".sessions-row__head"));

        Assert.Equal("nowrap", CssRules.Effective(Css, ".sessions-row__head").GetValueOrDefault("flex-wrap"));

        // The head is a line too, and the two rules weigh the same: the later one wins.
        Assert.True(head.Line > line.Line, ".sessions-row__head must come after .sessions-row__line.");
    }

    /// <summary>At phone width the first line does wrap, so the order puts the mark and the
    /// slot before everything else, and the slot takes what the mark leaves.</summary>
    [Fact]
    public void At_phone_width_the_mark_and_the_slot_fill_the_first_line()
    {
        const string query = "@container sessions-content (max-width: 30rem) {";
        var start = Css.IndexOf(query, StringComparison.Ordinal);

        Assert.True(start >= 0, "sessions.css has no phone-width block.");

        var block = Css[(start + query.Length)..Css.IndexOf("\n}", start, StringComparison.Ordinal)];
        var slot = CssRules.Effective(block, ".sessions-group__item--tagged .sessions-row__tag-slot");

        Assert.Equal("-2", CssRules.Effective(block, ".sessions-group__item--tagged .sessions-row__kind").GetValueOrDefault("order"));
        Assert.Equal("-1", slot.GetValueOrDefault("order"));
        Assert.Equal("1 0 calc(100% - 4rem)", slot.GetValueOrDefault("flex"));
    }

    private static string Css => File.ReadAllText(Path.Combine(
        Repository.Root.FullName,
        "src", "Modules", "Sessions", "Backlog.Modules.Sessions.UI", "wwwroot", "sessions.css")).ReplaceLineEndings("\n");
}
