namespace Backlog.SharedKernel.Domain;

/// <summary>
/// Marks the root of an aggregate: a type a context's <c>domain.md</c> names in a chapter typed
/// <c>aggregate</c>. It carries no members and changes no behaviour; it lets the code model
/// read which type is which without guessing from names.
/// </summary>
/// <remarks>
/// Not JSdotNet.Domain's <c>IAggregateRoot</c>: the aggregates that carry this hold no version
/// and raise no events, and move onto the package's types with it (local ADR 0079 §1).
/// </remarks>
public interface IAggregateRoot;
