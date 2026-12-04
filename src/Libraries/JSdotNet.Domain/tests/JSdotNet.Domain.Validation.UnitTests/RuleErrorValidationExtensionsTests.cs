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
    public void A_success_is_no_problem()
    {
        Assert.Empty(Result.Success().ToValidationProblem());
    }
}
