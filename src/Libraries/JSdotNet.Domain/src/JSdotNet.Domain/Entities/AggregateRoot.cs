namespace JSdotNet.Domain.Entities;

/// <summary>
/// The base of an aggregate root: an entity that keeps the concurrency token it was
/// read at and the domain events its behaviour raises until they are dequeued.
/// </summary>
/// <typeparam name="TId">The identity's type.</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>, IVersionedAggregateRoot
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Creates the aggregate with its identity, at version zero and with no events.</summary>
    /// <param name="id">The identity.</param>
    protected AggregateRoot(TId id)
        : base(id)
    {
        DomainEvents = _domainEvents.AsReadOnly();
    }

    /// <inheritdoc />
    /// <remarks>
    /// Persistence sets it when it reads the aggregate — through the subclass's own
    /// rehydration constructor or an ORM's concurrency-token mapping — and checks it on
    /// save; behaviour never moves it.
    /// </remarks>
    public uint Version { get; protected set; }

    /// <inheritdoc />
    public IReadOnlyList<IDomainEvent> DomainEvents { get; }

    /// <inheritdoc />
    /// <remarks>Returns this instance, emptied; the events handed over are a copy.</remarks>
    public (IReadOnlyList<IDomainEvent> Events, IVersionedAggregateRoot Cleared) DequeueEvents()
    {
        IDomainEvent[] events = [.. _domainEvents];
        _domainEvents.Clear();
        return (events, this);
    }

    /// <summary>Records a domain event the behaviour just caused, for dispatch after the save.</summary>
    /// <param name="domainEvent">The event.</param>
    protected void Raise(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }
}
