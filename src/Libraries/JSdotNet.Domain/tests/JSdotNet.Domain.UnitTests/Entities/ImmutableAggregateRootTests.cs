using JSdotNet.Domain.Entities;

namespace JSdotNet.Domain.UnitTests.Entities;

/// <summary>
/// An immutable aggregate root raises and hands over its events on copies, and is the same
/// aggregate as another version of itself.
/// </summary>
public class ImmutableAggregateRootTests
{
    private sealed record Renamed(string Title) : IDomainEvent;

    private sealed record Book : ImmutableAggregateRoot<Book, Guid>
    {
        public Book(Guid id, string title)
        {
            Id = id;
            Title = title;
        }

        public override Guid Id { get; }

        public string Title { get; private init; }

        public Book Rename(string title) => (this with { Title = title }).Raise(new Renamed(title));

        public Book RaiseNothing() => Raise(null!);

        public Book ReadAt(uint version) => this with { Version = version };

        public bool Equals(Book? other) => base.Equals(other);

        public override int GetHashCode() => base.GetHashCode();
    }

    private sealed record Shelf : ImmutableAggregateRoot<Shelf, Guid>
    {
        public Shelf(Guid id) => Id = id;

        public override Guid Id { get; }

        public Shelf ReadAt(uint version) => this with { Version = version };

        public Shelf Relabel(string label) => Raise(new Renamed(label));
    }

    [Fact]
    public void Should_StartAtVersionZeroWithNoEvents_When_Created()
    {
        var book = new Book(Guid.NewGuid(), "Draft");

        Assert.Equal(0u, book.Version);
        Assert.Empty(book.PendingEvents);
    }

    [Fact]
    public void Should_LeaveTheReceiverUnchanged_When_Raising()
    {
        var book = new Book(Guid.NewGuid(), "Draft");

        var renamed = book.Rename("First");

        Assert.Empty(book.PendingEvents);
        Assert.Equal("Draft", book.Title);
        Assert.Equal([new Renamed("First")], renamed.PendingEvents);
        Assert.Equal("First", renamed.Title);
    }

    [Fact]
    public void Should_CarryTheEarlierEventsInOrder_When_RaisingOnACopy()
    {
        var book = new Book(Guid.NewGuid(), "Draft");

        var renamed = book.Rename("First").Rename("Second");

        Assert.Equal([new Renamed("First"), new Renamed("Second")], renamed.PendingEvents);
    }

    [Fact]
    public void Should_Throw_When_RaisingNoEvent()
    {
        Assert.Throws<ArgumentNullException>(() => new Book(Guid.NewGuid(), "Draft").RaiseNothing());
    }

    [Fact]
    public void Should_HandOverTheEventsAndACopyWithNone_When_Dequeued()
    {
        var book = new Book(Guid.NewGuid(), "Draft").Rename("First").Rename("Second");

        var (events, cleared) = book.DequeueEvents();

        Assert.Equal([new Renamed("First"), new Renamed("Second")], events);
        Assert.Empty(cleared.PendingEvents);
        Assert.Equal([new Renamed("First"), new Renamed("Second")], book.PendingEvents);
        Assert.Equal("Second", cleared.Title);
        Assert.Equal(book.Id, cleared.Id);
    }

    [Fact]
    public void Should_HandOverTheSameThroughTheInterface_When_DequeuedAsAVersionedAggregateRoot()
    {
        IVersionedAggregateRoot book = new Book(Guid.NewGuid(), "Draft").Rename("First");

        var (events, cleared) = book.DequeueEvents();

        Assert.Equal([new Renamed("First")], events);
        Assert.Empty(cleared.DomainEvents);
        Assert.IsType<Book>(cleared);
    }

    [Fact]
    public void Should_ExposeThePendingEvents_When_ReadAsAVersionedAggregateRoot()
    {
        var book = new Book(Guid.NewGuid(), "Draft").Rename("First");

        Assert.Equal(book.PendingEvents, ((IVersionedAggregateRoot)book).DomainEvents);
    }

    [Fact]
    public void Should_KeepTheVersion_When_TheStoreSetsIt()
    {
        var book = new Book(Guid.NewGuid(), "Draft").ReadAt(7);

        Assert.Equal(7u, ((IVersionedAggregateRoot)book).Version);
        Assert.Equal(7u, book.Rename("First").Version);
    }

    [Fact]
    public void Should_BeTheSameAggregate_When_OnlyTheIdMatches()
    {
        var id = Guid.NewGuid();
        var read = new Book(id, "Draft").ReadAt(3);
        var changed = new Book(id, "Other").ReadAt(4).Rename("Final");

        Assert.Equal(read, changed);
        Assert.True(read == changed);
        Assert.Equal(read.GetHashCode(), changed.GetHashCode());
        Assert.True(((object)read).Equals(changed));
    }

    [Fact]
    public void Should_BeTheSameAggregate_When_OnlyVersionAndEventsDiffer()
    {
        var id = Guid.NewGuid();
        var shelf = new Shelf(id);
        var later = shelf.ReadAt(9).Relabel("Fiction");

        Assert.Equal(shelf, later);
        Assert.Equal(shelf.GetHashCode(), later.GetHashCode());
    }

    [Fact]
    public void Should_BeDifferentAggregates_When_TheIdsDiffer()
    {
        Assert.NotEqual(new Book(Guid.NewGuid(), "Draft"), new Book(Guid.NewGuid(), "Draft"));
    }

    [Fact]
    public void Should_BeDifferentAggregates_When_TheTypesDiffer()
    {
        var id = Guid.NewGuid();

        Assert.False(((object)new Book(id, "Draft")).Equals(new Shelf(id)));
        Assert.False(((object)new Shelf(id)).Equals(new Book(id, "Draft")));
    }

    [Fact]
    public void Should_NotEqualNothing_When_ComparedWithNull()
    {
        Assert.False(new Book(Guid.NewGuid(), "Draft").Equals(null));
    }
}
