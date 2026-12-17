namespace JSdotNet.Domain.Entities;

/// <summary>
/// The marker of an aggregate root: the entry point of a consistency boundary, and the one object
/// outside code holds and saves.
/// </summary>
/// <remarks>
/// It asks for no member. An aggregate that needs a concurrency token and domain events derives
/// from <see cref="AggregateRoot{TId}"/> or <see cref="ImmutableAggregateRoot{TSelf, TId}"/>, which
/// carry both through <see cref="IVersionedAggregateRoot"/>.
/// </remarks>
public interface IAggregateRoot;
