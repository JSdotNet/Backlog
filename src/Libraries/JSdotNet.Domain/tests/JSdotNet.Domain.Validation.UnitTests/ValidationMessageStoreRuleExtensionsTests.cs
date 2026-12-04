using JSdotNet.Domain.Results;
using JSdotNet.Domain.Validation.Blazor;
using JSdotNet.Domain.Validation.UnitTests.Sample;
using Microsoft.AspNetCore.Components.Forms;

namespace JSdotNet.Domain.Validation.UnitTests;

/// <summary>A save's <see cref="Error"/> put on a Blazor form as a field message.</summary>
public sealed class ValidationMessageStoreRuleExtensionsTests
{
    [Fact]
    public void An_error_coded_by_a_rule_lands_on_the_field_that_carries_the_rule()
    {
        var editContext = new EditContext(new BookingForm { Nights = 0 });
        var store = new ValidationMessageStore(editContext);
        var changed = 0;
        editContext.OnValidationStateChanged += (_, _) => changed++;

        var field = store.Add(editContext, Error.Validation("sample.booking.stay-is-a-night-or-more", "A stay of 0 nights is no stay."));

        Assert.Equal(nameof(BookingForm.Nights), field.FieldName);
        Assert.Equal(["A stay of 0 nights is no stay."], editContext.GetValidationMessages(editContext.Field(nameof(BookingForm.Nights))));
        Assert.Equal(1, changed);
    }

    [Fact]
    public void An_error_no_field_names_lands_on_the_whole_form()
    {
        var editContext = new EditContext(new BookingForm());
        var store = new ValidationMessageStore(editContext);

        var field = store.Add(editContext, Error.NotFound("entry.not_found", "That entry no longer exists."));

        Assert.Equal(string.Empty, field.FieldName);
        Assert.Equal(["That entry no longer exists."], editContext.GetValidationMessages());
    }

    [Fact]
    public void No_error_is_no_message()
    {
        var editContext = new EditContext(new BookingForm());

        Assert.Throws<ArgumentException>(() => new ValidationMessageStore(editContext).Add(editContext, Error.None));
    }
}
