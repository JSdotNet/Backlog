using JSdotNet.Domain.Entities;

namespace JSdotNet.Domain.UnitTests.Entities;

/// <summary>An entity is equal to another exactly when both are the same type with the same id.</summary>
public class EntityTests
{
    private sealed class Book(Guid id, string title) : Entity<Guid>(id)
    {
        public string Title { get; } = title;
    }

    private sealed class Shelf(Guid id) : Entity<Guid>(id);

    private sealed class Library(Guid id) : AggregateRoot<Guid>(id);

    private sealed record Loan(Guid Id, string Reader) : IEntity<Guid>;

    private static readonly Guid SomeId = Guid.Parse("6c1f6f0e-0a52-4f7e-9d61-6a1b3b0d7a11");

    [Fact]
    public void Should_KeepTheId_When_Created()
    {
        Assert.Equal(SomeId, new Book(SomeId, "Domain").Id);
    }

    [Fact]
    public void Should_BeEqual_When_TheTypeAndIdMatch()
    {
        var one = new Book(SomeId, "Domain");
        var other = new Book(SomeId, "Renamed");

        Assert.True(one.Equals(other));
        Assert.True(one.Equals((object)other));
        Assert.True(one == other);
        Assert.False(one != other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
    }

    [Fact]
    public void Should_NotBeEqual_When_TheIdsDiffer()
    {
        var one = new Book(SomeId, "Domain");
        var other = new Book(Guid.NewGuid(), "Domain");

        Assert.False(one.Equals(other));
        Assert.True(one != other);
    }

    [Fact]
    public void Should_NotBeEqual_When_TheTypesDiffer()
    {
        Entity<Guid> book = new Book(SomeId, "Domain");
        Entity<Guid> shelf = new Shelf(SomeId);

        Assert.False(book.Equals(shelf));
        Assert.False(book == shelf);
    }

    [Fact]
    public void Should_NotBeEqual_When_ComparedWithNull()
    {
        var book = new Book(SomeId, "Domain");

        Assert.False(book.Equals(null));
        Assert.False(book == null);
        Assert.False(null == book);
        Assert.True((Book?)null == null);
    }

    [Fact]
    public void Should_Throw_When_CreatedWithANullId()
    {
        Assert.Throws<ArgumentNullException>(() => new Named(null!));
    }

    [Fact]
    public void Should_BeFoundWithoutItsIdType_When_DerivedFromEntity()
    {
        AssertFoundWithItsIdUnchanged(new Book(SomeId, "Domain"));
    }

    [Fact]
    public void Should_BeFoundWithoutItsIdType_When_DerivedFromAggregateRoot()
    {
        AssertFoundWithItsIdUnchanged(new Library(SomeId));
    }

    [Fact]
    public void Should_BeFoundWithoutItsIdType_When_OnlyTheTypedInterfaceIsImplemented()
    {
        AssertFoundWithItsIdUnchanged(new Loan(SomeId, "Ada"));
    }

    private static void AssertFoundWithItsIdUnchanged(object candidate)
    {
        var found = Assert.IsAssignableFrom<IEntity>(candidate);

        Assert.Equal(SomeId, Assert.IsAssignableFrom<IEntity<Guid>>(found).Id);
    }

    private sealed class Named(string id) : Entity<string>(id);
}
