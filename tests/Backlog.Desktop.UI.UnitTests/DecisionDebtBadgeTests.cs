namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The badge a decision record's Consequence wears for the debt record it links: the
/// debt's severity from its meta, and its place on the debt ladder — the state Backlog
/// stores for it first (local ADRs 0089 §9 and 0090 §2), the file's own status second, and
/// none while Devbook status is switched off.
/// </summary>
public sealed class DecisionDebtBadgeTests
{
    private const string DebtPath = ".devbook/architecture/tdr/0027-the-backups-sha-lookup-sends-the-default-media-type.md";

    [Fact]
    public void A_linked_debt_shows_its_severity_and_its_file_lifecycle()
    {
        var badge = DecisionDebtBadge.For(DebtPath, Catalog(), C4RecordStates.None, statusShown: true);

        Assert.NotNull(badge);
        Assert.Equal(DevbookDebtSeverity.High, badge.Severity);
        Assert.Equal(DevbookDebtLifecycle.Identified, badge.Lifecycle);
    }

    [Fact]
    public void The_stored_state_wins_over_the_file()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        Assert.False(subjects.SetState("repo", DevbookSubject.Debt(DebtPath), "in-progress", "test").IsRefused);

        var badge = DecisionDebtBadge.For(DebtPath, Catalog(), C4RecordStates.From(subjects.List("repo")), statusShown: true);

        Assert.Equal(DevbookDebtLifecycle.InProgress, badge!.Lifecycle);
    }

    [Fact]
    public void With_status_switched_off_no_state_is_drawn()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        Assert.False(subjects.SetState("repo", DevbookSubject.Debt(DebtPath), "resolved", "test").IsRefused);

        var badge = DecisionDebtBadge.For(DebtPath, Catalog(), C4RecordStates.From(subjects.List("repo")), statusShown: false);

        Assert.Null(badge!.Lifecycle);
        Assert.Equal(DevbookDebtSeverity.High, badge.Severity);
    }

    [Fact]
    public void A_severity_off_the_scale_shows_none()
    {
        var debt = DevbookMarkdownParser.Parse(".devbook/arc42/tdr/0001-x.md", "# TDR 0001\n\n```meta\nseverity: enormous\n```\n");

        var badge = DecisionDebtBadge.For(debt.Path, new Arc42DevbookCatalog("root", true, [debt]), C4RecordStates.None, statusShown: true);

        Assert.Null(badge!.Severity);
    }

    [Theory]
    [InlineData(".devbook/arc42/tdr/0999-missing.md")]
    [InlineData(".devbook/architecture/05-building-block-view.md")]
    public void A_link_that_resolves_to_no_debt_record_has_no_badge(string path) =>
        Assert.Null(DecisionDebtBadge.For(path, Catalog(), C4RecordStates.None, statusShown: true));

    [Fact]
    public void Without_a_catalog_there_is_no_badge() =>
        Assert.Null(DecisionDebtBadge.For(DebtPath, null, C4RecordStates.None, statusShown: true));

    private static Arc42DevbookCatalog Catalog() =>
        new("root", true,
        [
            DevbookMarkdownParser.Parse(
                DebtPath,
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "decision-records", Path.GetFileName(DebtPath)))),
            DevbookMarkdownParser.Parse(".devbook/architecture/05-building-block-view.md", "# Building blocks\n"),
        ]);
}
