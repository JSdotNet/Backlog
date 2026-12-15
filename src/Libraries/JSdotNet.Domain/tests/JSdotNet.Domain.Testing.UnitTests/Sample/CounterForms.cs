using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Validation;

namespace JSdotNet.Domain.Testing.UnitTests.Sample;

/// <summary>A form that surfaces <see cref="CounterRules.StepIsPositive"/> through an adapter that asks the guard.</summary>
internal sealed class CounterStepForm
{
    [Rule<StepIsPositiveOnForm>]
    public int? Step { get; set; }
}

/// <summary>Maps the form's step onto <see cref="CounterRules.StepIsPositive"/> and asks it: what a proof proves.</summary>
internal sealed class StepIsPositiveOnForm : RuleAdapter<CounterStepForm, int>
{
    protected override Guard<int> Guard => CounterRules.StepIsPositive;

    protected override bool TryMap(CounterStepForm model, out int input)
    {
        input = model.Step.GetValueOrDefault();
        return model.Step is not null;
    }
}

/// <summary>A form whose attribute names the same rule but never asks its guard.</summary>
internal sealed class BypassedStepForm
{
    [Rule<BypassingStepIsPositiveOnForm>]
    public int? Step { get; set; }
}

/// <summary>
/// The adapter a proof must catch: it carries the rule id and the rule's words, but judges the
/// step itself, a second copy of the guard's logic that drifts from it unseen.
/// </summary>
internal sealed class BypassingStepIsPositiveOnForm : RuleAdapter
{
    public override string RuleId => CounterRules.StepIsPositive.Id;

    public override Error? Check(object? value, object model) =>
        value is int step && step <= 0
            ? Error.Validation(RuleId, $"A step of {step} does not count up.")
            : null;
}

/// <summary>Validates a sample form the way DataAnnotations does and keeps the messages.</summary>
internal static class CounterForms
{
    public static IReadOnlyList<string?> Messages(object form)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);
        return [.. results.Select(result => result.ErrorMessage)];
    }
}
