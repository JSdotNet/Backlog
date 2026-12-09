using System.Globalization;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The detail panel's planned hours for one task: a line a day to change or remove,
/// and a line to add another day.
/// </summary>
public sealed class PlannedHoursEditorTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 10, 12);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public PlannedHoursEditorTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static IRenderedComponent<PlannedHoursEditor> Render(BunitContext context, IReadOnlyList<PlannedHoursDay> blocks, List<PlannedHoursDayChange> changes) =>
        context.Render<PlannedHoursEditor>(parameters => parameters
            .Add(c => c.Blocks, blocks)
            .Add(c => c.DefaultDay, Monday)
            .Add(c => c.TestId, "ph")
            .Add(c => c.OnChanged, (PlannedHoursDayChange change) => changes.Add(change)));

    [Fact]
    public void Each_day_is_a_line_with_its_hours()
    {
        using var context = new BunitContext();

        var editor = Render(context, [new(Monday, 3m), new(Monday.AddDays(1), 1.5m)], []);

        Assert.Equal(["2026-10-12", "2026-10-13"], editor.FindAll("[data-testid='ph-row']").Select(row => row.GetAttribute("data-day")));
        Assert.Equal("1.5", editor.Find("[data-testid='ph-hours-2026-10-13'] input").GetAttribute("value"));
    }

    [Fact]
    public void A_changed_figure_is_reported_on_change()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Change("4");

        Assert.Equal([new PlannedHoursDayChange(Monday, 4m)], changes);
    }

    [Fact]
    public void A_figure_that_is_no_number_is_said_and_not_reported()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Input("lots");
        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Change("lots");

        Assert.Empty(changes);
        Assert.Equal("3", editor.Find("[data-testid='ph-hours-2026-10-12'] input").GetAttribute("value"));
        Assert.Equal("Give the hours as a number.", editor.Find("[data-testid='ph-error']").TextContent);
    }

    /// <summary>A number out of range is the host's to judge in its own words (the Tasks
    /// editor's form asks the task's rule, local ADR 0079): it is handed on and the editor
    /// says nothing of its own. Entry 22's finding still holds — the field goes back to
    /// the stored figure rather than reading as kept.</summary>
    [Theory]
    [InlineData("30", 30)]
    [InlineData("0", 0)]
    [InlineData("0.1", 0)]
    public void A_figure_out_of_range_is_handed_on_and_the_field_goes_back(string typed, double hours)
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Input(typed);
        Assert.Equal(typed, editor.Find("[data-testid='ph-hours-2026-10-12'] input").GetAttribute("value"));

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Change(typed);

        Assert.Equal([new PlannedHoursDayChange(Monday, (decimal)hours)], changes);
        Assert.Equal("3", editor.Find("[data-testid='ph-hours-2026-10-12'] input").GetAttribute("value"));
        Assert.Empty(editor.FindAll("[data-testid='ph-error']"));
    }

    /// <summary>The host's refusal is what is said under the lines.</summary>
    [Fact]
    public void The_hosts_refusal_is_said_under_the_lines()
    {
        using var context = new BunitContext();

        var editor = context.Render<PlannedHoursEditor>(parameters => parameters
            .Add(c => c.Blocks, [new PlannedHoursDay(Monday, 3m)])
            .Add(c => c.TestId, "ph")
            .Add(c => c.Error, "Planned hours of 30 are not more than 0 and at most 24."));

        Assert.Equal("Planned hours of 30 are not more than 0 and at most 24.", editor.Find("[data-testid='ph-error']").TextContent);
    }

    [Fact]
    public void An_added_figure_out_of_range_is_handed_on_and_stays_typed()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [], changes);

        editor.Find("[data-testid='ph-add-hours'] input").Input("25");
        editor.Find("[data-testid='ph-add']").Click();

        Assert.Equal([new PlannedHoursDayChange(Monday, 25m)], changes);
        Assert.Equal("25", editor.Find("[data-testid='ph-add-hours'] input").GetAttribute("value"));
        Assert.Empty(editor.FindAll("[data-testid='ph-error']"));
    }

    [Fact]
    public void A_figure_that_rounds_to_the_stored_one_shows_the_stored_one()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Input("3.1");
        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Change("3.1");

        Assert.Empty(changes);
        Assert.Equal("3", editor.Find("[data-testid='ph-hours-2026-10-12'] input").GetAttribute("value"));
        Assert.Empty(editor.FindAll("[data-testid='ph-error']"));
    }

    [Fact]
    public void Taking_a_suggested_figure_for_a_day_commits_it_at_once()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Click();
        Assert.Equal(
            ["0.5h", "1h", "2h", "3h", "4h", "6h", "8h"],
            editor.FindAll("[data-testid='ph-hours-2026-10-12'] [role='option']").Select(option => option.TextContent));

        editor.Find("[data-testid='ph-hours-2026-10-12-option-0']").Click();

        Assert.Equal([new PlannedHoursDayChange(Monday, 0.5m)], changes);
    }

    [Fact]
    public void A_typed_figure_for_a_day_commits_on_enter_and_once()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Input("2.5");
        Assert.Empty(changes);

        editor.Find("[data-testid='ph-hours-2026-10-12'] input").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        // The change a browser raises after Enter carries the same figure.
        editor.Find("[data-testid='ph-hours-2026-10-12'] input").Change("2.5");

        Assert.Equal([new PlannedHoursDayChange(Monday, 2.5m)], changes);
    }

    /// <summary>The add line's day is picked beside its figure, so a suggestion only
    /// fills the figure and "Add hours" commits both.</summary>
    [Fact]
    public void Taking_a_suggestion_on_the_add_line_waits_for_add_hours()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [], changes);

        editor.Find("[data-testid='ph-add-hours'] input").Click();
        editor.Find("[data-testid='ph-add-hours-option-3']").Click();

        Assert.Empty(changes);
        Assert.Equal("3", editor.Find("[data-testid='ph-add-hours'] input").GetAttribute("value"));

        editor.Find("[data-testid='ph-add']").Click();
        Assert.Equal([new PlannedHoursDayChange(Monday, 3m)], changes);
    }

    [Fact]
    public void Remove_reports_the_day_with_no_hours()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [new(Monday, 3m)], changes);

        editor.Find("[data-testid='ph-remove-2026-10-12']").Click();

        Assert.Equal([new PlannedHoursDayChange(Monday, null)], changes);
    }

    [Fact]
    public void Add_reports_the_day_picked_and_its_hours()
    {
        using var context = new BunitContext();
        var changes = new List<PlannedHoursDayChange>();
        var editor = Render(context, [], changes);

        Assert.Equal("2026-10-12", editor.Find("[data-testid='ph-add-day'] input").GetAttribute("value"));
        editor.Find("[data-testid='ph-add-day'] input").Input("2026-10-14");
        editor.Find("[data-testid='ph-add-hours'] input").Input("2");
        editor.Find("[data-testid='ph-add']").Click();

        Assert.Equal([new PlannedHoursDayChange(new DateOnly(2026, 10, 14), 2m)], changes);
    }
}

