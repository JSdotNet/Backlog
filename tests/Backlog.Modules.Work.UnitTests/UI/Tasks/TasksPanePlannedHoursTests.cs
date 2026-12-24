using System.Globalization;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.UI.Components.Tasks;
using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// Planned hours in the Tasks detail panel, over a real store in a temporary folder: a
/// block made, changed and removed from the panel's Planned hours section, each written
/// to the entry as its own field and read back from the store, and a figure the module
/// refuses. The Calendar's own hours are <see cref="CalendarSurfaceTests"/>'.
/// <para>
/// Dates are relative to the real today, because the pane reads its own clock.
/// </para>
/// </summary>
public sealed class TasksPanePlannedHoursTests
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Another day of today's month.</summary>
    private static DateOnly Day => Today.Day <= 15 ? Today.AddDays(3) : Today.AddDays(-3);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<IReadOnlyList<PlannedHoursDto>> StoredAsync(TasksPaneHost host, EntryRow row)
    {
        await host.State.ReloadFromStoreAsync();
        return Assert.Single(host.State.Rows, candidate => candidate.Id == row.Id).PlannedHours;
    }

    [Fact]
    public async Task The_detail_panels_planned_hours_add_change_and_remove_a_block()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.OpenAsync(row);
        var pane = host.Render();

        var section = pane.Find("[data-testid='entry-planned-hours']");
        Assert.Contains("Planned hours", section.TextContent, StringComparison.Ordinal);

        await pane.InputAsync("[data-testid='entry-planned-hours-editor-add-day'] input", Iso(Day));
        await pane.InputAsync("[data-testid='entry-planned-hours-editor-add-hours'] input", "4");
        await pane.ClickAsync("[data-testid='entry-planned-hours-editor-add']");

        pane.WaitForAssertion(() => Assert.Equal(
            "4",
            pane.Find($"[data-testid='entry-planned-hours-editor-hours-{Iso(Day)}'] input").GetAttribute("value")));
        Assert.Equal([new PlannedHoursDto(Day, 4m)], row.PlannedHours);

        await pane.ChangeAsync($"[data-testid='entry-planned-hours-editor-hours-{Iso(Day)}'] input", "1.5");
        pane.WaitForAssertion(() => Assert.Equal([new PlannedHoursDto(Day, 1.5m)], row.PlannedHours));

        await pane.ClickAsync($"[data-testid='entry-planned-hours-editor-remove-{Iso(Day)}']");
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='entry-planned-hours-editor-row']")));
        Assert.Empty(await StoredAsync(host, row));
    }

    /// <summary>A figure the module refuses is said on the entry and the band reads Error;
    /// nothing is written.</summary>
    [Fact]
    public async Task A_refused_figure_is_said_and_nothing_is_written()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");

        await host.State.SetPlannedHoursAsync(row, Day, 30m);

        Assert.Equal("Planned hours of 30 are not more than 0 and at most 24.", row.PlannedHoursError);
        Assert.Empty(await StoredAsync(host, row));
    }

    /// <summary>The planned-hours form's own rule (local ADR 0079): a figure the task's
    /// <c>work.task.planned-hours-within-a-day</c> refuses is said beside the field in the
    /// rule's words, and never reaches the save — the store holds nothing and the band
    /// never moved.</summary>
    [Fact]
    public async Task A_figure_the_rule_refuses_is_said_beside_the_field_and_never_saved()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.OpenAsync(row);
        var pane = host.Render();
        var bandBefore = host.State.SaveStateLabel;

        await ChangeAsync(pane, new PlannedHoursDayChange(Day, 30m));

        pane.WaitForAssertion(() => Assert.Equal(
            "Planned hours of 30 are not more than 0 and at most 24.",
            pane.Find("[data-testid='entry-planned-hours-editor-error']").TextContent));
        Assert.Equal(
            ["Planned hours of 30 are not more than 0 and at most 24."],
            FieldMessages(pane, nameof(PlannedHoursForm.Hours)));
        Assert.Equal(bandBefore, host.State.SaveStateLabel);
        Assert.Empty(await StoredAsync(host, row));
    }

    /// <summary>Typed, not handed in: a figure out of range typed into a day's real hours
    /// field reaches the form, and the rule's own sentence is said at the field — never
    /// the editor's — while the field goes back to the figure the day still holds.</summary>
    [Fact]
    public async Task A_figure_typed_out_of_range_is_said_at_the_field_in_the_rules_words()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.State.SetPlannedHoursAsync(row, Day, 3m);
        await host.OpenAsync(row);
        var pane = host.Render();
        var field = $"[data-testid='entry-planned-hours-editor-hours-{Iso(Day)}'] input";

        await pane.InputAsync(field, "30");
        await pane.ChangeAsync(field, "30");

        pane.WaitForAssertion(() => Assert.Equal(
            "Planned hours of 30 are not more than 0 and at most 24.",
            pane.Find("[data-testid='entry-planned-hours-editor-error']").TextContent));
        Assert.Equal(
            ["Planned hours of 30 are not more than 0 and at most 24."],
            FieldMessages(pane, nameof(PlannedHoursForm.Hours)));
        Assert.Equal("3", pane.Find(field).GetAttribute("value"));
        Assert.Equal([new PlannedHoursDto(Day, 3m)], await StoredAsync(host, row));
    }

    /// <summary>The add line's figure reaches the form the same way.</summary>
    [Fact]
    public async Task A_figure_added_out_of_range_is_said_at_the_field_in_the_rules_words()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.OpenAsync(row);
        var pane = host.Render();

        await pane.InputAsync("[data-testid='entry-planned-hours-editor-add-day'] input", Iso(Day));
        await pane.InputAsync("[data-testid='entry-planned-hours-editor-add-hours'] input", "0");
        await pane.ClickAsync("[data-testid='entry-planned-hours-editor-add']");

        pane.WaitForAssertion(() => Assert.Equal(
            "Planned hours of 0 are not more than 0 and at most 24.",
            pane.Find("[data-testid='entry-planned-hours-editor-error']").TextContent));
        Assert.Equal("0", pane.Find("[data-testid='entry-planned-hours-editor-add-hours'] input").GetAttribute("value"));
        Assert.Empty(await StoredAsync(host, row));
    }

    /// <summary>A refusal the form said is about a figure on screen; once the hours move
    /// without the field — a save made elsewhere — it is no longer said.</summary>
    [Fact]
    public async Task A_refusal_the_form_said_goes_when_the_hours_move_elsewhere()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.OpenAsync(row);
        var pane = host.Render();
        await ChangeAsync(pane, new PlannedHoursDayChange(Day, 30m));
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='entry-planned-hours-editor-error']")));

        await pane.InvokeAsync(() => host.State.SetPlannedHoursAsync(row, Day, 2m));
        pane.Render();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='entry-planned-hours-editor-error']")));
        Assert.Equal([new PlannedHoursDto(Day, 2m)], row.PlannedHours);
    }

    /// <summary>A save the form let through but the module refused: the save's
    /// <c>Error</c> goes on the form, so it is said beside the field, and the band reads
    /// that it could not save — never Saved.</summary>
    [Fact]
    public async Task An_error_the_save_returns_is_said_beside_the_field_and_the_band_does_not_say_saved()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Refactor sync\n`task` `!ready`\n");
        await host.OpenAsync(row);
        var pane = host.Render();
        Assert.True(await host.EntriesElsewhere().DeleteAsync(row.Id!.Value, TestContext.Current.CancellationToken) is Ok);

        await ChangeAsync(pane, new PlannedHoursDayChange(Day, 4m));

        pane.WaitForAssertion(() => Assert.Equal(
            "That entry no longer exists.",
            pane.Find("[data-testid='entry-planned-hours-editor-error']").TextContent));
        Assert.Equal(["That entry no longer exists."], pane.FindComponent<PlannedHoursField>().Instance.EditContext.GetValidationMessages());
        Assert.NotEqual("Saved", host.State.SaveStateLabel);
        Assert.Equal("Couldn't save", host.State.SaveStateLabel);
    }

    // The editor hands its change to the field exactly as a committed figure does; driven
    // here where a test is about the field's form and save rather than the typing, which
    // A_figure_typed_out_of_range_is_said_at_the_field_in_the_rules_words drives.
    private static Task ChangeAsync(IRenderedComponent<TasksPane> pane, PlannedHoursDayChange change)
    {
        var editor = pane.FindComponent<PlannedHoursEditor>();
        return pane.InvokeAsync(() => editor.Instance.OnChanged.InvokeAsync(change));
    }

    private static IEnumerable<string> FieldMessages(IRenderedComponent<TasksPane> pane, string field)
    {
        var editContext = pane.FindComponent<PlannedHoursField>().Instance.EditContext;
        return editContext.GetValidationMessages(editContext.Field(field));
    }
}
