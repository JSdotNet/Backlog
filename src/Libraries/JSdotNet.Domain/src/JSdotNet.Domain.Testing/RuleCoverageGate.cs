using System.Reflection;
using JSdotNet.Domain.Rules;
using Xunit;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// The test that makes "every rule is proved" a CI fact: derive one class from it in a unit-test
/// project, give it the domain assembly, and it fails while a rule that assembly declares has no
/// <see cref="ProofFactAttribute"/> test for its id in the deriving project.
/// </summary>
/// <remarks>
/// A proof that drives a form's <c>[Rule&lt;TAdapter&gt;]</c> names the same rule id, so it
/// covers the rule just as a proof at the aggregate does. Given the assemblies that hold the
/// forms, the gate also fails while one of their <c>RuleAdapter</c>s has no proof that names it
/// through <see cref="ProofFactAttribute.Adapter"/>. A proof counts for the gate whatever its
/// verdict: one that is not PROVEN fails on its own.
/// </remarks>
/// <param name="domainAssembly">The assembly that declares the rules.</param>
/// <param name="adapterAssemblies">The assemblies whose <c>RuleAdapter</c>s must each be proved; none by default.</param>
/// <example>
/// <code>
/// public sealed class WorkRulesAreProved() : RuleCoverageGate(typeof(TaskItem).Assembly, typeof(PlannedHoursForm).Assembly);
/// </code>
/// </example>
public abstract class RuleCoverageGate(Assembly domainAssembly, params Assembly[] adapterAssemblies)
{
    /// <summary>Fails when a rule of the domain assembly has no <see cref="ProofFactAttribute"/> test.</summary>
    [Fact]
    public void Should_ProveEveryRule_When_TheDomainAssemblyDeclaresRules()
    {
        var rules = RuleCatalogs.Read(domainAssembly)
            ?? throw new RuleCoverageException(
                $"{domainAssembly.GetName().Name} has no RuleCatalog: it declares no rule, or it is not built with the JSdotNet.Domain generator.");

        var unproved = Unproved(rules.Where(Covers), ProvedRuleIds(GetType().Assembly));
        if (unproved.Count != 0)
        {
            throw new RuleCoverageException(
                $"No [ProofFact] in {GetType().Assembly.GetName().Name} proves: "
                + string.Join(", ", unproved.Select(rule => $"{rule.Id} ({rule.DeclaringType.Name}.{rule.Member})")));
        }
    }

    /// <summary>Fails when a <c>RuleAdapter</c> of the adapter assemblies has no <see cref="ProofFactAttribute"/> test that names it.</summary>
    [Fact]
    public void Should_ProveEveryRuleAdapter_When_TheGateNamesAdapterAssemblies()
    {
        var unproved = UnprovedAdapters(adapterAssemblies.SelectMany(RuleAdapters.Declared), ProvedAdapters(GetType().Assembly));
        if (unproved.Count != 0)
        {
            throw new RuleCoverageException(
                $"No [ProofFact(..., Adapter = typeof(...))] in {GetType().Assembly.GetName().Name} proves: "
                + string.Join(", ", unproved.Select(adapter => adapter.FullName)));
        }
    }

    /// <summary>
    /// Whether this gate answers for <paramref name="rule"/>. Every rule of the domain
    /// assembly by default; a gate overrides it when the assembly's rules are proved in more
    /// than one test project, or are being moved onto the rules a step at a time, so each
    /// gate holds its own share and fails only for a rule in it.
    /// </summary>
    /// <param name="rule">A rule the domain assembly declares.</param>
    protected virtual bool Covers(RuleDescriptor rule) => true;

    /// <summary>The rules no proving test names, in id order.</summary>
    /// <param name="rules">The rules a domain assembly declares.</param>
    /// <param name="provedIds">The rule ids the proving tests name.</param>
    public static IReadOnlyList<RuleDescriptor> Unproved(IEnumerable<RuleDescriptor> rules, IReadOnlySet<string> provedIds)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(provedIds);

        return [.. rules.Where(rule => !provedIds.Contains(rule.Id)).OrderBy(rule => rule.Id, StringComparer.Ordinal)];
    }

    /// <summary>The adapters no proving test names, in full-name order.</summary>
    /// <param name="adapters">The adapters the forms declare.</param>
    /// <param name="provedAdapters">The adapters the proving tests name.</param>
    public static IReadOnlyList<Type> UnprovedAdapters(IEnumerable<Type> adapters, IReadOnlySet<Type> provedAdapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(provedAdapters);

        return [.. adapters.Distinct().Where(adapter => !provedAdapters.Contains(adapter)).OrderBy(adapter => adapter.FullName, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The adapters the <see cref="ProofFactAttribute"/> tests in <paramref name="testAssembly"/>
    /// name through <see cref="ProofFactAttribute.Adapter"/>, among the tests xUnit runs.
    /// </summary>
    /// <param name="testAssembly">The assembly holding the proving tests.</param>
    public static IReadOnlySet<Type> ProvedAdapters(Assembly testAssembly) =>
        Proofs(testAssembly).Select(proof => proof.Adapter).OfType<Type>().ToHashSet();

    /// <summary>
    /// The rule ids the <see cref="ProofFactAttribute"/> tests in <paramref name="testAssembly"/>
    /// name. Only tests xUnit runs count: public methods of public, non-abstract classes, which
    /// includes what such a class inherits.
    /// </summary>
    /// <param name="testAssembly">The assembly holding the proving tests.</param>
    public static IReadOnlySet<string> ProvedRuleIds(Assembly testAssembly) =>
        Proofs(testAssembly).Select(proof => proof.RuleId).ToHashSet(StringComparer.Ordinal);

    // Only tests xUnit runs count: public methods of public, non-abstract classes, inherited ones included.
    private static IEnumerable<ProofFactAttribute> Proofs(Assembly testAssembly)
    {
        ArgumentNullException.ThrowIfNull(testAssembly);

        return testAssembly.GetExportedTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Select(method => method.GetCustomAttribute<ProofFactAttribute>())
            .OfType<ProofFactAttribute>();
    }
}

/// <summary>A rule the coverage gate found unproved, reported as an assertion failure.</summary>
/// <param name="message">Which rules, and where they are declared.</param>
public sealed class RuleCoverageException(string message) : Exception(message), IAssertionException;

/// <summary>
/// Marks an exception as an assertion failure. xUnit recognises one by the interface's name
/// alone, in any namespace, so the kit needs no reference to the assertion library.
/// </summary>
#pragma warning disable CA1040 // Avoid empty interfaces: xUnit reads the marker by name.
internal interface IAssertionException;
#pragma warning restore CA1040