/// <summary>The hours arithmetic and wording, apart from the markup.</summary>
public sealed class CalendarHoursTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    /// <summary>A number field hands its value over with a point whatever the culture, so
    /// "1.5" is one and a half in a culture that groups thousands with a point too.</summary>
    [Theory]
    [InlineData("nl-NL", "1.5", 1.5)]
    [InlineData("nl-NL", "2,5", 2.5)]
    [InlineData("en-US", "2.5h", 2.5)]
    [InlineData("en-US", "24", 24)]
    public void A_typed_figure_is_read_with_a_point_first_and_never_grouped(string culture, string typed, double hours)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        Assert.Equal((decimal)hours, CalendarHours.Parse(typed));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("24.25")]
    [InlineData("1,000")]
    [InlineData("0.1")]
    [InlineData("")]
    public void A_figure_that_is_no_number_of_hours_reads_as_none(string typed)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        Assert.Null(CalendarHours.Parse(typed));
    }

    /// <summary>Read keeps any number, in range or not, rounded as Parse rounds it, for a
    /// host that judges the range in its own words.</summary>
    [Theory]
    [InlineData("30", 30)]
    [InlineData("0.1", 0)]
    [InlineData("-2", -2)]
    [InlineData("24.3h", 24.25)]
    public void Read_keeps_any_number_rounded_to_quarters(string typed, double hours)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        Assert.Equal((decimal)hours, CalendarHours.Read(typed));
        Assert.False(CalendarHours.InRange((decimal)hours));
    }

    [Fact]
    public void The_largest_number_is_read_without_overflowing()
    {
        Assert.Equal(decimal.MaxValue, CalendarHours.Read(decimal.MaxValue.ToString(CultureInfo.InvariantCulture)));
        Assert.Null(CalendarHours.Parse(decimal.MaxValue.ToString(CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("lots")]
    [InlineData("1,000")]
    public void Read_refuses_what_is_no_number(string typed)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        Assert.Null(CalendarHours.Read(typed));
    }

    [Fact]
    public void The_field_starts_from_an_invariant_figure()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("nl-NL");

        Assert.Equal("2.5", CalendarHours.Edit(2.5m));
    }
}
