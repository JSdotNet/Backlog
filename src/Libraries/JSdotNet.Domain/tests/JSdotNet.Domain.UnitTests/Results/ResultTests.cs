using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.UnitTests.Results;

/// <summary>
/// The result union (app-defaults ADR 0005): the factories and conversions put
/// the outcome in the case a caller's exhaustive switch reads, and a failure
/// always carries a real error.
/// </summary>
public class ResultTests
{
    private static readonly Error Refused = Error.Validation("thing.refused", "The thing was refused.");

    [Fact]
    public void Should_BeTheOkCase_When_Succeeded()
    {
        Assert.IsType<Ok>(Result.Success().Value);
    }

    [Fact]
    public void Should_HoldTheValue_When_SucceededWithAValue()
    {
        var ok = Assert.IsType<Ok<int>>(Result.Success(42).Value);

        Assert.Equal(42, ok.Value);
    }

    [Fact]
    public void Should_HoldTheError_When_Failed()
    {
        Assert.Equal(Refused, Assert.IsType<Failure>(Result.Failure(Refused).Value).Error);
        Assert.Equal(Refused, Assert.IsType<Failure>(Result.Failure<int>(Refused).Value).Error);
    }

    [Fact]
    public void Should_Throw_When_FailedWithNoError()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
        Assert.Throws<ArgumentException>(() => Result.Failure<int>(Error.None));
    }

    [Fact]
    public void Should_BeTheOkCase_When_ConvertedFromAValue()
    {
        Result<string> result = "kept";

        var ok = Assert.IsType<Ok<string>>(result.Value);
        Assert.Equal("kept", ok.Value);
    }

    [Fact]
    public void Should_BeAFailureCarryingTheError_When_ConvertedFromAnError()
    {
        Result plain = Refused;
        Result<string> valued = Refused;

        Assert.Equal(Refused, Assert.IsType<Failure>(plain.Value).Error);
        Assert.Equal(Refused, Assert.IsType<Failure>(valued.Value).Error);
    }

    [Fact]
    public void Should_ReadTheCase_When_SwitchedOverExhaustively()
    {
        Result<int> result = 7;

        var read = result switch
        {
            Ok<int>(var value) => value,
            Failure => -1,
        };

        Assert.Equal(7, read);
    }
}
