using JSdotNet.Domain.Entities;

namespace JSdotNet.Domain.UnitTests.Entities;

/// <summary>The aggregate root marker asks nothing of the type that carries it.</summary>
public class AggregateRootMarkerTests
{
    private sealed record Ticket(string Code, bool Redeemed) : IAggregateRoot;

    [Fact]
    public void Should_BeFoundAsAnAggregateRoot_When_TheTypeAddsNoMemberForIt()
    {
        Assert.IsAssignableFrom<IAggregateRoot>(new Ticket("A1", false));
    }

    [Fact]
    public void Should_KeepValueEquality_When_ARecordCarriesTheMarker()
    {
        IAggregateRoot ticket = new Ticket("A1", false);

        Assert.Equal(new Ticket("A1", false), ticket);
        Assert.NotEqual(new Ticket("A1", true), ticket);
    }
}
