using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers;

/// <summary>The diagnostics the JSdotNet.Domain analyzers report (local ADR 0079).</summary>
internal static class Descriptors
{
    private const string Category = "Design";

    /// <summary>JSDOM001, on a rule id that is not <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case.</summary>
    public static readonly DiagnosticDescriptor MalformedRuleId = new(
        id: "JSDOM001",
        title: "A rule id is <context>.<aggregate>.<rule> in kebab case, and unique",
        messageFormat: "'{0}' is not a rule id: write <context>.<aggregate>.<rule>, each part kebab case, as work.task.status-lifecycle",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A rule id is the key a devbook chapter, the rule and its proving test share, and the code of the error the rule returns. It names the bounded context, the aggregate and the rule, each in kebab case.");

    /// <summary>JSDOM001, on every rule whose id another rule in the compilation also uses.</summary>
    public static readonly DiagnosticDescriptor DuplicateRuleId = new(
        id: "JSDOM001",
        title: "A rule id is <context>.<aggregate>.<rule> in kebab case, and unique",
        messageFormat: "The rule id '{0}' is declared {1} times in this compilation; give each rule its own id",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Two rules with one id cannot be told apart by an error code, a chapter or a proving test.",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>JSDOM002, on a public method of an entity or aggregate that changes its state and returns <c>void</c>.</summary>
    public static readonly DiagnosticDescriptor VoidStateChange = new(
        id: "JSDOM002",
        title: "An entity's state change returns a Result",
        messageFormat: "'{0}' changes the state of '{1}' and returns void; return Result or Result<T> so a broken rule reaches the caller",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Every state change of an entity or aggregate is a method named for the business intent that checks its rules and returns a Result whose error is coded by the rule id.");

    /// <summary>JSDOM003, on a throw in an entity or aggregate of anything but an argument guard.</summary>
    public static readonly DiagnosticDescriptor NonArgumentThrow = new(
        id: "JSDOM003",
        title: "An entity throws only argument guards",
        messageFormat: "'{0}' throws {1}; return an Error from a named rule instead, and keep throwing for ArgumentException and its subtypes only",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A broken rule comes back as a Result coded by the rule id, which a form or an endpoint can map. An exception stays for an argument no caller should have passed.");
}
