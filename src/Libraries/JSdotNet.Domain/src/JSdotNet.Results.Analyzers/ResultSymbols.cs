using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Results.Analyzers;

/// <summary>The JSdotNet.Results types the analyzers look for, resolved once per compilation.</summary>
internal sealed class ResultSymbols
{
    private readonly ImmutableArray<INamedTypeSymbol> _results;
    private readonly ImmutableArray<INamedTypeSymbol> _payloads;

    private ResultSymbols(ImmutableArray<INamedTypeSymbol> results, ImmutableArray<INamedTypeSymbol> payloads)
    {
        _results = results;
        _payloads = payloads;
    }

    /// <summary>The result types, or null when the compilation does not reference JSdotNet.Results.</summary>
    public static ResultSymbols? From(Compilation compilation)
    {
        var results = Resolve(compilation, "JSdotNet.Results.Result", "JSdotNet.Results.Result`1");

        // Error is no case, but reading one straight out of a result is the same guess.
        return results.IsEmpty
            ? null
            : new ResultSymbols(results, Resolve(
                compilation,
                "JSdotNet.Results.Ok",
                "JSdotNet.Results.Ok`1",
                "JSdotNet.Results.Failure",
                "JSdotNet.Results.Error"));
    }

    /// <summary>Whether <paramref name="type"/> is <c>Ok</c>, <c>Ok&lt;T&gt;</c>, <c>Failure</c> or <c>Error</c>.</summary>
    public bool IsPayload(ITypeSymbol? type) => Contains(_payloads, type);

    /// <summary>
    /// The result whose <c>Value</c> <paramref name="operation"/> reads, or null when it reads
    /// anything else, as the <c>Value</c> of an <c>Ok&lt;T&gt;</c>. It follows no local: a
    /// <c>Value</c> kept in a variable first is not recognised.
    /// </summary>
    public ITypeSymbol? ResultWhoseValueIsRead(IOperation operation) => Unwrap(operation) switch
    {
        IConditionalAccessOperation access => ResultWhoseValueIsRead(access.WhenNotNull),
        IPropertyReferenceOperation { Property: { Name: "Value", ContainingType: var type } } when Contains(_results, type) => type,
        _ => null,
    };

    /// <summary>The result <paramref name="operation"/> answers, itself or through its <c>Value</c>, or null when it answers neither.</summary>
    public ITypeSymbol? ResultReadBy(IOperation operation)
    {
        var type = Unwrap(operation).Type;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return Contains(_results, type) ? type : ResultWhoseValueIsRead(operation);
    }

    private static IOperation Unwrap(IOperation operation)
    {
        while (true)
        {
            switch (operation)
            {
                case IConversionOperation conversion when conversion.IsImplicit || conversion.Type?.SpecialType == SpecialType.System_Object:
                    operation = conversion.Operand;
                    break;
                case IParenthesizedOperation parenthesized:
                    operation = parenthesized.Operand;
                    break;
                default:
                    return operation;
            }
        }
    }

    private static ImmutableArray<INamedTypeSymbol> Resolve(Compilation compilation, params string[] names)
    {
        var found = ImmutableArray.CreateBuilder<INamedTypeSymbol>(names.Length);
        foreach (var name in names)
        {
            if (compilation.GetTypeByMetadataName(name) is { } type)
            {
                found.Add(type);
            }
        }

        return found.ToImmutable();
    }

    private static bool Contains(ImmutableArray<INamedTypeSymbol> definitions, ITypeSymbol? type) =>
        type is not null && definitions.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default);
}
