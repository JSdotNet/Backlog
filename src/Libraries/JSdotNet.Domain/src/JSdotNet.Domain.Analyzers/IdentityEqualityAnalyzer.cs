using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace JSdotNet.Domain.Analyzers;

/// <summary>
/// JSDOM008: an <c>ImmutableAggregateRoot&lt;TSelf, TId&gt;</c> subtype that holds state of its own
/// declares <c>Equals</c> over its own type and <c>GetHashCode()</c> itself — handing on to the base,
/// so equality stays on the type and <c>Id</c>. The rule checks that both are declared, not what
/// their bodies compare. C# writes a field-by-field pair into every record that declares neither,
/// and runs it on top of the base's, so without them two versions of one aggregate stop being the
/// same aggregate. State of its own is an instance field the record declares, the backing field
/// of a property, a positional parameter or a field-like event included; the backing field of
/// its <c>Id</c> override is not, since the base compares <c>Id</c> already. A record nested in an
/// aggregate, and a mutable <c>AggregateRoot&lt;TId&gt;</c> or <c>Entity&lt;TId&gt;</c> subtype,
/// are not reported.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IdentityEqualityAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptors.FieldWiseEquality];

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

            start.RegisterSymbolAction(type => Analyze(type, domain), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, DomainSymbols domain)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!type.IsRecord || !domain.IsImmutableAggregate(type) || !HoldsStateOfItsOwn(type))
        {
            return;
        }

        var missing = new List<string>(2);
        var name = type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        if (!DeclaresEquals(type))
        {
            missing.Add($"public bool Equals({name}? other) => base.Equals(other);");
        }

        if (!DeclaresGetHashCode(type))
        {
            missing.Add("public override int GetHashCode() => base.GetHashCode();");
        }

        if (missing.Count > 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.FieldWiseEquality,
                type.Locations.FirstOrDefault(),
                name,
                string.Join(" and ", missing)));
        }
    }

    // An instance field the record itself declares: an explicit one, the backing field of an
    // auto-property or a positional parameter, or a field-like event's. The base already compares
    // Id, so the backing field of the record's own Id override adds nothing to equality.
    private static bool HoldsStateOfItsOwn(INamedTypeSymbol type) =>
        type.GetMembers().Any(member => member switch
        {
            IFieldSymbol field => !field.IsStatic
                && !field.IsConst
                && field.AssociatedSymbol is not IPropertySymbol { Name: "Id", IsOverride: true },
            IEventSymbol { IsStatic: false, IsAbstract: false, AddMethod.IsImplicitlyDeclared: true } => true,
            _ => false,
        });

    private static bool DeclaresEquals(INamedTypeSymbol type) =>
        type.GetMembers("Equals")
            .OfType<IMethodSymbol>()
            .Any(method => !method.IsImplicitlyDeclared
                && !method.IsStatic
                && method.Parameters.Length == 1
                && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type.OriginalDefinition, type.OriginalDefinition));

    private static bool DeclaresGetHashCode(INamedTypeSymbol type) =>
        type.GetMembers("GetHashCode")
            .OfType<IMethodSymbol>()
            .Any(method => !method.IsImplicitlyDeclared && !method.IsStatic && method.Parameters.Length == 0);
}
