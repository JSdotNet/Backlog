namespace Backlog.SharedKernel.Domain;

/// <summary>
/// Marks the root of an aggregate: a type a context's <c>domain.md</c> names in a chapter typed
/// <c>aggregate</c>. It carries no members and changes no behaviour; it lets the code model
/// read which type is which without guessing from names.
/// </summary>
/// <remarks>
/// The last of the kernel's domain markers. The aggregates that carry it hold no version and
/// raise no events, so JSdotNet.Domain's <c>IAggregateRoot</c> does not fit them yet; they move
/// onto the package's types when JSdotNet.Domain moves to app-defaults (local ADR 0079), and this
/// marker goes then.
/// </remarks>
public interface IAggregateRoot;
