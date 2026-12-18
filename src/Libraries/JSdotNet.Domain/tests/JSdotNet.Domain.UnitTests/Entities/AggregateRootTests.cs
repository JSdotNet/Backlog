using JSdotNet.Domain.Entities;

namespace JSdotNet.Domain.UnitTests.Entities;

/// <summary>An aggregate root keeps its concurrency token and the domain events its behaviour raised.</summary>
public class AggregateRootTests
{
    private sealed record Renamed(string Title) : IDomainEvent;

    private sealed class Book(Guid id) : AggregateRoot<Guid>(id)
    {
        public void Rename(string title) => Raise(new Renamed(title));

        public void RaiseNothing() => Raise(null!);

        public void ReadAt(uint version) => Version = version;
    }

    [Fact]
    public void Should_StartAtVersionZeroWithNoEvents_When_Created()
    {
        var book = new Book(Guid.NewGuid());

        Assert.Equal(0u, book.Version);
        Assert.Empty(book.DomainEvents);
    }

    [Fact]
    public void Should_ListTheEventsInOrder_When_Raised()
    {
        var book = new Book(Guid.NewGuid());

        book.Rename("First");
        book.Rename("Second");

        Assert.Equal([new Renamed("First"), new Renamed("Second")], book.DomainEvents);
    }

    [Fact]
    public void Should_HandOverTheEventsInOrderAndEmptyTheList_When_Dequeued()
    {
        var book = new Book(Guid.NewGuid());
        book.Rename("First");
        book.Rename("Second");

        var (events, cleared) = ((IVersionedAggregateRoot)book).DequeueEvents();

        Assert.Equal([new Renamed("First"), new Renamed("Second")], events);
        Assert.Same(book, cleared);
        Assert.Empty(cleared.DomainEvents);
    }

    [Fact]
    public void Should_HandOverNothing_When_DequeuedTwice()
    {
        var book = new Book(Guid.NewGuid());
        book.Rename("First");
        _ = ((IVersionedAggregateRoot)book).DequeueEvents();

        var (events, _) = ((IVersionedAggregateRoot)book).DequeueEvents();

        Assert.Empty(events);
    }

    [Fact]
    public void Should_KeepTheHandedOverEvents_When_RaisingAfterTheDequeue()
    {
        var book = new Book(Guid.NewGuid());
        book.Rename("First");
        var (events, _) = ((IVersionedAggregateRoot)book).DequeueEvents();

        book.Rename("Second");

        Assert.Equal([new Renamed("First")], events);
        Assert.Equal([new Renamed("Second")], book.DomainEvents);
    }

    [Fact]
    public void Should_Throw_When_RaisingNoEvent()
    {
        Assert.Throws<ArgumentNullException>(() => new Book(Guid.NewGuid()).RaiseNothing());
    }

    [Fact]
    public void Should_KeepTheVersion_When_TheStoreSetsIt()
    {
        var book = new Book(Guid.NewGuid());

        book.ReadAt(7);

        Assert.Equal(7u, ((IVersionedAggregateRoot)book).Version);
    }

    [Fact]
    public void Should_RefuseChanges_When_TheEventListIsWrittenFromOutside()
    {
        var events = Assert.IsAssignableFrom<ICollection<IDomainEvent>>(new Book(Guid.NewGuid()).DomainEvents);

        Assert.True(events.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => events.Add(new Renamed("Sneaked")));
    }

    [Fact]
    public void Should_BeEqual_When_TheIdsMatch()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new Book(id), new Book(id));
    }
}
