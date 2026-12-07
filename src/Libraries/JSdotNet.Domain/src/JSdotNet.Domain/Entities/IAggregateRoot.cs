namespace JSdotNet.Domain.Entities;

/// <summary>
/// The entry point of a consistency boundary: the one object outside code holds and
/// saves, carrying the concurrency token and the domain events its behaviour raised.
/// </summary>
public interface IAggregateRoot
{
    /// <summary>The concurrency token: the version the aggregate was read at.</summary>
    uint Version { get; }

    /// <summary>The domain events raised since they were last cleared, oldest first.</summary>
    IReadOnlyList<object> DomainEvents { get; }

    /// <summary>Forgets the raised events, once they have been dispatched.</summary>
    void ClearDomainEvents();
}
