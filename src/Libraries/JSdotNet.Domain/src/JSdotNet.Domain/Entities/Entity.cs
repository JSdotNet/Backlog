namespace JSdotNet.Domain.Entities;

/// <summary>
/// The base of an entity: equal to another exactly when both are the same runtime
/// type and carry the same <see cref="Id"/>, whatever their other state.
/// </summary>
/// <typeparam name="TId">The identity's type.</typeparam>
public abstract class Entity<TId> : IEntity<TId>, IEquatable<Entity<TId>>
    where TId : notnull
{
    /// <summary>Creates the entity with its identity.</summary>
    /// <param name="id">The identity.</param>
    protected Entity(TId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
    }

    /// <inheritdoc />
    public TId Id { get; protected init; }

    /// <summary>Whether two entities are the same entity: same type, same id.</summary>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) =>
        left is null ? right is null : left.Equals(right);

    /// <summary>Whether two entities are different entities.</summary>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(Entity<TId>? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Entity<TId>);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
