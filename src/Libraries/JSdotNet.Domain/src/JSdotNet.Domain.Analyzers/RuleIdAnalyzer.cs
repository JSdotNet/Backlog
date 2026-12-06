using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Domain.Analyzers;

/// <summary>
/// JSDOM001: every id passed as a constant to <c>Rule.Guard</c> or <c>Rule.Effect</c> is
/// <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case, and no two rules in a
/// compilation share one. An id that is not a constant is left to the check the rule makes
/// when it is constructed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RuleIdAnalyzer : DiagnosticAnalyzer
{
    // The shape JSdotNet.Domain.Rules.RuleId validates at construction; the two move together.
    private static readonly Regex Shape = new(
        @"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?:\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*){2}\z",
        RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        [Descriptors.MalformedRuleId, Descriptors.DuplicateRuleId];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName("JSdotNet.Domain.Rules.Rule") is not { } rule)
            {
                return;
            }

            var declared = new ConcurrentQueue<(string Id, Location Location)>();

            start.RegisterOperationAction(
                operation => Collect(operation, rule, declared),
                OperationKind.Invocation);

            start.RegisterCompilationEndAction(end => ReportDuplicates(end, declared));
        });
    }

    private static void Collect(OperationAnalysisContext context, INamedTypeSymbol rule, ConcurrentQueue<(string, Location)> declared)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (!SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, rule)
            || invocation.TargetMethod.Name is not ("Guard" or "Effect"))
        {
            return;
        }

        var argument = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Name == "id");
        if (argument?.Value.ConstantValue is not { HasValue: true, Value: string id })
        {
            return;
        }

        var location = argument.Value.Syntax.GetLocation();
        if (!Shape.IsMatch(id))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.MalformedRuleId, location, id));
            return;
        }

        declared.Enqueue((id, location));
    }

    private static void ReportDuplicates(CompilationAnalysisContext context, ConcurrentQueue<(string Id, Location Location)> declared)
    {
        foreach (var group in declared.GroupBy(d => d.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            var count = group.Count();
            foreach (var (id, location) in group)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.DuplicateRuleId, location, id, count));
            }
        }
    }
}
