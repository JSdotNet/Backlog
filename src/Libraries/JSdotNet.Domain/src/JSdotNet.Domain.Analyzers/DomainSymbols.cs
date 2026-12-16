using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers;

/// <summary>The JSdotNet.Domain types the entity analyzers look for, resolved once per compilation.</summary>
internal sealed class DomainSymbols
{
    private DomainSymbols(INamedTypeSymbol entity, INamedTypeSymbol? immutableAggregateRoot)
    {
        Entity = entity;
        ImmutableAggregateRoot = immutableAggregateRoot;
    }

    /// <summary><c>JSdotNet.Domain.Entities.Entity&lt;TId&gt;</c>, which <c>AggregateRoot&lt;TId&gt;</c> derives from.</summary>
    public INamedTypeSymbol Entity { get; }

    /// <summary>
    /// <c>JSdotNet.Domain.Entities.ImmutableAggregateRoot&lt;TSelf, TId&gt;</c>, or null when the
    /// referenced JSdotNet.Domain predates it.
    /// </summary>
    public INamedTypeSymbol? ImmutableAggregateRoot { get; }

    /// <summary>The domain types, or null when the compilation does not reference JSdotNet.Domain.</summary>
    public static DomainSymbols? From(Compilation compilation) =>
        compilation.GetTypeByMetadataName("JSdotNet.Domain.Entities.Entity`1") is { } entity
            ? new DomainSymbols(entity, compilation.GetTypeByMetadataName("JSdotNet.Domain.Entities.ImmutableAggregateRoot`2"))
            : null;

    /// <summary>
    /// Whether <paramref name="type"/> is an entity or aggregate of the application: it derives
    /// from <c>Entity&lt;TId&gt;</c>, directly or through <c>AggregateRoot&lt;TId&gt;</c> or a base
    /// of its own. The package's own bases are not.
    /// </summary>
    public bool IsDomainEntity(INamedTypeSymbol? type) =>
        type is { TypeKind: TypeKind.Class } && IsOfTheApplication(type) && DerivesFrom(type, Entity);

    /// <summary>
    /// Whether <paramref name="type"/> is an immutable aggregate of the application: a record
    /// deriving from <c>ImmutableAggregateRoot&lt;TSelf, TId&gt;</c>, directly or through a base of
    /// its own. The package's own base is not.
    /// </summary>
    public bool IsImmutableAggregate(INamedTypeSymbol? type) =>
        type is { TypeKind: TypeKind.Class }
        && ImmutableAggregateRoot is not null
        && IsOfTheApplication(type)
        && DerivesFrom(type, ImmutableAggregateRoot);

    /// <summary>
    /// Whether <paramref name="type"/> is held immutable: an immutable aggregate, or a record
    /// declared inside one, at any depth.
    /// </summary>
    public bool IsHeldImmutable(INamedTypeSymbol type)
    {
        if (IsImmutableAggregate(type))
        {
            return true;
        }

        if (!type.IsRecord)
        {
            return false;
        }

        for (var container = type.ContainingType; container is not null; container = container.ContainingType)
        {
            if (IsImmutableAggregate(container))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsOfTheApplication(INamedTypeSymbol type) =>
        !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, Entity.ContainingAssembly);

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseDefinition)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseDefinition))
            {
                return true;
            }
        }

        return false;
    }
}
