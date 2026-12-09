using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers;

/// <summary>The JSdotNet.Domain types the entity analyzers look for, resolved once per compilation.</summary>
internal sealed class DomainSymbols
{
    private DomainSymbols(INamedTypeSymbol entity) => Entity = entity;

    /// <summary><c>JSdotNet.Domain.Entities.Entity&lt;TId&gt;</c>, which <c>AggregateRoot&lt;TId&gt;</c> derives from.</summary>
    public INamedTypeSymbol Entity { get; }

    /// <summary>The domain types, or null when the compilation does not reference JSdotNet.Domain.</summary>
    public static DomainSymbols? From(Compilation compilation) =>
        compilation.GetTypeByMetadataName("JSdotNet.Domain.Entities.Entity`1") is { } entity
            ? new DomainSymbols(entity)
            : null;

    /// <summary>
    /// Whether <paramref name="type"/> is an entity or aggregate of the application: it derives
    /// from <c>Entity&lt;TId&gt;</c>, directly or through <c>AggregateRoot&lt;TId&gt;</c> or a base
    /// of its own. The package's own bases are not.
    /// </summary>
    public bool IsDomainEntity(INamedTypeSymbol? type)
    {
        if (type is null
            || type.TypeKind != TypeKind.Class
            || SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, Entity.ContainingAssembly))
        {
            return false;
        }

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, Entity))
            {
                return true;
            }
        }

        return false;
    }
}
