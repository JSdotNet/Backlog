using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Validation.UnitTests.Sample;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace JSdotNet.Domain.Validation.UnitTests;

/// <summary>
/// <see cref="RuleAttribute{TAdapter}"/> and <see cref="AsyncRuleValidationAttribute"/> on a
/// sample form, through DataAnnotations and through a Blazor <see cref="EditContext"/>
/// over <c>AddValidation()</c>.
/// </summary>
public sealed class RuleAttributeTests
{
    private static RuleAttribute<StayIsANightOrMoreOnForm> NightsRule() =>
        typeof(BookingForm).GetProperty(nameof(BookingForm.Nights))!
            .GetCustomAttributes(typeof(RuleAttribute<StayIsANightOrMoreOnForm>), inherit: false)
            .Cast<RuleAttribute<StayIsANightOrMoreOnForm>>()
            .Single();

    [Fact]
    public void The_attribute_carries_the_rule_id_as_its_id_and_its_message_key()
    {
        var rule = NightsRule();

        Assert.Equal("sample.booking.stay-is-a-night-or-more", rule.RuleId);
        Assert.Equal("sample.booking.stay-is-a-night-or-more", rule.ErrorMessage);
    }

    [Fact]
    public void A_refused_value_fails_with_the_rules_message_on_the_member()
    {
        var form = new BookingForm { Nights = 0 };
        var context = new ValidationContext(form) { MemberName = nameof(BookingForm.Nights) };

        var result = NightsRule().GetValidationResult(form.Nights, context);

        Assert.NotNull(result);
        Assert.Equal("A stay of 0 nights is no stay.", result.ErrorMessage);
        Assert.Equal([nameof(BookingForm.Nights)], result.MemberNames);
    }

    [Fact]
    public void An_allowed_or_empty_value_passes()
    {
        var context = new ValidationContext(new BookingForm()) { MemberName = nameof(BookingForm.Nights) };

        Assert.Null(NightsRule().GetValidationResult(null, context));
        Assert.Null(NightsRule().GetValidationResult(2, new ValidationContext(new BookingForm { Nights = 2 }) { MemberName = nameof(BookingForm.Nights) }));
    }

    [Fact]
    public async Task An_edit_context_puts_both_rules_messages_on_their_fields()
    {
        using var services = new ServiceCollection().AddValidation().BuildServiceProvider();
        var form = new BookingForm { Nights = 0, Guest = "Ada" };
        var editContext = new EditContext(form);
        using var _ = editContext.EnableDataAnnotationsValidation(services);

        var valid = await editContext.ValidateAsync(TestContext.Current.CancellationToken);

        Assert.False(valid);
        Assert.Equal(["A stay of 0 nights is no stay."], editContext.GetValidationMessages(editContext.Field(nameof(BookingForm.Nights))));
        Assert.Equal(["Ada is taken."], editContext.GetValidationMessages(editContext.Field(nameof(BookingForm.Guest))));
    }

    [Fact]
    public async Task An_edit_context_over_a_valid_form_reports_nothing()
    {
        using var services = new ServiceCollection().AddValidation().BuildServiceProvider();
        var editContext = new EditContext(new BookingForm { Nights = 3, Guest = "Grace" });
        using var _ = editContext.EnableDataAnnotationsValidation(services);

        Assert.True(await editContext.ValidateAsync(TestContext.Current.CancellationToken));
        Assert.Empty(editContext.GetValidationMessages());
    }

    [Fact]
    public void An_adapter_given_another_model_says_which_it_reads()
    {
        var adapter = new StayIsANightOrMoreOnForm();

        var thrown = Assert.Throws<ArgumentException>(() => adapter.Check(1, new object()));

        Assert.Contains(nameof(BookingForm), thrown.Message, StringComparison.Ordinal);
    }
}
