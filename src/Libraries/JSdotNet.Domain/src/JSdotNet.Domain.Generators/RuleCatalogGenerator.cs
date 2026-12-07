using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace JSdotNet.Domain.Generators;

/// <summary>
/// Writes the <c>RuleCatalog</c> of an assembly: one entry per static field or property
/// initialised by <c>Rule.Guard</c> or <c>Rule.Effect</c> with a constant id, and an assembly
/// attribute that names the catalog, so the proof kit finds every rule without scanning for it.
/// A rule it cannot list is reported, never dropped in silence: the coverage gate would not see it.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RuleCatalogGenerator : IIncrementalGenerator
{
    private const string RuleTypeName = "JSdotNet.Domain.Rules.Rule";
    private const string Category = "JSdotNet.Domain";

    /// <summary>A rule whose id is not a compile-time constant.</summary>
    public static readonly DiagnosticDescriptor IdIsNotConstant = new(
        "JSDOMGEN001",
        "A rule's id must be a constant",
        "The rule {0} is left out of the RuleCatalog: its id is not a compile-time constant",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>A rule held where the catalog cannot point at it.</summary>
    public static readonly DiagnosticDescriptor NotCatalogable = new(
        "JSDOMGEN002",
        "A rule must be a static member of a non-generic type",
        "The rule {0} is left out of the RuleCatalog: declare it as a static field or property of a non-generic type",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>Two rules with one id.</summary>
    public static readonly DiagnosticDescriptor DuplicateId = new(
        "JSDOMGEN003",
        "A rule id is declared once",
        "The rule id '{0}' is declared more than once in this assembly; a proof and a knockout would reach only one of them",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var found = context.SyntaxProvider
            .CreateSyntaxProvider(IsCandidate, Inspect)
            .Where(static item => item is not null)
            .Select(static (item, _) => item!.Value)
            .Collect();

        var assemblyName = context.CompilationProvider.Select(static (compilation, _) => compilation.AssemblyName ?? "Assembly");

        context.RegisterSourceOutput(found.Combine(assemblyName), static (output, source) =>
        {
            var (items, assembly) = source;

            foreach (var problem in items.Where(static item => item.Problem is not null))
            {
                output.ReportDiagnostic(Diagnostic.Create(problem.Problem!, problem.Location, problem.Member));
            }

            var rules = items.Where(static item => item.Problem is null).ToImmutableArray();
            foreach (var duplicate in rules.GroupBy(static rule => rule.Id, StringComparer.Ordinal).Where(static group => group.Count() > 1))
            {
                foreach (var rule in duplicate)
                {
                    output.ReportDiagnostic(Diagnostic.Create(DuplicateId, rule.Location, rule.Id));
                }
            }

            if (!rules.IsEmpty)
            {
                output.AddSource("RuleCatalog.g.cs", SourceText.From(Render(rules, assembly), Encoding.UTF8));
            }
        });
    }

    // An initialiser of a field or property that calls something named Guard or Effect.
    private static bool IsCandidate(SyntaxNode node, CancellationToken cancellationToken) =>
        node is InvocationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax } or PropertyDeclarationSyntax } } invocation
        && MethodName(invocation.Expression) is "Guard" or "Effect";

    private static string? MethodName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => null,
    };

    private static Found? Inspect(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var model = context.SemanticModel;

        if (model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol method
            || method.ContainingType.ToDisplayString() != RuleTypeName)
        {
            return null;
        }

        SyntaxNode declaration = invocation.Parent!.Parent!;
        var member = model.GetDeclaredSymbol(declaration, cancellationToken);
        if (member is null)
        {
            return null;
        }

        var location = invocation.GetLocation();
        var name = $"{member.ContainingType.Name}.{member.Name}";

        if (!member.IsStatic || member.ContainingType.IsGenericType || IsInGenericType(member.ContainingType))
        {
            return Found.Unlisted(NotCatalogable, name, location);
        }

        if (invocation.ArgumentList.Arguments.Count == 0
            || model.GetConstantValue(invocation.ArgumentList.Arguments[0].Expression, cancellationToken) is not { HasValue: true, Value: string id })
        {
            return Found.Unlisted(IdIsNotConstant, name, location);
        }

        var type = member.ContainingType;
        return new Found(
            id,
            IsReachable(type) ? $"typeof({type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})" : null,
            MetadataName(type),
            member.Name,
            location,
            Problem: null);
    }

    private static bool IsInGenericType(INamedTypeSymbol type)
    {
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (outer.IsGenericType)
            {
                return true;
            }
        }

        return false;
    }

    // Whether generated code at namespace level can name the type with typeof.
    private static bool IsReachable(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected
                or Accessibility.ProtectedAndInternal || current.IsFileLocal)
            {
                return false;
            }
        }

        return true;
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            name = outer.MetadataName + "+" + name;
        }

        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + name : name;
    }

    private static string Render(ImmutableArray<Found> rules, string assembly)
    {
        var builder = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .Append("[assembly: global::JSdotNet.Domain.Rules.RuleCatalogAttribute(typeof(global::")
            .Append(Namespace(assembly)).AppendLine(".RuleCatalog))]")
            .AppendLine()
            .Append("namespace ").AppendLine(Namespace(assembly))
            .AppendLine("{")
            .AppendLine("    /// <summary>The rules this assembly declares, written by the JSdotNet.Domain source generator.</summary>")
            .AppendLine("    [global::System.CodeDom.Compiler.GeneratedCode(\"JSdotNet.Domain.Generators\", \"1.0.0\")]")
            .AppendLine("    internal sealed class RuleCatalog : global::JSdotNet.Domain.Rules.IRuleCatalog")
            .AppendLine("    {")
            .AppendLine("        /// <inheritdoc />")
            .AppendLine("        public global::System.Collections.Generic.IReadOnlyList<global::JSdotNet.Domain.Rules.RuleDescriptor> Rules { get; } =")
            .AppendLine("        new global::JSdotNet.Domain.Rules.RuleDescriptor[]")
            .AppendLine("        {");

        foreach (var rule in rules.OrderBy(static rule => rule.Id, StringComparer.Ordinal).ThenBy(static rule => rule.Member, StringComparer.Ordinal))
        {
            var type = rule.TypeOf
                ?? $"global::System.Type.GetType({Literal(rule.MetadataName + ", " + assembly)}, throwOnError: true)!";
            builder.Append("            new global::JSdotNet.Domain.Rules.RuleDescriptor(").Append(Literal(rule.Id)).Append(", ").Append(type).Append(", ")
                .Append(Literal(rule.Member)).AppendLine("),");
        }

        return builder
            .AppendLine("        };")
            .AppendLine("    }")
            .AppendLine("}")
            .ToString();
    }

    // One namespace per assembly, so two assemblies that see each other's internals never
    // declare the same type.
    private static string Namespace(string assembly) =>
        "JSdotNet.Domain.Generated." + string.Join(".", assembly.Split('.').Select(Identifier));

    private static string Identifier(string part)
    {
        var builder = new StringBuilder();
        foreach (var character in part)
        {
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        }

        var identifier = builder.Length == 0 || char.IsDigit(builder[0]) ? "_" + builder : builder.ToString();
        return SyntaxFacts.GetKeywordKind(identifier) == SyntaxKind.None ? identifier : "@" + identifier;
    }

    private static string Literal(string value) =>
        SymbolDisplay.FormatLiteral(value, quote: true);

    // One rule the catalog lists, or, with a Problem, one it cannot.
    private readonly record struct Found(
        string Id,
        string? TypeOf,
        string MetadataName,
        string Member,
        Location Location,
        DiagnosticDescriptor? Problem)
    {
        public static Found Unlisted(DiagnosticDescriptor problem, string member, Location location) =>
            new(string.Empty, null, string.Empty, member, location, problem);
    }
}
