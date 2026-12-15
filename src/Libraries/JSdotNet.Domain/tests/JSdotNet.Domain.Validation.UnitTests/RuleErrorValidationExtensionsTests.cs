using System.Collections.Immutable;
using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Validation.UnitTests;

/// <summary>An <see cref="Error"/> and a <see cref="Result"/> in the shapes validation speaks.</summary>
public sealed class RuleErrorValidationExtensionsTests
{
    private static readonly Error Refused = Error.Validation("sample.booking.stay-is-a-night-or-more", "A stay of 0 nights is no stay.");

    [Fact]
    public void An_error_becomes_a_result_on_the_member_it_names()
    {
        var result = Refused.ToValidationResult("Nights");

        Assert.Equal("A stay of 0 nights is no stay.", result.ErrorMessage);
        Assert.Equal(["Nights"], result.MemberNames);
    }

    [Fact]
    public void An_error_with_no_member_is_about_the_whole_model()
    {
        Assert.Empty(Refused.ToValidationResult(null).MemberNames);
    }

    [Fact]
    public void No_error_is_no_failure_to_report()
    {
        Assert.Throws<ArgumentException>(() => Error.None.ToValidationResult("Nights"));
    }

    [Fact]
    public void A_failed_result_is_a_problem_keyed_by_member_or_else_by_rule_id()
    {
        Result result = Refused;

        Assert.Equal(["A stay of 0 nights is no stay."], result.ToValidationProblem("nights")["nights"]);
        Assert.Equal(["A stay of 0 nights is no stay."], result.ToValidationProblem()["sample.booking.stay-is-a-night-or-more"]);
    }

    [Fact]
    public void A_failure_with_several_errors_keeps_every_message()
    {
        var tooLong = Error.Validation("sample.booking.stay-is-at-most-a-month", "A stay of 40 nights is too long.");
        Result result = ImmutableArray.Create(Refused, tooLong);

        Assert.Equal(["A stay of 0 nights is no stay.", "A stay of 40 nights is too long."], result.ToValidationProblem("nights")["nights"]);
        var byRule = result.ToValidationProblem();
        Assert.Equal(["A stay of 0 nights is no stay."], byRule["sample.booking.stay-is-a-night-or-more"]);
        Assert.Equal(["A stay of 40 nights is too long."], byRule["sample.booking.stay-is-at-most-a-month"]);
    }

    [Fact]
    public void A_success_is_no_problem()
    {
        Assert.Empty(Result.Success().ToValidationProblem());
    }
}
