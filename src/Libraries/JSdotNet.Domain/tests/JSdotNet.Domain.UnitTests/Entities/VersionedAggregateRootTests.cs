using JSdotNet.Domain.Entities;

namespace JSdotNet.Domain.UnitTests.Entities;

/// <summary>
/// The caller that saves an aggregate reads its version and takes its events through one interface,
/// whichever base the aggregate derives from.
/// </summary>
public class VersionedAggregateRootTests
{
    private sealed record Renamed(string Title) : IDomainEvent;

    private sealed class Book : AggregateRoot<Guid>
    {
        public Book(Guid id, uint version)
            : base(id) => Version = version;

        public void Rename(string title) => Raise(new Renamed(title));
    }

    private sealed record Shelf : ImmutableAggregateRoot<Shelf, Guid>
    {
        public Shelf(Guid id, uint version)
        {
            Id = id;
            Version = version;
        }

        public override Guid Id { get; }

        public Shelf Rename(string title) => Raise(new Renamed(title));
    }

    [Fact]
    public void Should_HandOverVersionAndEvents_When_TheAggregateIsMutable()
    {
        var book = new Book(Guid.NewGuid(), 7);
        book.Rename("First");
        book.Rename("Second");

        AssertSavedAtVersionSevenWithBothEvents(book);
    }

    [Fact]
    public void Should_HandOverVersionAndEvents_When_TheAggregateIsImmutable()
    {
        AssertSavedAtVersionSevenWithBothEvents(new Shelf(Guid.NewGuid(), 7).Rename("First").Rename("Second"));
    }

    private static void AssertSavedAtVersionSevenWithBothEvents(IAggregateRoot saved)
    {
        var aggregate = Assert.IsAssignableFrom<IVersionedAggregateRoot>(saved);
        Assert.Equal(7u, aggregate.Version);
        Assert.Equal([new Renamed("First"), new Renamed("Second")], aggregate.DomainEvents);

        var (events, cleared) = aggregate.DequeueEvents();

        Assert.Equal([new Renamed("First"), new Renamed("Second")], events);
        Assert.Empty(cleared.DomainEvents);
        Assert.Equal(7u, cleared.Version);
    }
}
