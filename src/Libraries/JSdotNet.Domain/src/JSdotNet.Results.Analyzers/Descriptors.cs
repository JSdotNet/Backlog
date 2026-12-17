using Microsoft.CodeAnalysis;

namespace JSdotNet.Results.Analyzers;

/// <summary>The diagnostics the JSdotNet.Results analyzers report (local ADR 0079).</summary>
internal static class Descriptors
{
    private const string Category = "Design";

    /// <summary>JSRES001, on a cast of a result's <c>Value</c> to the case it is taken to hold.</summary>
    public static readonly DiagnosticDescriptor PayloadCast = new(
        id: "JSRES001",
        title: "A result's payload is never cast out of its Value",
        messageFormat: "This casts the Value of a '{0}' to '{1}', which throws when the result holds another case; read it with a switch expression over its cases",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A result's Value is the case it holds, typed object?, so a cast compiles whatever the result holds and throws when it guessed wrong. A switch expression over the cases is checked by the compiler (CS8509).");

    /// <summary>JSRES002, on a <c>switch</c> statement whose labels name the cases of a result.</summary>
    public static readonly DiagnosticDescriptor SwitchStatement = new(
        id: "JSRES002",
        title: "A result is read with a switch expression, not a switch statement",
        messageFormat: "This switch statement matches the cases of a '{0}', which the compiler does not check for a missing case; use a switch expression, with a local function per arm when an arm runs several statements",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A switch expression over a result that misses a case is CS8509; a switch statement compiles without that check, so a case added to the union would pass it unnoticed.");
}
