using System.Diagnostics;
using System.Reflection;
using Xunit.Sdk;
using Xunit.v3;

namespace JSdotNet.Domain.Testing;

/// <summary>
/// The <c>[proof: rule off]</c> case of a <see cref="ProofFactAttribute"/> test. It runs the
/// test twice: first with the rule on, silently, to tell a broken test from a proof; then with
/// the rule knocked out, reporting that run as the case's result with its
/// <see cref="ProofVerdict"/> as the result message. Every verdict but
/// <see cref="ProofVerdict.Proven"/> fails the case.
/// </summary>
public sealed class ProofTestCase : XunitTestCase, ISelfExecutingXunitTestCase
{
    private string? _ruleId;

    /// <summary>Called by the de-serializer; not for use.</summary>
    [Obsolete("Called by the de-serializer; should only be called by deriving classes for de-serialization purposes")]
    public ProofTestCase()
    {
    }

    /// <summary>Creates the rule-off case of one proving test.</summary>
    /// <param name="ruleId">The rule the test proves.</param>
    /// <param name="testMethod">The test method, in the <see cref="ProofFactDiscoverer.KnockoutCollection"/> collection.</param>
    /// <param name="testCaseDisplayName">The case's display name.</param>
    /// <param name="uniqueID">The case's unique id.</param>
    /// <param name="explicit">Whether the test runs only when asked for.</param>
    /// <param name="testLabel">The case's label.</param>
    /// <param name="skipExceptions">Exceptions that skip the test instead of failing it.</param>
    /// <param name="skipReason">Why the test is skipped, when it is.</param>
    /// <param name="skipType">The type that holds <paramref name="skipUnless"/> or <paramref name="skipWhen"/>.</param>
    /// <param name="skipUnless">A property that skips the test unless it is true.</param>
    /// <param name="skipWhen">A property that skips the test when it is true.</param>
    /// <param name="traits">The case's traits.</param>
    /// <param name="sourceFilePath">The test's source file.</param>
    /// <param name="sourceLineNumber">The test's source line.</param>
    /// <param name="timeout">The test's timeout in milliseconds, 0 for none.</param>
    public ProofTestCase(
        string ruleId,
        IXunitTestMethod testMethod,
        string testCaseDisplayName,
        string uniqueID,
        bool @explicit,
        string testLabel,
        Type[]? skipExceptions,
        string? skipReason,
        Type? skipType,
        string? skipUnless,
        string? skipWhen,
        Dictionary<string, HashSet<string>> traits,
        string? sourceFilePath,
        int? sourceLineNumber,
        int timeout)
        : base(
            testMethod,
            testCaseDisplayName,
            uniqueID,
            @explicit,
            testLabel,
            disableParallelization: true,
            skipExceptions,
            skipReason,
            skipType,
            skipUnless,
            skipWhen,
            traits,
            testMethodArguments: null,
            sourceFilePath,
            sourceLineNumber,
            timeout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        _ruleId = ruleId;
    }

    /// <summary>The id of the rule this case knocks out.</summary>
    public string RuleId => _ruleId ?? throw new InvalidOperationException("The case was not given a rule id.");

    /// <summary>The adapter the test drives, as its <see cref="ProofFactAttribute.Adapter"/> names it; read off the method, so it survives serialization.</summary>
    public Type? Adapter => TestMethod.Method.GetCustomAttribute<ProofFactAttribute>()?.Adapter;

    /// <inheritdoc />
    public async ValueTask<RunSummary> Run(
        ExplicitOption explicitOption,
        IMessageBus messageBus,
        object?[] constructorArguments,
        ExceptionAggregator aggregator,
        CancellationTokenSource cancellationTokenSource,
        ParallelMode parallelMode,
        ExecutionScheduler scheduler,
        FixtureMappingManager methodFixtureMappings)
    {
        var stopwatch = Stopwatch.StartNew();

        // Rule on: only the outcome matters, so its messages stop here.
        using var ruleOn = new OutcomeMessageBus();
        await XunitRunnerHelper.RunXunitTestCase(
            this, ruleOn, cancellationTokenSource, parallelMode, scheduler, aggregator.Clone(), explicitOption,
            constructorArguments, methodFixtureMappings);

        var adapter = Adapter;
        var (knockout, unreachable) = KnockOut(adapter);
        using var scope = knockout;

        using var ruleOff = new VerdictMessageBus(messageBus, RuleId, ruleOn, knockout, unreachable, adapter?.Name);
        var summary = await XunitRunnerHelper.RunXunitTestCase(
            this, ruleOff, cancellationTokenSource, parallelMode, scheduler, aggregator, explicitOption,
            constructorArguments, methodFixtureMappings);

        summary.Failed += ruleOff.FailedAdjustment;

        if (ruleOff.Verdict is { } verdict)
        {
            Report.Record(new ProofRecord(
                RuleId, $"{TestMethod.TestClass.TestClassName}.{TestMethod.MethodName}", verdict, stopwatch.Elapsed));
        }

        return summary;
    }

    /// <summary>
    /// Where the case records its verdict: <see cref="ProofReport.Default"/>, unless a test of
    /// the kit itself runs the case and keeps its verdicts out of the real report.
    /// </summary>
    internal ProofReport Report { get; set; } = ProofReport.Default;

    // The knockout, or why the rule could not be knocked out: then the rule-off run still
    // runs, and reports MISWIRED with the reason, rather than leaving the case without a result.
    private (RuleKnockoutScope? Knockout, string? Unreachable) KnockOut(Type? adapter)
    {
        var assembly = TestMethod.TestClass.Class.Assembly;
        try
        {
            if (adapter is not null && RuleAdapters.RuleIdOf(adapter) is var asked && asked != RuleId)
            {
                return (null, $"{adapter.Name} asks '{asked}', not '{RuleId}': name the rule the adapter asks, or the adapter that asks it.");
            }

            return RuleCatalogs.Find(RuleId, assembly) is { } rule
                ? (RuleKnockout.Disable(rule), null)
                : (null, $"No RuleCatalog in {assembly.GetName().Name} or the assemblies it references declares '{RuleId}': check the id, and that the assembly declaring the rule is built with the JSdotNet.Domain generator.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or MemberAccessException)
        {
            return (null, $"'{RuleId}' could not be knocked out: {exception.Message}");
        }
    }

    /// <inheritdoc />
    protected override void Serialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.Serialize(info);
        info.AddValue("rid", RuleId);
    }

    /// <inheritdoc />
    protected override void Deserialize(IXunitSerializationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.Deserialize(info);
        _ruleId = info.GetValue<string>("rid") ?? throw new InvalidOperationException("Could not retrieve the rule id from serialization.");
    }
}
