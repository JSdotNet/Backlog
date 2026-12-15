using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace JSdotNet.Domain.Analyzers;

/// <summary>
/// JSDOM004–JSDOM007: an <c>ImmutableAggregateRoot&lt;TSelf, TId&gt;</c> subtype, and every record
/// declared inside one, holds no state that can change in place. It declares no <c>set</c>
/// accessor (JSDOM004), no <c>init</c> accessor a subtype or outside code can reach — public,
/// protected, or either combined with internal (JSDOM005) — no field that is not <c>readonly</c>
/// (JSDOM006), and no instance field or auto-property typed as a mutable collection (JSDOM007);
/// a computed property hands out a copy and holds nothing. A positional parameter of a nested record is that record's sanctioned construction
/// and is not held to JSDOM005; one of the aggregate itself is, since it would let outside code
/// <c>with</c> the aggregate. Mutable <c>AggregateRoot&lt;TId&gt;</c> and <c>Entity&lt;TId&gt;</c>
/// subtypes are not reported.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ImmutabilityAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [
        Descriptors.ImmutableSetter,
        Descriptors.ImmutableOpenInit,
        Descriptors.ImmutableWritableField,
        Descriptors.ImmutableMutableCollection,
    ];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (DomainSymbols.From(start.Compilation) is not { ImmutableAggregateRoot: not null } domain)
            {
                return;
            }

            var collections = ImmutableArray.CreateRange(
                new[]
                {
                    start.Compilation.GetTypeByMetadataName("System.Collections.ICollection"),
                    start.Compilation.GetTypeByMetadataName("System.Collections.Generic.ICollection`1"),
                }
                .OfType<INamedTypeSymbol>());

            start.RegisterSymbolAction(property => AnalyzeProperty(property, domain, collections), SymbolKind.Property);
            start.RegisterSymbolAction(field => AnalyzeField(field, domain, collections), SymbolKind.Field);
        });
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context, DomainSymbols domain, ImmutableArray<INamedTypeSymbol> collections)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsImplicitlyDeclared || !domain.IsHeldImmutable(property.ContainingType))
        {
            return;
        }

        var name = property.IsIndexer ? "this[]" : property.Name;
        if (property.SetMethod is { } setter)
        {
            var location = setter.Locations.FirstOrDefault() ?? property.Locations.FirstOrDefault();
            if (!setter.IsInitOnly)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ImmutableSetter, location, name, property.ContainingType.Name));
            }
            else if (IsReachableFromOutside(setter.DeclaredAccessibility)
                && !(IsPositional(property) && !domain.IsImmutableAggregate(property.ContainingType)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.ImmutableOpenInit,
                    location,
                    name,
                    property.ContainingType.Name,
                    Describe(setter.DeclaredAccessibility)));
            }
        }

        if (!property.IsStatic && HoldsABackingField(property))
        {
            ReportMutableCollection(context, property.Type, property.Locations.FirstOrDefault(), name, collections);
        }
    }

    private static void AnalyzeField(SymbolAnalysisContext context, DomainSymbols domain, ImmutableArray<INamedTypeSymbol> collections)
    {
        var field = (IFieldSymbol)context.Symbol;

        // A property's backing field is the property's, and reported through it.
        if (field.IsImplicitlyDeclared || field.AssociatedSymbol is not null || !domain.IsHeldImmutable(field.ContainingType))
        {
            return;
        }

        if (!field.IsReadOnly && !field.IsConst)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.ImmutableWritableField,
                field.Locations.FirstOrDefault(),
                field.Name,
                field.ContainingType.Name));
        }

        // A static field is no state of the aggregate, as a lookup table it reads.
        if (!field.IsStatic)
        {
            ReportMutableCollection(context, field.Type, field.Locations.FirstOrDefault(), field.Name, collections);
        }
    }

    private static void ReportMutableCollection(
        SymbolAnalysisContext context,
        ITypeSymbol type,
        Location? location,
        string member,
        ImmutableArray<INamedTypeSymbol> collections)
    {
        if (MutableCollectionKind(type, collections) is { } kind)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.ImmutableMutableCollection,
                location,
                member,
                context.Symbol.ContainingType.Name,
                kind));
        }
    }

    // What the type is, worded for the message, when it is a collection that can change in place.
    private static string? MutableCollectionKind(ITypeSymbol type, ImmutableArray<INamedTypeSymbol> collections)
    {
        if (type is IArrayTypeSymbol)
        {
            return "array";
        }

        // A nested type there, such as ImmutableList<T>.Builder, is a mutable builder and not exempt.
        if (type is not INamedTypeSymbol named
            || (named.ContainingType is null && IsImmutableNamespace(named.ContainingNamespace)))
        {
            return null;
        }

        return collections.Contains(named.OriginalDefinition, SymbolEqualityComparer.Default)
            || named.AllInterfaces.Any(candidate => collections.Contains(candidate.OriginalDefinition, SymbolEqualityComparer.Default))
                ? named.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
                : null;
    }

    // System.Collections.Immutable, and System.Collections.Frozen, whose collections never change
    // once built either; both implement ICollection<T> only to throw on its writes.
    private static bool IsImmutableNamespace(INamespaceSymbol? space) =>
        space?.ToDisplayString() is "System.Collections.Immutable" or "System.Collections.Frozen";

    // An auto-property, or one a record's primary constructor declares: one that holds its value.
    private static bool HoldsABackingField(IPropertySymbol property) =>
        property.ContainingType.GetMembers()
            .OfType<IFieldSymbol>()
            .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    private static bool IsReachableFromOutside(Accessibility accessibility) =>
        accessibility is Accessibility.Public
            or Accessibility.Protected
            or Accessibility.ProtectedOrInternal
            or Accessibility.ProtectedAndInternal;

    // A property a record's primary constructor declares, from one of its parameters.
    private static bool IsPositional(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is ParameterSyntax);

    private static string Describe(Accessibility accessibility) =>
        accessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => accessibility.ToString().ToLowerInvariant(),
        };
}
