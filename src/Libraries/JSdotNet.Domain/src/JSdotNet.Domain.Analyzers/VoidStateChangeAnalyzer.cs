using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace JSdotNet.Domain.Analyzers;

/// <summary>
/// JSDOM002: a public instance method of an entity or aggregate that changes its state returns
/// <c>Result</c> or <c>Result&lt;T&gt;</c>, not <c>void</c>. A method changes state when its body —
/// lambdas and local functions included — assigns, increments or deconstructs into a field or
/// property of the instance (or of a member of it), raises a domain event through
/// <c>AggregateRoot&lt;TId&gt;.Raise</c>, applies an <c>Effect</c> to the instance, calls a
/// mutating method (<c>Add</c>, <c>Remove</c>, <c>Clear</c> and the like) on a collection the
/// instance holds, or calls another method of the instance that does. A method that implements
/// an interface member keeps the signature the interface gives it and is not reported.
/// <para>
/// An <c>ImmutableAggregateRoot&lt;TSelf, TId&gt;</c> subtype is held to the same rule. Its state
/// change builds a new version — a <c>with</c> on the instance, or its <c>Raise</c> — and a public
/// method returning <c>Result&lt;TSelf&gt;</c> is the transition the rule expects; one returning
/// <c>void</c> throws the new version away and is reported.
/// </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VoidStateChangeAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> CollectionMutators = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Add", "AddRange", "Insert", "InsertRange", "Remove", "RemoveAt", "RemoveAll", "RemoveRange",
        "RemoveWhere", "Clear", "Push", "Pop", "Enqueue", "Dequeue", "TryAdd", "TryRemove", "TryPop",
        "TryDequeue", "Sort", "Reverse", "UnionWith", "ExceptWith", "IntersectWith", "SymmetricExceptWith");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptors.VoidStateChange];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (DomainSymbols.From(start.Compilation) is not { } domain)
            {
                return;
            }

            var known = new KnownTypes(
                start.Compilation.GetTypeByMetadataName("JSdotNet.Domain.Entities.AggregateRoot`1"),
                domain.ImmutableAggregateRoot,
                start.Compilation.GetTypeByMetadataName("JSdotNet.Domain.Rules.Effect"),
                [.. new[]
                    {
                        start.Compilation.GetTypeByMetadataName("System.Collections.ICollection"),
                        start.Compilation.GetTypeByMetadataName("System.Collections.Generic.ICollection`1"),
                    }
                    .OfType<INamedTypeSymbol>()]);

            start.RegisterSymbolStartAction(
                type =>
                {
                    var symbol = (INamedTypeSymbol)type.Symbol;
                    if (!domain.IsDomainEntity(symbol) && !domain.IsImmutableAggregate(symbol))
                    {
                        return;
                    }

                    // What each method of the type does on its own, gathered block by block and
                    // judged once the whole type has been read, so a call to a method of the
                    // instance counts as the change that method makes.
                    var methods = new ConcurrentDictionary<IMethodSymbol, MethodFacts>(SymbolEqualityComparer.Default);
                    type.RegisterOperationBlockAction(block => Collect(block, known, methods));
                    type.RegisterSymbolEndAction(end => Report(end, methods));
                },
                SymbolKind.NamedType);
        });
    }

    private static void Collect(
        OperationBlockAnalysisContext context,
        KnownTypes known,
        ConcurrentDictionary<IMethodSymbol, MethodFacts> methods)
    {
        if (context.OwningSymbol is not IMethodSymbol method)
        {
            return;
        }

        var changesState = false;
        var calls = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        foreach (var operation in context.OperationBlocks.SelectMany(block => block.DescendantsAndSelf()))
        {
            changesState |= ChangesState(operation, known);
            if (operation is IInvocationOperation { Instance: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } } call)
            {
                calls.Add(call.TargetMethod.OriginalDefinition);
            }
        }

        methods.AddOrUpdate(
            method.OriginalDefinition,
            _ => new MethodFacts(changesState, calls),
            (_, earlier) => new MethodFacts(earlier.ChangesState || changesState, [.. earlier.Calls, .. calls]));
    }

    private static void Report(SymbolAnalysisContext context, ConcurrentDictionary<IMethodSymbol, MethodFacts> methods)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            if (method is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, IsStatic: false, ReturnsVoid: true }
                && method.OverriddenMethod is null
                && !ImplementsAnInterfaceMember(type, method)
                && ChangesState(method, methods, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.VoidStateChange,
                    method.Locations.FirstOrDefault(),
                    method.Name,
                    type.Name));
            }
        }
    }

    private static bool ChangesState(IMethodSymbol method, ConcurrentDictionary<IMethodSymbol, MethodFacts> methods, HashSet<IMethodSymbol> visited) =>
        visited.Add(method)
        && methods.TryGetValue(method, out var facts)
        && (facts.ChangesState || facts.Calls.Any(callee => ChangesState(callee, methods, visited)));

    private static bool ImplementsAnInterfaceMember(INamedTypeSymbol type, IMethodSymbol method) =>
        type.AllInterfaces
            .SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>())
            .Any(member => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), method));

    private static bool ChangesState(IOperation operation, KnownTypes known) =>
        operation switch
        {
            IDeconstructionAssignmentOperation deconstruction => AnyInstanceMember(deconstruction.Target),
            IAssignmentOperation assignment => IsInstanceMember(assignment.Target),
            IIncrementOrDecrementOperation step => IsInstanceMember(step.Target),
            // A new version of an immutable aggregate: this with { ... }.
            IWithOperation copy => IsTheInstance(copy.Operand),
            IInvocationOperation invocation =>
                RaisesAnEvent(invocation, known.AggregateRoot)
                || RaisesAnEvent(invocation, known.ImmutableAggregateRoot)
                || AppliesAnEffectToTheInstance(invocation, known.Effect)
                || MutatesAHeldCollection(invocation, known.Collections),
            _ => false,
        };

    private static bool AnyInstanceMember(IOperation target) =>
        target is ITupleOperation tuple ? tuple.Elements.Any(AnyInstanceMember) : IsInstanceMember(target);

    // A field or property of this instance, or of a member of it (this.Address.Street).
    private static bool IsInstanceMember(IOperation? operation) =>
        operation is IMemberReferenceOperation { Member.IsStatic: false, Instance: { } instance }
            and (IFieldReferenceOperation or IPropertyReferenceOperation)
        && (IsTheInstance(instance) || IsInstanceMember(instance));

    private static bool IsTheInstance(IOperation? operation) =>
        (operation is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : operation)
            is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance };

    private static bool RaisesAnEvent(IInvocationOperation invocation, INamedTypeSymbol? aggregateRoot) =>
        aggregateRoot is not null
        && invocation.TargetMethod.Name == "Raise"
        && SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType.OriginalDefinition, aggregateRoot)
        && IsTheInstance(invocation.Instance);

    // Effect.Apply(this, argument, static (entity, value) => entity.X = value): the change runs on
    // a lambda parameter, so it is the instance handed to Apply that marks the state change.
    private static bool AppliesAnEffectToTheInstance(IInvocationOperation invocation, INamedTypeSymbol? effect) =>
        effect is not null
        && invocation.TargetMethod.Name == "Apply"
        && SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, effect)
        && invocation.Arguments.Any(argument => argument.Parameter?.Ordinal == 0 && IsTheInstance(argument.Value));

    private static bool MutatesAHeldCollection(IInvocationOperation invocation, ImmutableArray<INamedTypeSymbol> collections) =>
        CollectionMutators.Contains(invocation.TargetMethod.Name)
        && IsInstanceMember(invocation.Instance)
        && invocation.Instance!.Type is { } held
        // An immutable collection's Add answers a new collection and leaves the held one alone.
        && !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ReturnType, held)
        && IsCollection(held, collections);

    private static bool IsCollection(ITypeSymbol type, ImmutableArray<INamedTypeSymbol> collections) =>
        collections.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default)
        || type.AllInterfaces.Any(candidate => collections.Contains(candidate.OriginalDefinition, SymbolEqualityComparer.Default));

    // Classes, not records: netstandard2.0 has no IsExternalInit for a record's init accessors.
    private sealed class KnownTypes(
        INamedTypeSymbol? aggregateRoot,
        INamedTypeSymbol? immutableAggregateRoot,
        INamedTypeSymbol? effect,
        ImmutableArray<INamedTypeSymbol> collections)
    {
        public INamedTypeSymbol? AggregateRoot { get; } = aggregateRoot;

        public INamedTypeSymbol? ImmutableAggregateRoot { get; } = immutableAggregateRoot;

        public INamedTypeSymbol? Effect { get; } = effect;

        public ImmutableArray<INamedTypeSymbol> Collections { get; } = collections;
    }

    private sealed class MethodFacts(bool changesState, IReadOnlyCollection<IMethodSymbol> calls)
    {
        public bool ChangesState { get; } = changesState;

        public IReadOnlyCollection<IMethodSymbol> Calls { get; } = calls;
    }
}
