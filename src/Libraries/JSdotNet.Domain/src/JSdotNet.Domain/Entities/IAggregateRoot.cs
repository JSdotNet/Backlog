namespace JSdotNet.Domain.Entities;

/// <summary>
/// The entry point of a consistency boundary: the one object outside code holds and
/// saves, carrying the concurrency token and the domain events its behaviour raised.
/// </summary>
public interface IAggregateRoot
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
    /// instance for a mutable aggregate.
    /// </returns>
    (IReadOnlyList<IDomainEvent> Events, IAggregateRoot Cleared) DequeueEvents();
}
