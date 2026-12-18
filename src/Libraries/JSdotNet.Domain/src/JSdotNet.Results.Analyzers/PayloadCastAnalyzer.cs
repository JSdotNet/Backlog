using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Results.Analyzers;

/// <summary>
/// JSRES001: the <c>Value</c> of a <c>Result</c> or <c>Result&lt;T&gt;</c>, typed <c>object?</c>, is
/// never cast to <c>Ok</c>, <c>Ok&lt;T&gt;</c>, <c>Failure</c> or <c>Error</c>. An <c>as</c> answers
/// null rather than throwing and is not reported. Generated code is held to it too, because the
/// <c>@code</c> of a <c>.razor</c> file reaches the compiler as generated code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PayloadCastAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptors.PayloadCast];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (ResultSymbols.From(start.Compilation) is { } symbols)
            {
                start.RegisterOperationAction(operation => Analyze(operation, symbols), OperationKind.Conversion);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context, ResultSymbols symbols)
    {
        var conversion = (IConversionOperation)context.Operation;
        if (conversion.IsImplicit
            || conversion.IsTryCast
            || !symbols.IsPayload(conversion.Type)
            || symbols.ResultWhoseValueIsRead(conversion.Operand) is not { } result)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Descriptors.PayloadCast,
            conversion.Syntax.GetLocation(),
            result.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
            conversion.Type!.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }
}
