using Xunit.Sdk;
using Xunit.v3;

namespace JSdotNet.Domain.Testing;

/// <summary>Swallows a run's messages and keeps how the test ended.</summary>
internal sealed class OutcomeMessageBus : IMessageBus
{
    public ProofRunOutcome Outcome { get; private set; } = ProofRunOutcome.DidNotRun;

    public string? Failure { get; private set; }

    public bool QueueMessage(IMessageSinkMessage message)
    {
        switch (message)
        {
            case ITestPassed:
                Outcome = ProofRunOutcome.Passed;
                break;
            case ITestFailed failed:
                (Outcome, Failure) = (VerdictMessageBus.OutcomeOf(failed), VerdictMessageBus.Describe(failed));
                break;
        }

        return true;
    }

    public void Dispose()
    {
    }
}

/// <summary>
/// Passes a rule-off run's messages on, replacing its result with the verdict: a pass when the
/// rule is <see cref="ProofVerdict.Proven"/>, a failure carrying the verdict otherwise.
/// </summary>
internal sealed class VerdictMessageBus(
    IMessageBus inner,
    string ruleId,
    OutcomeMessageBus ruleOn,
    RuleKnockoutScope? knockout,
    string? unreachable,
    string? adapter) : IMessageBus
{
    /// <summary>What to add to the run's failure count once the result has been replaced.</summary>
    public int FailedAdjustment { get; private set; }

    /// <summary>The verdict the rule-off run earned, once it has a result.</summary>
    public ProofVerdict? Verdict { get; private set; }

    public bool QueueMessage(IMessageSinkMessage message) => inner.QueueMessage(message switch
    {
        ITestPassed passed => Judge(passed, ProofRunOutcome.Passed, failure: null),
        ITestFailed failed => Judge(failed, OutcomeOf(failed), Describe(failed)),
        TestCaseFinished finished => Recount(finished),
        _ => message,
    });

    public void Dispose()
    {
        // The inner bus belongs to the runner.
    }

    internal static ProofRunOutcome OutcomeOf(ITestFailed failed) =>
        failed.Cause == FailureCause.Assertion ? ProofRunOutcome.FailedOnAssertion : ProofRunOutcome.FailedOnException;

    internal static string Describe(ITestFailed failed) =>
        $"{failed.ExceptionTypes.FirstOrDefault()}: {failed.Messages.FirstOrDefault()}";

    private IMessageSinkMessage Judge(ITestResultMessage result, ProofRunOutcome ruleOff, string? failure)
    {
        var evaluations = knockout?.Evaluations;
        var verdict = unreachable is not null
            ? ProofVerdict.Miswired
            : ProofJudge.Judge(ruleOn.Outcome, ruleOff, evaluations);

        var description = unreachable is not null
            ? ProofJudge.Describe(verdict, ruleId, evaluations, unreachable)
            : ProofJudge.Describe(verdict, ruleId, evaluations, verdict == ProofVerdict.Broken ? ruleOn.Failure : failure);

        // A form proof that passed with the guard off and never asked it: the adapter refuses on
        // its own, or the test never validated the form.
        if (adapter is not null && verdict == ProofVerdict.Vacuous && evaluations == 0)
        {
            description += Environment.NewLine
                + $"{adapter} never asked {ruleId}'s guard: either the attribute refuses on its own, a second copy of the rule that can drift from it — derive it from RuleAdapter<TModel, TInput> and map the model onto the guard — or the test never validated the form.";
        }

        Verdict = verdict;

        var failedBefore = ruleOff != ProofRunOutcome.Passed;
        var failsNow = verdict != ProofVerdict.Proven;
        FailedAdjustment = (failsNow ? 1 : 0) - (failedBefore ? 1 : 0);

        return failsNow ? Failed(result, description) : Passed(result, description);
    }

    private TestCaseFinished Recount(TestCaseFinished finished)
    {
        finished.TestsFailed += FailedAdjustment;
        return finished;
    }

    private static TestPassed Passed(ITestResultMessage result, string verdict) => new()
    {
        AssemblyUniqueID = result.AssemblyUniqueID,
        TestCollectionUniqueID = result.TestCollectionUniqueID,
        TestClassUniqueID = result.TestClassUniqueID,
        TestMethodUniqueID = result.TestMethodUniqueID,
        TestCaseUniqueID = result.TestCaseUniqueID,
        TestUniqueID = result.TestUniqueID,
        ExecutionTime = result.ExecutionTime,
        FinishTime = result.FinishTime,
        Output = WithVerdict(result.Output, verdict),
        Warnings = result.Warnings,
    };

    private static TestFailed Failed(ITestResultMessage result, string verdict) => new()
    {
        AssemblyUniqueID = result.AssemblyUniqueID,
        TestCollectionUniqueID = result.TestCollectionUniqueID,
        TestClassUniqueID = result.TestClassUniqueID,
        TestMethodUniqueID = result.TestMethodUniqueID,
        TestCaseUniqueID = result.TestCaseUniqueID,
        TestUniqueID = result.TestUniqueID,
        ExecutionTime = result.ExecutionTime,
        FinishTime = result.FinishTime,
        Output = result.Output,
        Warnings = result.Warnings,
        Cause = FailureCause.Other,
        ExceptionParentIndices = [-1],
        ExceptionTypes = [typeof(ProofVerdict).FullName],
        Messages = [verdict],
        StackTraces = [null],
    };

    private static string WithVerdict(string output, string verdict) =>
        string.IsNullOrEmpty(output) ? verdict + Environment.NewLine : verdict + Environment.NewLine + output;
}
