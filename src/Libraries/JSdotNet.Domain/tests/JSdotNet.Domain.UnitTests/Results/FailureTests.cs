using System.Collections.Immutable;
using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.UnitTests.Results;

/// <summary>
/// The failure case of the result union (local ADR 0079 §2): one error or
/// more, never none, with the first one at hand for a caller that shows one.
/// </summary>
public class FailureTests
{
    private static readonly Error Refused = Error.Validation("thing.refused", "The thing was refused.");
    private static readonly Error Missing = Error.NotFound("thing.missing", "The thing is missing.");

    [Fact]
    public void Should_HoldTheOneError_When_MadeOfAnError()
    {
        var failure = Failure.Of(Refused);

        Assert.Equal([Refused], failure.Errors);
        Assert.Equal(Refused, failure.Error);
    }

    [Fact]
    public void Should_HoldEveryErrorInOrder_When_MadeOfSeveral()
    {
        var failure = Failure.Of([Refused, Missing]);

        Assert.Equal([Refused, Missing], failure.Errors);
        Assert.Equal(Refused, failure.Error);
    }

    [Fact]
    public void Should_Throw_When_MadeOfNoErrors()
    {
        Assert.Throws<ArgumentException>(() => new Failure([]));
        Assert.Throws<ArgumentException>(() => new Failure(default));
        Assert.Throws<ArgumentException>(() => Failure.Of(ImmutableArray<Error>.Empty));
    }

    [Fact]
    public void Should_Throw_When_AnErrorIsNone()
    {
        Assert.Throws<ArgumentException>(() => Failure.Of(Error.None));
        Assert.Throws<ArgumentException>(() => Failure.Of([Refused, Error.None]));
    }

    [Fact]
    public void Should_BeEqual_When_TheErrorsAreTheSame()
    {
        var first = Failure.Of([Refused, Missing]);
        var second = Failure.Of([Refused, Missing]);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, Failure.Of([Missing, Refused]));
    }

    [Fact]
    public void Should_PrintEveryError_When_Printed()
    {
        Assert.Equal(
            "Failure { thing.refused: The thing was refused., thing.missing: The thing is missing. }",
            Failure.Of([Refused, Missing]).ToString());
    }

    [Fact]
    public void Should_BeTheFailureCase_When_ConvertedFromErrors()
    {
        ImmutableArray<Error> errors = [Refused, Missing];

        Result plain = errors;
        Result<string> valued = errors;

        Assert.Equal(errors, Assert.IsType<Failure>(plain.Value).Errors);
        Assert.Equal(errors, Assert.IsType<Failure>(valued.Value).Errors);
    }

    [Fact]
    public void Should_BeTheFailureCase_When_ConvertedFromAFailure()
    {
        var failure = Failure.Of(Refused);

        Result plain = failure;
        Result<int> valued = failure;

        Assert.Same(failure, plain.Value);
        Assert.Same(failure, valued.Value);
    }

    [Fact]
    public void Should_Throw_When_ConvertedFromNoErrors()
    {
        Assert.Throws<ArgumentException>(() => { Result _ = ImmutableArray<Error>.Empty; });
        Assert.Throws<ArgumentException>(() => { Result<int> _ = ImmutableArray<Error>.Empty; });
    }
}
