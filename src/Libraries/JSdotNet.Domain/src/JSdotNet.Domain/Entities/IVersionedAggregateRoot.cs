namespace JSdotNet.Domain.Entities;

/// <summary>
/// An aggregate root that carries the version it was read at and the domain events its behaviour
/// raised, so a repository can check the one and dispatch the other for any aggregate it saves.
/// </summary>
/// <remarks>
/// <see cref="AggregateRoot{TId}"/> and <see cref="ImmutableAggregateRoot{TSelf, TId}"/> implement it.
/// </remarks>
public interface IVersionedAggregateRoot : IAggregateRoot
{
    /// <summary>The concurrency token: the version the aggregate was read at.</summary>
    uint Version { get; }

    /// <summary>The domain events raised since they were last dequeued, oldest first.</summary>
    IReadOnlyList<IDomainEvent> DomainEvents { get; }

    /// <summary>
    /// Hands the raised events to the saving caller, oldest first, together with the aggregate
    /// that no longer holds them.
    /// </summary>
    /// <returns>
    /// The events raised since the last dequeue, and the aggregate cleared of them: the same
    /// instance for a mutable aggregate, a copy for an immutable one.
    /// </returns>
    (IReadOnlyList<IDomainEvent> Events, IVersionedAggregateRoot Cleared) DequeueEvents();
}
