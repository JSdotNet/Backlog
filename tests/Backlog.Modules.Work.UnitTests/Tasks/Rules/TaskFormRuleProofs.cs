using JSdotNet.Domain.Testing;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Tasks.UnitTests.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on the Tasks editor's forms (local ADR
/// 0079): the form is validated through the pipeline the editor runs — an
/// <see cref="EditContext"/> over the services <c>AddWorkValidation()</c> registers — and
/// with the rule knocked out the field has no message, so the test fails. A form the
/// validation never reached, or an attribute that never asked its rule, reads MISWIRED
/// rather than passing quietly.
/// </summary>
public sealed class TaskFormRuleProofs
{
    // The messages are read before the validation is disposed, which clears them.
    private static async Task<IReadOnlyList<string>> FieldMessagesAsync(object form, string field)
    {
        await using var services = new ServiceCollection().AddWorkValidation().BuildServiceProvider();
        var editContext = new EditContext(form);
        using var validation = editContext.EnableDataAnnotationsValidation(services);

        await editContext.ValidateAsync(TestContext.Current.CancellationToken);
        return [.. editContext.GetValidationMessages(editContext.Field(field))];
    }

    [ProofFact("work.task.planned-hours-within-a-day", Adapter = typeof(PlannedHoursWithinADayOnForm))]
    public async Task The_planned_hours_form_refuses_a_figure_of_more_than_a_day()
    {
        var form = new PlannedHoursForm { On = new DateOnly(2026, 12, 4), Hours = 25m };

        var messages = await FieldMessagesAsync(form, nameof(PlannedHoursForm.Hours));

        Assert.Equal(["Planned hours of 25 are not more than 0 and at most 24."], messages);
    }
}
