using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Domain.Analyzers;

/// <summary>
/// JSDOM003: code of an entity or aggregate throws nothing but <see cref="ArgumentException"/>
/// and its subtypes. A rethrow (<c>throw;</c>) passes on what it caught and is not reported;
/// neither is a throw helper's call, such as <c>ArgumentNullException.ThrowIfNull</c>. An
/// <c>Entity&lt;TId&gt;</c>, <c>AggregateRoot&lt;TId&gt;</c> or <c>ImmutableAggregateRoot&lt;TSelf, TId&gt;</c>
/// subtype is held to it, and so is every type nested in one.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ThrowAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptors.NonArgumentThrow];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (DomainSymbols.From(start.Compilation) is not { } domain
                || start.Compilation.GetTypeByMetadataName("System.ArgumentException") is not { } argumentException)
            {
                return;
            }

            start.RegisterOperationAction(
                operation => Analyze(operation, domain, argumentException),
                OperationKind.Throw);
        });
    }

    private static void Analyze(OperationAnalysisContext context, DomainSymbols domain, INamedTypeSymbol argumentException)
    {
        var thrown = ((IThrowOperation)context.Operation).Exception;

        // The entity itself, or the entity a nested type sits in.
        var type = context.ContainingSymbol.ContainingType;
        while (type is not null && !domain.IsDomainEntity(type) && !domain.IsImmutableAggregate(type))
        {
            type = type.ContainingType;
        }

        if (thrown is null || type is null)
        {
            return;
        }

        // The exception's own type, not the type it was converted to for the throw.
        var exceptionType = (thrown is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : thrown).Type;
        if (exceptionType is not null && DerivesFrom(exceptionType, argumentException))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Descriptors.NonArgumentThrow,
            context.Operation.Syntax.GetLocation(),
            type.Name,
            exceptionType?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) ?? "an exception"));
    }

    private static bool DerivesFrom(ITypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
