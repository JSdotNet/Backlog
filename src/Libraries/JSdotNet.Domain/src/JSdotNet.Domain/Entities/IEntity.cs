namespace JSdotNet.Domain.Entities;

/// <summary>An object with an identity that outlives any change to its other state.</summary>
/// <typeparam name="TId">The identity's type.</typeparam>
public interface IEntity<out TId>
    where TId : notnull
{
    /// <summary>The identity; two entities of the same type with the same id are the same entity.</summary>
    TId Id { get; }
}
