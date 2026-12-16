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

    /// <summary>JSDOM002, on a new version of an immutable aggregate that is built and thrown away.</summary>
    public static readonly DiagnosticDescriptor DiscardedVersion = new(
        id: "JSDOM002",
        title: "An entity's state change returns a Result",
        messageFormat: "'{0}' builds a new version of '{1}' and throws it away; return it as Result<{1}>, or drop the change",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An immutable aggregate's state change is the new version its behaviour returns. A 'with' copy or a Raise whose result is discarded leaves the aggregate as it was, whatever the method returns.");

    /// <summary>JSDOM003, on a throw in an entity or aggregate of anything but an argument guard.</summary>
    public static readonly DiagnosticDescriptor NonArgumentThrow = new(
        id: "JSDOM003",
        title: "An entity throws only argument guards",
        messageFormat: "'{0}' throws {1}; return an Error from a named rule instead, and keep throwing for ArgumentException and its subtypes only",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A broken rule comes back as a Result coded by the rule id, which a form or an endpoint can map. An exception stays for an argument no caller should have passed.");

    /// <summary>JSDOM004, on a <c>set</c> accessor of an immutable aggregate or a record nested in one.</summary>
    public static readonly DiagnosticDescriptor ImmutableSetter = new(
        id: "JSDOM004",
        title: "An immutable aggregate has no set accessor",
        messageFormat: "'{0}' of '{1}' has a set accessor; declare it get-only or private init and return a new version built with 'with'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An ImmutableAggregateRoot subtype never changes in place: each transition returns a new version. A set accessor, of any accessibility, would let it change.");

    /// <summary>JSDOM005, on a <c>public</c> or <c>protected</c> <c>init</c> accessor.</summary>
    public static readonly DiagnosticDescriptor ImmutableOpenInit = new(
        id: "JSDOM005",
        title: "An immutable aggregate has no public or protected init accessor",
        messageFormat: "'{0}' of '{1}' has a {2} init accessor; make it private init so only the type's own members can use 'with' on it",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An init accessor outside code can reach lets that code build a version of the aggregate with 'with' or an object initializer, past the rules its behaviour checks.");

    /// <summary>JSDOM006, on a field that is not <c>readonly</c>.</summary>
    public static readonly DiagnosticDescriptor ImmutableWritableField = new(
        id: "JSDOM006",
        title: "An immutable aggregate's fields are readonly",
        messageFormat: "The field '{0}' of '{1}' is not readonly; declare it readonly",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A field that is not readonly can be written after construction, so the aggregate would change in place.");

    /// <summary>JSDOM007, on a member typed as a mutable collection.</summary>
    public static readonly DiagnosticDescriptor ImmutableMutableCollection = new(
        id: "JSDOM007",
        title: "An immutable aggregate holds no mutable collection",
        messageFormat: "'{0}' of '{1}' is a {2}, which can change in place; hold an ImmutableArray, an ImmutableList or another System.Collections.Immutable type",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A list, dictionary, set or array the aggregate holds can be changed through any reference to it, so every version sharing it changes together.");

    /// <summary>JSDOM008, on an immutable aggregate with state of its own that leaves record equality field by field.</summary>
    public static readonly DiagnosticDescriptor FieldWiseEquality = new(
        id: "JSDOM008",
        title: "An immutable aggregate is equal by its Id",
        messageFormat: "'{0}' holds state of its own, so C# compares it field by field; declare {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Two versions of one aggregate are the same aggregate. C# writes a field-by-field Equals and GetHashCode into every record that declares neither, on top of the base's comparison of type and Id, so a subtype with state of its own declares both, handing on to the base.");
}
