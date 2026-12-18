using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Results.Analyzers;

/// <summary>
/// JSRES002: no <c>switch</c> statement over a <c>Result</c> or <c>Result&lt;T&gt;</c>, or over its
/// <c>Value</c>, has a label that names <c>Ok</c>, <c>Ok&lt;T&gt;</c>, <c>Failure</c> or <c>Error</c>.
/// A switch is reported once, at its head. Generated code is held to it too, because the
/// <c>@code</c> of a <c>.razor</c> file reaches the compiler as generated code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SwitchStatementAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptors.SwitchStatement];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (ResultSymbols.From(start.Compilation) is { } symbols)
            {
                start.RegisterOperationAction(operation => Analyze(operation, symbols), OperationKind.Switch);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context, ResultSymbols symbols)
    {
        var statement = (ISwitchOperation)context.Operation;
        if (symbols.ResultReadBy(statement.Value) is not { } result
            || !statement.Cases.SelectMany(section => section.Clauses).Any(clause => NamesAPayload(clause, symbols)))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Descriptors.SwitchStatement,
            HeadOf(statement.Syntax),
            result.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    private static bool NamesAPayload(ICaseClauseOperation clause, ResultSymbols symbols) =>
        clause is IPatternCaseClauseOperation { Pattern: var pattern }
        && pattern.DescendantsAndSelf().Any(operation => operation switch
        {
            ITypePatternOperation type => symbols.IsPayload(type.MatchedType),
            IDeclarationPatternOperation declaration => symbols.IsPayload(declaration.MatchedType),
            IRecursivePatternOperation recursive => symbols.IsPayload(recursive.MatchedType),
            _ => false,
        });

    /// <summary>The <c>switch (…)</c> of the statement, without its sections.</summary>
    private static Location HeadOf(SyntaxNode syntax) => syntax is SwitchStatementSyntax { OpenBraceToken: var brace } statement
        ? Location.Create(
            statement.SyntaxTree,
            Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(statement.SwitchKeyword.SpanStart, brace.GetPreviousToken().Span.End))
        : syntax.GetLocation();
}
