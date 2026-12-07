using System.Text.RegularExpressions;
using Xunit.Sdk;
using Xunit.v3;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// Turns one <see cref="ProofFactAttribute"/> test into its two cases: <c>[rule on]</c> in the
/// test's own collection, and <c>[proof: rule off]</c> in the <see cref="KnockoutCollection"/>
/// collection, which never runs in parallel, because a knockout changes a rule for the whole
/// process.
/// </summary>
public sealed partial class ProofFactDiscoverer : IXunitTestCaseDiscoverer
{
    /// <summary>The collection every rule-off case runs in.</summary>
    public const string KnockoutCollection = "Rule knockouts";

    /// <summary>The label of the case that runs the test as written.</summary>
    public const string RuleOnLabel = "rule on";

    /// <summary>The label of the case that runs the test with its rule knocked out.</summary>
    public const string RuleOffLabel = "proof: rule off";

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<IXunitTestCase>> Discover(
        ITestFrameworkDiscoveryOptions discoveryOptions,
        IXunitTestMethod testMethod,
        IFactAttribute factAttribute)
    {
        ArgumentNullException.ThrowIfNull(discoveryOptions);
        ArgumentNullException.ThrowIfNull(testMethod);
        ArgumentNullException.ThrowIfNull(factAttribute);

        var error = factAttribute is not ProofFactAttribute proof
            ? $"{nameof(ProofFactDiscoverer)} only discovers [{nameof(ProofFactAttribute)}], not [{factAttribute.GetType().Name}]."
            : proof.RuleId is null || !RuleIdShape().IsMatch(proof.RuleId)
                ? $"[ProofFact] names '{proof.RuleId}', which is not a rule id: write <context>.<aggregate>.<rule>, each part kebab case."
                : testMethod.Parameters.Count != 0
                    ? "[ProofFact] methods take no parameters."
                    : testMethod.IsGenericMethodDefinition
                        ? "[ProofFact] methods cannot be generic."
                        : null;

        if (error is not null)
        {
            var details = TestIntrospectionHelper.GetTestCaseDetails(discoveryOptions, testMethod, factAttribute);
            return new([
                new ExecutionErrorTestCase(
                    details.ResolvedTestMethod,
                    details.TestCaseDisplayName,
                    details.UniqueID,
                    details.SourceFilePath,
                    details.SourceLineNumber,
                    error),
            ]);
        }

        var ruleId = ((ProofFactAttribute)factAttribute).RuleId;
        return new([RuleOn(discoveryOptions, testMethod, factAttribute, ruleId), RuleOff(discoveryOptions, testMethod, factAttribute, ruleId)]);
    }

    private static XunitTestCase RuleOn(
        ITestFrameworkDiscoveryOptions options,
        IXunitTestMethod testMethod,
        IFactAttribute attribute,
        string ruleId)
    {
        var details = TestIntrospectionHelper.GetTestCaseDetails(options, testMethod, attribute, label: RuleOnLabel);

        return new XunitTestCase(
            details.ResolvedTestMethod,
            details.TestCaseDisplayName,
            details.UniqueID + "[" + RuleOnLabel + "]",
            details.Explicit,
            RuleOnLabel,
            disableParallelization: false,
            details.SkipExceptions,
            details.SkipReason,
            details.SkipType,
            details.SkipUnless,
            details.SkipWhen,
            Traits(testMethod, ruleId),
            sourceFilePath: details.SourceFilePath,
            sourceLineNumber: details.SourceLineNumber,
            timeout: details.Timeout);
    }

    private static ProofTestCase RuleOff(
        ITestFrameworkDiscoveryOptions options,
        IXunitTestMethod testMethod,
        IFactAttribute attribute,
        string ruleId)
    {
        // The same method, moved into a collection that runs alone. It keeps the test's collection
        // definition, so the collection fixtures the class takes are still there; tests of
        // different definitions land in different knockout collections, and xUnit runs every
        // collection that disables parallelization one at a time, after the parallel ones.
        var original = testMethod.TestClass.TestCollection;
        var collection = new XunitTestCollection(
            original.TestAssembly, original.CollectionDefinition, disableParallelization: true, KnockoutCollection);
        var testClass = new XunitTestClass(testMethod.TestClass.Class, collection);
        var knockoutMethod = new XunitTestMethod(testClass, testMethod.Method, testMethod.TestMethodArguments);

        var details = TestIntrospectionHelper.GetTestCaseDetails(options, knockoutMethod, attribute, label: RuleOffLabel);

        return new ProofTestCase(
            ruleId,
            details.ResolvedTestMethod,
            details.TestCaseDisplayName,
            details.UniqueID + "[" + RuleOffLabel + "]",
            details.Explicit,
            RuleOffLabel,
            details.SkipExceptions,
            details.SkipReason,
            details.SkipType,
            details.SkipUnless,
            details.SkipWhen,
            Traits(testMethod, ruleId),
            details.SourceFilePath,
            details.SourceLineNumber,
            details.Timeout);
    }

    private static Dictionary<string, HashSet<string>> Traits(IXunitTestMethod testMethod, string ruleId)
    {
        var traits = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in testMethod.Traits)
        {
            traits[name] = new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
        }

        if (!traits.TryGetValue(ProofFactAttribute.Trait, out var proves))
        {
            traits[ProofFactAttribute.Trait] = proves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        proves.Add(ruleId);
        return traits;
    }

    // The shape JSdotNet.Domain validates every rule id against.
    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?:\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*){2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RuleIdShape();
}
