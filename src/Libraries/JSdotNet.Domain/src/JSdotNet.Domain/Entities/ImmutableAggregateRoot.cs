using System.Collections.Immutable;

namespace JSdotNet.Domain.Entities;

/// <summary>
/// The base of an immutable aggregate root: a <see langword="record"/> whose behaviour returns a
/// new version of itself, built with <see langword="with"/>, instead of changing in place.
/// </summary>
/// <remarks>
/// <para>
/// Two versions of one aggregate are the same aggregate: equality is the runtime type and
/// <see cref="Id"/>, never <see cref="Version"/>, <see cref="PendingEvents"/> or other state. A
/// screen deciding whether to refresh compares <see cref="Version"/>, not the aggregates.
/// </para>
/// <para>
/// C# writes a field-by-field <c>Equals</c> and <c>GetHashCode</c> into every record, so a
/// subtype with state of its own declares
/// <c>public bool Equals(TSelf? other) =&gt; base.Equals(other);</c> and
/// <c>public override int GetHashCode() =&gt; base.GetHashCode();</c> to keep equality on the
/// identity.
/// </para>
/// </remarks>
/// <typeparam name="TSelf">The concrete aggregate: the subtype itself.</typeparam>
/// <typeparam name="TId">The identity's type.</typeparam>
public abstract record ImmutableAggregateRoot<TSelf, TId> : IVersionedAggregateRoot
    where TSelf : ImmutableAggregateRoot<TSelf, TId>
    where TId : notnull
{
    /// <summary>The identity, carried unchanged into every version.</summary>
    public abstract TId Id { get; }

    /// <inheritdoc />
    /// <remarks>
    /// Persistence sets it when it reads the aggregate and checks it on save; behaviour never
    /// moves it. It is how two versions of the same aggregate differ to a reader.
    /// </remarks>
    public uint Version { get; protected init; }

    /// <summary>The domain events raised since they were last dequeued, oldest first.</summary>
    public ImmutableArray<IDomainEvent> PendingEvents { get; private init; } = [];

    /// <inheritdoc />
    IReadOnlyList<IDomainEvent> IVersionedAggregateRoot.DomainEvents => PendingEvents;

    /// <summary>
    /// Hands the raised events to the saving caller, oldest first, together with a copy that
    /// holds none. This version keeps its events.
    /// </summary>
    /// <returns>The pending events, and this aggregate's copy without them.</returns>
    public (ImmutableArray<IDomainEvent> Events, TSelf Cleared) DequeueEvents() =>
        (PendingEvents, (TSelf)(this with { PendingEvents = [] }));

    /// <inheritdoc />
    (IReadOnlyList<IDomainEvent> Events, IVersionedAggregateRoot Cleared) IVersionedAggregateRoot.DequeueEvents()
    {
        var (events, cleared) = DequeueEvents();
        return (events, cleared);
    }

    /// <summary>Whether <paramref name="other"/> is the same aggregate: same type, same id.</summary>
    /// <param name="other">The aggregate to compare with.</param>
    /// <returns><see langword="true"/> when both are the same type and carry the same id.</returns>
    public virtual bool Equals(ImmutableAggregateRoot<TSelf, TId>? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (EqualityContract == other.EqualityContract && EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(EqualityContract, Id);

    /// <summary>
    /// Returns a copy of this aggregate with <paramref name="domainEvent"/> appended to its
    /// pending events, for dispatch after the save. This version is left unchanged.
    /// </summary>
    /// <param name="domainEvent">The event the behaviour just caused.</param>
    /// <returns>The copy that carries the event.</returns>
    protected TSelf Raise(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return (TSelf)(this with { PendingEvents = PendingEvents.Add(domainEvent) });
    }
}
