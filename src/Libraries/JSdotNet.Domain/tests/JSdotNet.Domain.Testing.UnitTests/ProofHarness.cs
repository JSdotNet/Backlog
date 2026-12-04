using System.Reflection;
using JSdotNet.Domain.Testing.UnitTests.Sample;
using Xunit.Sdk;
using Xunit.v3;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>
/// Discovers one fixture test through <see cref="ProofFactDiscoverer"/> and runs each case the
/// way the xUnit runner does, keeping what each case reported. The fixture is never
/// discovered by the real runner, so its failing proofs fail only here, where they are asserted.
/// </summary>
internal static class ProofHarness
{
    /// <summary>
    /// Discovers one fixture test's cases. Its rule-off case records into
    /// <paramref name="report"/>, or into a report that writes nothing, never into the file the
    /// real run writes: the fixture's failing verdicts are not this project's.
    /// </summary>
    public static async Task<IReadOnlyList<IXunitTestCase>> DiscoverAsync(string method, ProofReport? report = null)
    {
        var testMethod = TestMethod(method);
        var attribute = testMethod.Method.GetCustomAttribute<ProofFactAttribute>()!;
        IReadOnlyList<IXunitTestCase> cases = [.. await new ProofFactDiscoverer().Discover(new DiscoveryOptions(), testMethod, attribute)];

        foreach (var proof in cases.OfType<ProofTestCase>())
        {
            proof.Report = report ?? new ProofReport(path: null);
        }

        return cases;
    }

    /// <summary>Runs every case of one fixture test, each from fresh shared state.</summary>
    public static async Task<IReadOnlyList<CaseReport>> RunAsync(string method, ProofReport? report = null)
    {
        var reports = new List<CaseReport>();

        foreach (var testCase in await DiscoverAsync(method, report))
        {
            Counter.ResetNumbering();
            reports.Add(await RunAsync(testCase));
        }

        return reports;
    }

    public static async Task<CaseReport> RunAsync(IXunitTestCase testCase)
    {
        using var bus = new CapturingMessageBus();
        using var cancellation = new CancellationTokenSource();
        await using var scheduler = ExecutionScheduler.CreateUnlimited();
        await using var fixtures = new FixtureMappingManager("Method");

        var summary = testCase is ISelfExecutingXunitTestCase selfExecuting
            ? await selfExecuting.Run(
                ExplicitOption.Off, bus, [], new ExceptionAggregator(), cancellation, ParallelMode.None, scheduler, fixtures)
            : await XunitRunnerHelper.RunXunitTestCase(
                testCase, bus, cancellation, ParallelMode.None, scheduler, new ExceptionAggregator(), ExplicitOption.Off, [], fixtures);

        return new CaseReport(testCase, summary, bus.Messages);
    }

    private static XunitTestMethod TestMethod(string method)
    {
        var type = typeof(CounterProofFixture);
        var assembly = new XunitTestAssembly(type.Assembly, configFilePath: null);
        var collection = new XunitTestCollection(assembly, collectionDefinition: null, disableParallelization: false, "Proof fixture");
        var testClass = new XunitTestClass(type, collection);
        return new XunitTestMethod(testClass, type.GetMethod(method) ?? throw new MissingMethodException(type.Name, method), []);
    }

    private sealed class CapturingMessageBus : IMessageBus
    {
        public List<IMessageSinkMessage> Messages { get; } = [];

        public bool QueueMessage(IMessageSinkMessage message)
        {
            lock (Messages)
            {
                Messages.Add(message);
            }

            return true;
        }

        public void Dispose()
        {
        }
    }

    // Discovery reads only the display options, and their defaults are what this needs.
    private sealed class DiscoveryOptions : ITestFrameworkDiscoveryOptions
    {
        public TValue? GetValue<TValue>(string name) => default;

        public void SetValue<TValue>(string name, TValue value)
        {
        }

        public string ToJson() => "{}";
    }
}

/// <summary>What one case reported.</summary>
internal sealed record CaseReport(IXunitTestCase TestCase, RunSummary Summary, IReadOnlyList<IMessageSinkMessage> Messages)
{
    public bool Passed => Messages.OfType<ITestPassed>().Any() && !Messages.OfType<ITestFailed>().Any();

    /// <summary>The case's result message: the failure's message, or the output of a pass.</summary>
    public string ResultMessage =>
        Messages.OfType<ITestFailed>().FirstOrDefault()?.Messages.FirstOrDefault()
        ?? Messages.OfType<ITestPassed>().FirstOrDefault()?.Output
        ?? string.Empty;

    public int TestsFailedReported => Messages.OfType<ITestCaseFinished>().Single().TestsFailed;
}
