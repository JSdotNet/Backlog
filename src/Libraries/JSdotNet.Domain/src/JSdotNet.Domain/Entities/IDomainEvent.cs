namespace JSdotNet.Domain.Entities;

/// <summary>
/// The marker every domain event implements: a fact an aggregate's behaviour caused, raised
/// with <see cref="AggregateRoot{TId}.Raise(IDomainEvent)"/> or
/// <see cref="ImmutableAggregateRoot{TSelf, TId}.Raise(IDomainEvent)"/> and handed to the saving
/// caller through <see cref="IVersionedAggregateRoot.DequeueEvents"/>.
/// </summary>
public interface IDomainEvent;
