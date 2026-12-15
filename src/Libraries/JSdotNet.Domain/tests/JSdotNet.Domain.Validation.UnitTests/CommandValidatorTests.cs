using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Validation.UnitTests.Sample;
using Microsoft.Extensions.DependencyInjection;

namespace JSdotNet.Domain.Validation.UnitTests;

/// <summary>
/// <see cref="CommandValidator.ValidateAsync{T}"/> over a sample command registered by
/// <c>AddValidation()</c>, as the handler pipeline calls it (proposal R24).
/// </summary>
public sealed class CommandValidatorTests
{
    private static ServiceProvider Services() => new ServiceCollection().AddValidation().BuildServiceProvider();

    [Fact]
    public async Task A_command_that_passes_is_ok()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 2 }, services, TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
    }

    [Fact]
    public async Task A_command_failing_two_members_is_one_failure_with_an_error_each()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = null, Nights = 0 }, services, TestContext.Current.CancellationToken);

        var failure = Assert.IsType<Failure>(result.Value);
        Assert.Equal(2, failure.Errors.Length);
        Assert.Contains(failure.Errors, error => error.Code == nameof(BookStay.Guest) && error.Type == ErrorType.Validation);
        Assert.Contains(failure.Errors, error => error.Code == "sample.booking.stay-is-a-night-or-more");
    }

    [Fact]
    public async Task A_rule_failure_keeps_its_rule_id_and_message()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 0 }, services, TestContext.Current.CancellationToken);

        var error = Assert.Single(Assert.IsType<Failure>(result.Value).Errors);
        Assert.Equal("sample.booking.stay-is-a-night-or-more", error.Code);
        Assert.Equal("A stay of 0 nights is no stay.", error.Message);
    }

    [Fact]
    public async Task A_rule_failure_is_told_from_another_attributes_on_the_same_member()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 0 }, services, TestContext.Current.CancellationToken);

        // Range and the rule both refuse 0; the member still gives one error, the rule's.
        var error = Assert.Single(Assert.IsType<Failure>(result.Value).Errors);
        Assert.Equal(Error.Validation("sample.booking.stay-is-a-night-or-more", "A stay of 0 nights is no stay."), error);
    }

    [Fact]
    public async Task A_rule_answers_under_its_rule_id_whatever_code_its_check_returned()
    {
        using var services = Services();
        var command = new BookStay { Guest = "Grace", Nights = 1, Note = "blocked" };

        var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);
        var attribute = new GuestIsNotBlockedAttribute();
        var direct = attribute.GetValidationResult(command.Note, new ValidationContext(command) { MemberName = nameof(BookStay.Note) });

        var expected = Error.Validation("sample.booking.guest-is-not-blocked", "That guest is blocked.");
        Assert.Equal(expected, Assert.Single(Assert.IsType<Failure>(result.Value).Errors));
        Assert.Equal(expected, direct!.ToError());
    }

    [Fact]
    public async Task An_async_rule_failure_keeps_its_rule_id_and_type()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookingForm { Guest = "Ada", Nights = 1 }, services, TestContext.Current.CancellationToken);

        var error = Assert.Single(Assert.IsType<Failure>(result.Value).Errors);
        Assert.Equal(Error.Conflict("sample.booking.name-is-free", "Ada is taken."), error);
    }

    [Fact]
    public async Task A_type_with_no_validation_metadata_has_nothing_to_refuse()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(new object(), services, TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
    }

    [Fact]
    public async Task Services_without_validation_say_what_is_missing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await CommandValidator.ValidateAsync(new BookStay(), services, TestContext.Current.CancellationToken));

        Assert.Contains("AddValidation", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rules_validation_result_turns_back_into_its_error()
    {
        var error = Error.Validation("sample.booking.stay-is-a-night-or-more", "A stay of 0 nights is no stay.");

        Assert.Equal(error, error.ToValidationResult("Nights").ToError());
    }

    [Fact]
    public void Any_other_validation_result_is_a_validation_error_keyed_by_its_member()
    {
        var result = new ValidationResult("The Guest field is required.", ["Guest"]);

        Assert.Equal(Error.Validation("Guest", "The Guest field is required."), result.ToError());
        Assert.Equal(Error.Validation(string.Empty, "Whole model."), new ValidationResult("Whole model.").ToError());
    }
}
