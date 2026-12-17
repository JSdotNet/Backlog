namespace JSdotNet.Domain.Entities;

/// <summary>The marker of an entity, so one can be found without naming its identity's type.</summary>
/// <remarks>An entity implements <see cref="IEntity{TId}"/>, which carries the identity, or derives from <see cref="Entity{TId}"/>.</remarks>
public interface IEntity;

/// <summary>An object with an identity that outlives any change to its other state.</summary>
/// <typeparam name="TId">The identity's type.</typeparam>
public interface IEntity<out TId> : IEntity
    where TId : notnull
{
    /// <summary>The identity; two entities of the same type with the same id are the same entity.</summary>
    TId Id { get; }
}
