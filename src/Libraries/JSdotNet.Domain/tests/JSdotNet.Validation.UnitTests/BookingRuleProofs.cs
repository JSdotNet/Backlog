using JSdotNet.Domain.Testing;
using JSdotNet.Validation.UnitTests.Sample;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace JSdotNet.Validation.UnitTests;

/// <summary>
/// The boundary proof for a surfaced rule: with the rule knocked out, the form's own
/// validation pipeline lets the value through, so the test fails — which proves the
/// attribute reached the rule.
/// </summary>
public sealed class BookingRuleProofs
{
    [ProofFact("sample.booking.stay-is-a-night-or-more", Adapter = typeof(StayIsANightOrMoreOnForm))]
    public async Task A_stay_of_no_nights_is_refused_on_the_form()
    {
        using var services = new ServiceCollection().AddValidation().BuildServiceProvider();
        var editContext = new EditContext(new BookingForm { Nights = 0 });
        using var _ = editContext.EnableDataAnnotationsValidation(services);

        var valid = await editContext.ValidateAsync(TestContext.Current.CancellationToken);

        Assert.False(valid);
        Assert.Equal(["A stay of 0 nights is no stay."], editContext.GetValidationMessages(editContext.Field(nameof(BookingForm.Nights))));
    }

    [ProofFact("sample.booking.stay-is-a-night-or-more", Adapter = typeof(StayIsANightOrMoreOnCommand))]
    public async Task A_stay_of_no_nights_is_refused_on_the_command()
    {
        using var services = new ServiceCollection().AddValidation().BuildServiceProvider();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 0 }, services, TestContext.Current.CancellationToken);

        Assert.Equal("sample.booking.stay-is-a-night-or-more", Assert.Single(Assert.IsType<JSdotNet.Domain.Results.Failure>(result.Value).Errors).Code);
    }
}

/// <summary>Every rule the sample declares, and every adapter its forms ask a rule through, is proved.</summary>
public sealed class SampleRulesAreProved() : RuleCoverageGate(typeof(BookingRules).Assembly, typeof(BookingForm).Assembly);
